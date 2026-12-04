using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Falling snow drawn on the GPU. A fixed set of flakes wraps inside a box around the viewer, so the
// CPU only advances the wind and fall distance each frame. A map of the highest surface above each
// 0.5 m cell, built a few rays per frame, keeps flakes out from under roofs and out of no-weather areas.
internal sealed class GpuSnow
{
#if QUEST
    const int Flakes = 3600, MapSide = 128, RaysPerFrame = 128;
#else
    const int Flakes = 7200, MapSide = 160, RaysPerFrame = 192;
#endif
    internal const float FadeStart = 18f, FadeEnd = 30f;
    const float Cell = 0.5f, BoxWidth = 64f, BoxHeight = 30f, BelowHead = 12f, FlakeSize = 0.075f;
    // Each landed flake leaves a small flat spot on the surface that fades over this many seconds.
    const float SpotSeconds = 2.5f;
    const float FallSpeed = 1.7f, Recenter = 8f, RefreshSeconds = 20f, MapRange = 256f;

    internal delegate bool Region(Vector3 point);
    readonly Region excluded;
    readonly Mesh mesh;
    readonly Material material;
    readonly GameObject body;
    readonly Texture2D map;
    readonly Color[] pending = new Color[MapSide * MapSide];
    int cursor = -1;
    Vector3 pendingCenter, builtCenter;
    float pendingBase, lastBuilt;
    bool hasMap;
    Vector3 drift, wind;

    internal GpuSnow(Shader shader, Transform parent, int layer, Region excluded)
    {
        this.excluded = excluded;
        mesh = BuildMesh();
        map = new Texture2D(MapSide, MapSide, TextureFormat.RGBA32, false, true)
            { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "TownRain snow shelter" };
        material = new Material(shader);
        material.SetTexture("_SnowMap", map);
        material.SetVector("_SnowBox", new Vector4(BoxWidth, BoxHeight, BelowHead, FlakeSize));
        material.SetVector("_SnowMapRect", new Vector4(0, 0, 0, -100000f));
        material.SetVector("_SnowFade", new Vector4(FadeStart, FadeEnd, 0, 0));
        material.SetVector("_SnowLanding", new Vector4(FallSpeed, SpotSeconds, 0, 0));
        body = new GameObject("TownRain GPU snowfall") { layer = layer };
        body.transform.SetParent(parent, false);
        body.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = body.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.allowOcclusionWhenDynamic = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
    }

    static Mesh BuildMesh()
    {
        var rng = new System.Random(9133);
        int count = Flakes * 4;
        var seeds = new Vector3[count];
        var sway = new Vector3[count];
        var traits = new Color32[count];
        var corners = new Vector2[count];
        var triangles = new int[Flakes * 6];
        var corner = new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) };
        for (int f = 0; f < Flakes; f++)
        {
            var seed = new Vector3((float)rng.NextDouble(), (float)rng.NextDouble(), (float)rng.NextDouble());
            // Bigger flakes sway further and more slowly, like loose clumps.
            float size = (float)rng.NextDouble();
            var motion = new Vector3(0.12f + 0.38f * size * (float)rng.NextDouble(), 0.6f + 1.4f * (float)rng.NextDouble(), 0);
            var trait = new Color32((byte)(size * 255), (byte)rng.Next(256), (byte)rng.Next(256), (byte)rng.Next(256));
            for (int c = 0; c < 4; c++)
            {
                int i = f * 4 + c;
                seeds[i] = seed; sway[i] = motion; traits[i] = trait; corners[i] = corner[c];
            }
            int t = f * 6, v = f * 4;
            triangles[t] = v; triangles[t + 1] = v + 1; triangles[t + 2] = v + 2;
            triangles[t + 3] = v; triangles[t + 4] = v + 2; triangles[t + 5] = v + 3;
        }
        var result = new Mesh { name = "TownRain snowflakes" };
        result.vertices = seeds; result.normals = sway; result.colors32 = traits; result.uv = corners;
        result.triangles = triangles;
        // Positions are computed in the shader, so the mesh must never be frustum culled.
        result.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
        result.UploadMeshData(true);
        return result;
    }

    // density: 0 to 1. windTarget: horizontal metres per second.
    internal void Update(Camera view, float density, Vector3 windTarget, Color tint)
    {
        if (!view) { body.SetActive(false); return; }
        Vector3 head = view.transform.position;
        Scan(head);
        float dt = Mathf.Min(Time.deltaTime, 0.1f);
        wind = Vector3.MoveTowards(wind, windTarget, dt * 0.6f);
        drift += new Vector3(wind.x, FallSpeed, wind.z) * dt;
        // A storm lasts at most an hour (about 6 km of fall), well within float precision for millimetre motion.
        bool visible = density > 0.002f && hasMap;
        if (body.activeSelf != visible) body.SetActive(visible);
        if (!visible) return;
        material.SetVector("_SnowCenter", head);
        material.SetVector("_SnowDrift", drift);
        material.SetVector("_SnowFade", new Vector4(FadeStart, FadeEnd, Mathf.Clamp01(density) * 1.1f, 1f));
        material.SetColor("_SnowTint", tint);
    }

    void Scan(Vector3 head)
    {
        if (cursor < 0)
        {
            float moved = new Vector2(head.x - builtCenter.x, head.z - builtCenter.z).magnitude;
            if (hasMap && moved < Recenter && Time.unscaledTime - lastBuilt < RefreshSeconds) return;
            pendingCenter = new Vector3(Mathf.Floor(head.x / Cell) * Cell, head.y, Mathf.Floor(head.z / Cell) * Cell);
            pendingBase = head.y - MapRange * 0.5f;
            cursor = 0;
        }
        float originX = pendingCenter.x - MapSide * Cell * 0.5f, originZ = pendingCenter.z - MapSide * Cell * 0.5f;
        int end = Mathf.Min(cursor + RaysPerFrame, pending.Length);
        for (; cursor < end; cursor++)
        {
            float x = originX + (cursor % MapSide + 0.5f) * Cell, z = originZ + (cursor / MapSide + 0.5f) * Cell;
            pending[cursor] = Sample(x, z);
        }
        if (cursor < pending.Length) return;
        map.SetPixels(pending);
        map.Apply(false, false);
        material.SetVector("_SnowMapRect", new Vector4(originX, originZ, 1f / (MapSide * Cell), pendingBase));
        builtCenter = pendingCenter; lastBuilt = Time.unscaledTime; hasMap = true; cursor = -1;
    }

    Color Sample(float x, float z)
    {
        if (!Physics.Raycast(new Vector3(x, pendingCenter.y + 512f, z), Vector3.down, out var hit, 768f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            return new Color(0, 0, 0, 1);
        if (excluded(hit.point)) return new Color(1, 1, 0, 1);
        // Carried and moving objects should not leave a dry column behind them.
        if (hit.rigidbody && !hit.rigidbody.isKinematic) return new Color(0, 0, 0, 1);
        int height = Mathf.Clamp(Mathf.RoundToInt((hit.point.y - pendingBase) * 256f), 0, 65535);
        return new Color((height >> 8) / 255f, (height & 255) / 255f, 0, 1);
    }

    internal void Destroy()
    {
        if (body) Object.Destroy(body);
        if (mesh) Object.Destroy(mesh);
        if (material) Object.Destroy(material);
        if (map) Object.Destroy(map);
    }
}
