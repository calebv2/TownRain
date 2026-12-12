using System;
using System.Collections.Generic;
using UnityEngine;
#if !QUEST
using WeatherParticle = UnityEngine.ParticleSystem.EmitParams;
#endif
using Object = UnityEngine.Object;

public sealed partial class TownRainTest
{
    const int Solids = Physics.DefaultRaycastLayers;
    const float GustSpeed = 5.5f;
    static readonly Vector3[] EaveDirections = { Vector3.right, Vector3.left, Vector3.forward, Vector3.back };
    ParticleSystem runoff, leaves;
    float runoffBudget, leafBudget;
    MeshRenderer curtain;
    Material curtainMaterial;
    // Two camera-centred cylinders of streaked rain haze carry the storm from the dense field to the horizon.
    // Snow thins visibility much sooner than rain, so its rings start just past the falling flakes.
    const float HazeNear = 95f, HazeFar = 320f, SnowHazeNear = 38f, SnowHazeFar = 150f;
    float hazeFar = HazeFar;
    Transform hazeRings;
    MeshRenderer hazeRenderer;
    bool hazeWanted;
    Material hazeMaterial;
    Texture2D hazeTexture;
    float hazeLight = 1f;
    readonly List<SurfaceResidue> residue = new List<SurfaceResidue>();
    SnowProjection snowProjection, meltingSnow;
    float meltStarted, meltCoverage;
    Camera snowView;

    struct Eave
    {
        internal Vector3 Edge, Ground, Normal;
        internal float FallSeconds;
    }

    sealed class SurfaceResidue
    {
        internal MeshRenderer Renderer;
        internal Mesh Mesh;
        internal Material Material;
        internal Texture Texture;
        internal float Started, Duration;
        internal Color Tint;
        internal Vector3[] Full, Centers, Current;

        internal bool Update(float now, bool sheltered, float ice)
        {
            if (!Renderer) return false;
            Renderer.enabled = !sheltered;
            Started += Time.unscaledDeltaTime * ice;
            float remaining = 1f - Mathf.SmoothStep(0f, 1f, (now - Started) / Duration);
            if (remaining <= 0.001f) return false;
            Material.SetFloat("_Ice", ice);
            Material.SetColor("_Tint", new Color(Tint.r, Tint.g, Tint.b, Tint.a * remaining));
            if (Full != null)
            {
                for (int i = 0; i < Full.Length; i++) Current[i] = Vector3.Lerp(Centers[i], Full[i], remaining);
                Mesh.SetVertices(Current, 0, Current.Length, UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds);
            }
            return true;
        }

        internal void Destroy()
        {
            if (Renderer) Object.Destroy(Renderer.gameObject);
            Object.Destroy(Mesh);
            Object.Destroy(Material);
            if (Texture) Object.Destroy(Texture);
        }
    }

    Vector3 WindDirection()
    {
        float angle = (pattern % 1024) * 2.399963f;
        return new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
    }

    Vector3 SafeWind(SurfaceField source, int lane)
    {
        Vector3 wind = WindDirection() * (snow ? 0.66f : GustSpeed);
        if (source.WindPaths[lane] == 0)
        {
            Vector3 end = source.Lanes[lane] + Vector3.up * 0.15f;
            Vector3 path = Vector3.up * Height - wind * (Height / (snow ? SnowSpeed : Speed));
            Vector3 start = end + path;
            bool blocked = Physics.Raycast(start, -path.normalized, path.magnitude, Solids, QueryTriggerInteraction.Ignore)
                || Physics.Raycast(end, path.normalized, path.magnitude, Solids, QueryTriggerInteraction.Ignore);
            source.WindPaths[lane] = (byte)(blocked ? 1 : 2);
        }
        return source.WindPaths[lane] == 2 ? wind : Vector3.zero;
    }

    void CreateRainExtras()
    {
        runoff = MakeParticles("Roof runoff", DropMesh(), 96);
        var shape = MeshData(
            new[] { new Vector3(-0.5f,0,0), new Vector3(0,0,0.23f), new Vector3(0.55f,0,0), new Vector3(0,0.08f,-0.23f) },
            new[] { new Color(0.44f,0.36f,0.18f), new Color(0.52f,0.43f,0.23f), new Color(0.33f,0.27f,0.13f), new Color(0.57f,0.48f,0.26f) },
            new[] { 0,1,3, 1,2,3 });
        leaves = MakeParticles("Gust leaves", shape, 48);
        ConfigureImpact(leaves);
#if !QUEST
        var rotation = leaves.rotationOverLifetime;
        rotation.enabled = true;
        rotation.separateAxes = true;
        rotation.x = 3.7f;
        rotation.z = 2.2f;
#endif

        var curtainObject = new GameObject("Distant rain curtain");
        curtainObject.layer = root.layer;
        curtainObject.transform.SetParent(root.transform, false);
        var verts = new List<Vector3>();
        var tint = new List<Color>();
        var indices = new List<int>();
        for (int sheet = 0; sheet < 3; sheet++)
        {
            float skew = (sheet - 1) * 0.34f;
            int first = verts.Count;
            for (int row = 0; row < 4; row++)
            for (int col = 0; col < 11; col++)
            {
                float x = (col - 5) * 16f, y = (row - 1) * 27f;
                verts.Add(new Vector3(x, y, sheet * 12f + x * skew));
                float edge = Mathf.Sin(col * Mathf.PI / 10f);
                float band = 0.65f + 0.35f * Mathf.PerlinNoise(col * 0.77f, sheet + 2f);
                tint.Add(new Color(0.36f,0.43f,0.50f, (row == 0 || row == 3) ? 0 : edge * band * 0.22f));
                if (row == 0 || col == 0) continue;
                int i = first + row * 11 + col;
                indices.AddRange(new[] {i-12,i-11,i-1, i-1,i-11,i});
            }
        }
        curtainObject.AddComponent<MeshFilter>().sharedMesh = MeshData(verts.ToArray(), tint.ToArray(), indices.ToArray());
        curtain = curtainObject.AddComponent<MeshRenderer>();
        curtain.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        curtainMaterial = new Material(material) { renderQueue = 2993 };
        curtain.sharedMaterial = curtainMaterial;
        curtain.enabled = false;
        CreateHaze();
    }

    void CreateHaze(bool snowy = false)
    {
        hazeTexture = new Texture2D(64, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat };
        var pattern = new Color[64 * 64];
        var shape = new System.Random(snowy ? 5821 : 4417);
        if (snowy)
        {
            // Soft, uneven flurries: a gentle base veil with scattered brighter clumps.
            for (int i = 0; i < pattern.Length; i++) pattern[i] = new Color(1, 1, 1, 0.62f);
            for (int dot = 0; dot < 90; dot++)
            {
                int cx = shape.Next(64), cy = shape.Next(64);
                float radius = 1.2f + 2.4f * (float)shape.NextDouble(), strength = 0.25f + 0.35f * (float)shape.NextDouble();
                for (int y = -4; y <= 4; y++)
                for (int x = -4; x <= 4; x++)
                {
                    float fall = 1f - Mathf.Sqrt(x * x + y * y) / radius;
                    if (fall <= 0) continue;
                    int index = ((cy + y) & 63) * 64 + ((cx + x) & 63);
                    pattern[index].a = Mathf.Min(1f, pattern[index].a + strength * fall * fall);
                }
            }
        }
        else
        for (int x = 0; x < 64; x++)
        {
            float column = 0.35f + 0.65f * (float)shape.NextDouble();
            float phase = (float)shape.NextDouble() * 64f, length = 10f + (float)shape.NextDouble() * 30f;
            for (int y = 0; y < 64; y++)
            {
                float along = Mathf.Repeat(y + phase, 64f) / length;
                float streak = along < 1f ? Mathf.Sin(along * Mathf.PI) : 0f;
                pattern[y * 64 + x] = new Color(1, 1, 1, 0.55f + 0.45f * column * streak);
            }
        }
        hazeTexture.SetPixels(pattern); hazeTexture.Apply(false, true);
        float near = snowy ? SnowHazeNear : HazeNear;
        hazeFar = snowy ? SnowHazeFar : HazeFar;
        var verts = new List<Vector3>();
        var tint = new List<Color>();
        var uv = new List<Vector2>();
        var indices = new List<int>();
        float[] heights = { -45f, -6f, 70f, 170f };
        const int segments = 64;
        var colour = snowy ? new Color(0.80f, 0.83f, 0.88f) : new Color(0.42f, 0.48f, 0.55f);
        // Snow fades in over several faint shells: one strong wall close by showed as a visible line on the ground.
        var radii = snowy ? new[] { near, 52f, 75f, 105f, hazeFar } : new[] { near, hazeFar };
        foreach (float radius in radii)
        {
            float opacity = snowy ? (radius == hazeFar ? 0.30f : 0.065f) : (radius == near ? 0.14f : 0.26f);
            float[] alpha = { 0f, opacity, opacity * 0.75f, 0f };
            float tiles = Mathf.Round(radius * 2f * Mathf.PI / (snowy ? 18f : 26f)), stretch = radius == hazeFar ? 75f : 38f;
            int first = verts.Count;
            for (int row = 0; row < heights.Length; row++)
            for (int col = 0; col <= segments; col++)
            {
                float angle = col * 2f * Mathf.PI / segments;
                verts.Add(new Vector3(Mathf.Cos(angle) * radius, heights[row], Mathf.Sin(angle) * radius));
                tint.Add(new Color(colour.r, colour.g, colour.b, alpha[row]));
                uv.Add(new Vector2(col * tiles / segments, heights[row] / stretch));
                if (row == 0 || col == 0) continue;
                int i = first + row * (segments + 1) + col;
                indices.AddRange(new[] { i - segments - 2, i - segments - 1, i - 1, i - 1, i - segments - 1, i });
            }
        }
        var mesh = MeshData(verts.ToArray(), tint.ToArray(), indices.ToArray());
        mesh.uv = uv.ToArray();
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (hazeFar * 2f + 400f));
        var go = new GameObject(snowy ? "Snow haze to the horizon" : "Rain haze to the horizon");
        go.layer = root.layer;
        hazeRings = go.transform;
        hazeRings.SetParent(root.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.allowOcclusionWhenDynamic = false;
        hazeMaterial = new Material(material) { renderQueue = 2992, mainTexture = hazeTexture };
        hazeMaterial.SetVector("_Scroll", snowy ? new Vector4(0.004f, 0.035f, 0f, 0f) : new Vector4(0f, Speed / 38f, 0f, 0f));
        hazeMaterial.SetColor("_Tint", Color.clear);
        renderer.sharedMaterial = hazeMaterial;
        renderer.enabled = false;
        hazeRenderer = renderer;
    }

    void UpdateRainCurtain(float age, float intensity)
    {
        float ahead = age - cloudBuildSeconds;
        if (curtain) UpdateCurtainBand(age, ahead, intensity);
        if (hazeMaterial)
        {
            float haze = Mathf.SmoothStep(0, 1, (ahead + 4f) / 14f) * recession * Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(intensity));
            float light = hazeLight * (1f + 0.8f * (sound?.Flash ?? 0f));
            hazeMaterial.SetColor("_Tint", new Color(light, light, light, haze));
            hazeWanted = haze > 0.005f;
            hazeRenderer.enabled = hazeWanted;
        }
    }

    void UpdateCurtainBand(float age, float ahead, float intensity)
    {
        float opacity = Mathf.SmoothStep(0, 1, (age / cloudBuildSeconds - 0.52f) * 3f) * recession;
        // The band crosses the valley once, then disperses after the opening downpour.
        opacity *= 1f - Mathf.SmoothStep(0f, 1f, (ahead - 38f) / 36f);
        Vector3 wind = WindDirection();
        Vector3 position = strikeAnchor + Vector3.up * 29f + wind * Mathf.Lerp(-280f, 125f, Mathf.Clamp01((ahead + cloudBuildSeconds) / (cloudBuildSeconds + 68f)));
        curtain.transform.SetPositionAndRotation(position, Quaternion.LookRotation(wind, Vector3.up));
        float distance = (position - weatherView.transform.position).magnitude;
        opacity *= Mathf.SmoothStep(0, 1, Mathf.InverseLerp(45f, 100f, distance));
        curtainMaterial.SetColor("_Tint", new Color(1,1,1, opacity * Mathf.Clamp01(intensity)));
        curtain.enabled = opacity > 0.005f;
    }

    void UpdateGpuSnow(float age, float precipitationAge, float intensity)
    {
        float timeLeft = shared.Duration - age;
        // Flakes thin out over the clearing period and ease in once the clouds have gathered.
        float ending = Mathf.Clamp01((timeLeft - 4f) / Mathf.Max(1f, shared.clearingSeconds - 4f));
        float opening = Mathf.SmoothStep(0f, 1f, precipitationAge / 10f);
        float gust = stormPattern.GustAt(precipitationAge) * recession;
        Vector3 wind = WindDirection() * (0.3f + 1.2f * gust);
        gpuSnow.Update(weatherView, intensity * ending * opening, wind, snowTint);
    }

    void SampleEave(SurfaceField target, RaycastHit rooftop)
    {
        foreach (var direction in EaveDirections)
        {
            Vector3 outside = rooftop.point + direction * 1.35f;
            if (!SkyHit(outside.x, outside.z, target.Center.y, out var foot) || foot.rigidbody ||
                rooftop.point.y - foot.point.y < 1.25f || rooftop.point.y - foot.point.y > 9f || foot.normal.y < 0.62f)
                continue;
            Vector3 inside = rooftop.point;
            for (int i=0;i<4;i++)
            {
                var mid = Vector3.Lerp(inside, outside, 0.5f);
                if (SkyHit(mid.x, mid.z, target.Center.y, out var hit) && hit.collider == rooftop.collider && hit.point.y > foot.point.y + 1.1f)
                    inside = hit.point;
                else
                    outside = mid;
            }
            Vector3 edge = inside + direction * 0.19f - Vector3.up * 0.04f;
            if (!Physics.Raycast(edge, Vector3.down, out var landing, 9f, Solids, QueryTriggerInteraction.Ignore)
                || landing.collider != foot.collider || landing.distance < 1.1f) continue;
            bool tooClose = false;
            foreach (var item in target.Eaves)
                if ((item.Edge - edge).sqrMagnitude < 0.85f) { tooClose = true; break; }
            if (tooClose) continue;
            target.Eaves.Add(new Eave { Edge=edge, Ground=landing.point, Normal=landing.normal, FallSeconds=(landing.distance - 0.06f) / 10f });
            return;
        }
    }

    void EmitRunoff(float dt, float intensity)
    {
        var eaves = field.Eaves;
        runoffBudget += dt * Mathf.Min(28, eaves.Count * 1.15f) * intensity;
        while (eaves.Count > 0 && runoffBudget >= 1f)
        {
            runoffBudget--;
            var eave = eaves[random.Next(eaves.Count)];
            if ((eave.Edge - weatherView.transform.position).sqrMagnitude > 30f * 30f ||
                weatherRegions.Crosses(eave.Edge, eave.Ground)) continue;
            var p = new WeatherParticle
            {
                position=eave.Edge, velocity=Vector3.down * 10f, startLifetime=eave.FallSeconds,
                startSize=Mathf.Lerp(0.09f,0.14f,Unit()), startColor=new Color(0.77f,0.87f,0.96f,0.8f)
            };
            runoff.Emit(p, 1);
            // Eaves have different heights, so each drop keeps its own arrival time.
            runoffArrivals.Add(new Impact {point=eave.Ground, normal=eave.Normal, time=Time.time + eave.FallSeconds});
        }
        for (int i = runoffArrivals.Count - 1; i >= 0; i--)
        {
            if (runoffArrivals[i].time > Time.time) continue;
            EmitSplash(runoffArrivals[i]);
            runoffArrivals.RemoveAt(i);
        }
    }

    readonly List<Impact> runoffArrivals = new List<Impact>(32);

    void EmitLeaves(float dt, float gust)
    {
        leafBudget += dt * gust * 11f;
        while (leafBudget >= 1f)
        {
            leafBudget--;
            if (field.Count == 0) return;
            Vector3 ground = field.Lanes[random.Next(field.Count)];
            if ((ground - weatherView.transform.position).sqrMagnitude > 29f * 29f ||
                Mathf.Abs(ground.y - weatherView.transform.position.y) > 2.6f) continue;
            Vector3 start = ground + Vector3.up * (0.32f + Unit() * 0.43f);
            Vector3 direction = WindDirection();
            const float travel = 4.2f;
            Vector3 end = start + direction * travel;
            Vector3 middle = Vector3.Lerp(start, end, 0.5f);
            if (weatherRegions.Crosses(start,end) || Physics.Raycast(start,direction,travel,Solids,QueryTriggerInteraction.Ignore) ||
                !SkyHit(end.x,end.z,start.y,out var endSurface) || endSurface.point.y > end.y - 0.12f ||
                !SkyHit(middle.x,middle.z,start.y,out var middleSurface) || middleSurface.point.y > middle.y - 0.12f) continue;
            leaves.Emit(new WeatherParticle
            {
                position=start, velocity=direction * 4.5f, startLifetime=travel/4.5f,
                startSize=0.12f + Unit()*0.12f, startColor=new Color(0.75f,0.82f,0.75f,0.83f),
                rotation3D=new Vector3(Unit()*180,Unit()*360,Unit()*120)
            }, 1);
        }
    }

    Mesh FindNativeSnowflakes()
    {
        var prefab = Resources.Load<GameObject>("network prefabs/SnowfallEffect");
        if (!prefab) return null;
        foreach (var renderer in prefab.GetComponentsInChildren<ParticleSystemRenderer>(true))
        {
            if (renderer.gameObject.name != "PS_Snowfall" || !renderer.mesh) continue;
            LoggerInstance.Msg("Using ATT's built-in PS_Snowfall mesh.");
            return renderer.mesh;
        }
        return null;
    }

    Mesh SnowflakeMesh()
    {
        var positions = new List<Vector3>(72);
        var tint = new List<Color>(72);
        var indices = new List<int>(108);
        for (int plane = 0; plane < 2; plane++)
        for (int arm = 0; arm < 6; arm++)
        {
            float angle = arm * Mathf.PI / 3f;
            Quaternion orientation = Quaternion.Euler(plane * 90f, 0, angle * Mathf.Rad2Deg);
            int first = positions.Count;
            // Wide inner shoulders and a tapered tip read as a crystal at headset resolution.
            positions.Add(orientation * new Vector3(-0.10f,0,0));
            positions.Add(orientation * new Vector3(0.10f,0,0));
            positions.Add(orientation * new Vector3(0.13f,0.24f,0));
            positions.Add(orientation * new Vector3(0,0.5f,0));
            positions.Add(orientation * new Vector3(-0.13f,0.24f,0));
            for (int i = 0; i < 5; i++) tint.Add(new Color(0.91f,0.96f,1f,i == 3 ? 0.69f : 1f));
            indices.AddRange(new[] {first,first+1,first+2, first,first+2,first+4, first+4,first+2,first+3});
        }
        return MeshData(positions.ToArray(), tint.ToArray(), indices.ToArray());
    }

    void UpdateSnowCover(float age, StormPattern storm)
    {
        if (!snowScreenShader || !snowScreenShader.isSupported) return;
        if (snowProjection == null)
            snowProjection = new SnowProjection(snowScreenShader,root.layer,SkyHit);
        snowView = weatherView;
        storm.Evaluate(age, out _, out float snowDose);
        snowProjection.Coverage = Mathf.SmoothStep(0,1f,snowDose / 38f);
        snowProjection.Brightness = SnowBrightness;
        snowProjection.Draw(weatherView,daylight);
    }

    void RetireSurfaceCover()
    {
        if (puddleRenderer && puddleRenderer.enabled && waterMaterial)
        {
            var centers = new Vector3[wetVertices.Length];
            int vertex=0;
            foreach (var patch in pools)
                foreach (var point in patch) centers[vertex++] = patch[0];
            Retire(new SurfaceResidue {
                Renderer=puddleRenderer, Mesh=puddleMesh, Material=waterMaterial, Texture=waterTexture,
                Full=(Vector3[])wetVertices.Clone(), Current=wetVertices, Centers=centers, Duration=150f + (shared ? shared.Cold/5f : 0f)
            });
            waterMaterial = null;
            waterTexture = null;
        }
        if (snowProjection != null && snowProjection.Coverage > 0.001f)
        {
            meltingSnow?.Destroy();
            meltingSnow = snowProjection;
            meltCoverage = snowProjection.Coverage;
            meltStarted = Time.unscaledTime;
            snowProjection = null;
        }
    }

    void Retire(SurfaceResidue item)
    {
        meshes.Remove(item.Mesh);
        item.Renderer.transform.SetParent(null, true);
        item.Started = Time.unscaledTime;
        item.Tint = item.Material.GetColor("_Tint");
        residue.Add(item);
    }

    void UpdateSurfaceResidue()
    {
        if (meltingSnow != null)
        {
            meltingSnow.Coverage = meltCoverage * (1f - Mathf.SmoothStep(0,1,(Time.unscaledTime-meltStarted)/240f));
            if (meltingSnow.Coverage <= 0.001f) { meltingSnow.Destroy(); meltingSnow = null; }
            else if (weatherSheltered) meltingSnow.Hide();
            else meltingSnow.Draw(snowView && snowView.isActiveAndEnabled ? snowView : FindView(),daylight);
        }
        for (int i = residue.Count - 1; i >= 0; i--)
        {
            if (residue[i].Update(Time.unscaledTime, weatherSheltered, shared ? Mathf.Clamp01(shared.Cold/110f) : 0f)) continue;
            residue[i].Destroy();
            residue.RemoveAt(i);
        }
    }

    void ClearSurfaceResidue()
    {
#if !QUEST
        wetWorld?.Dispose();
#endif
        foreach (var item in residue) item.Destroy();
        residue.Clear();
        meltingSnow?.Destroy(); meltingSnow = null;
    }

#if !QUEST
    bool wetWorldOff;

    void UpdateWetWorld()
    {
        if (wetWorld == null) return;
        if (wetSurfaces != null && !wetSurfaces.Value)
        {
            if (!wetWorldOff) wetWorld.Dispose();
            wetWorldOff = true;
            return;
        }
        wetWorldOff = false;
        if (Time.unscaledTime >= nextWetView || !wetView || !wetView.isActiveAndEnabled)
        {
            wetView = weatherView && weatherView.isActiveAndEnabled ? weatherView : FindView();
            nextWetView = Time.unscaledTime + 2f;
        }
        bool snowing = root && snow && shared && shared.active;
        wetWorld.Update(wetView, wetRain, snowing, weatherSheltered, !snowing);
        wetRain = 0f;
    }
#endif

    void ResetRainExtras()
    {
        if (curtainMaterial) Object.Destroy(curtainMaterial);
        if (hazeMaterial) Object.Destroy(hazeMaterial);
        if (hazeTexture) Object.Destroy(hazeTexture);
        hazeMaterial = null; hazeTexture = null; hazeRings = null; hazeRenderer = null; hazeWanted = false;
        snowProjection?.Destroy(); snowProjection = null;
        curtain = null; curtainMaterial = null;
        runoffArrivals.Clear();
        runoffBudget = leafBudget = 0;
    }
}
