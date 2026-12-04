using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

// A branching cloud-to-ground bolt drawn with a few additive LineRenderers.
// The channel is built once per strike; return strokes re-light the same channel.
internal sealed class LightningBolt
{
    sealed class Branch
    {
        internal Vector3[] World;
        internal Vector3[] Drawn;
        internal LineRenderer Core, Glow;
        internal float Weight;
        internal bool LeaderOnly;
    }

    readonly GameObject root;
    readonly Material material;
    readonly List<Branch> branches = new List<Branch>();
    int built = int.MinValue;
    Vector3 ground, top;

    internal LightningBolt(Transform parent, Shader shader)
    {
        root = new GameObject("TownRain lightning bolt");
        root.transform.SetParent(parent, false);
        material = new Material(shader) { renderQueue = 3005 };
        material.SetFloat("_Bolt", 1f);
        material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
        material.SetColor("_Tint", Color.white);
    }

    internal Vector3 Top => top;

    internal void Build(int seed, Vector3 groundPoint)
    {
        if (built == seed && ground == groundPoint) return;
        built = seed; ground = groundPoint;
        var random = new System.Random(seed * 7919 + 17);
        float Unit() => (float)random.NextDouble();
        float height = Mathf.Lerp(250f, 340f, Unit());
        top = ground + new Vector3((Unit() - 0.5f) * 120f, height, (Unit() - 0.5f) * 120f);
        int used = 0;
        var main = Jagged(random, top, ground, 6, 0.16f);
        Use(used++, main, 1f, false);
        int forks = 2 + random.Next(3);
        for (int f = 0; f < forks; f++)
        {
            int from = (int)(main.Length * Mathf.Lerp(0.12f, 0.62f, Unit()));
            Vector3 start = main[from];
            float remaining = start.y - ground.y;
            Vector3 heading = (main[Math.Min(main.Length - 1, from + 4)] - start).normalized;
            Vector3 side = new Vector3(Unit() - 0.5f, 0, Unit() - 0.5f).normalized;
            Vector3 end = start + (heading * 0.6f + side * 0.75f + Vector3.down * 0.35f).normalized * remaining * Mathf.Lerp(0.28f, 0.5f, Unit());
            var fork = Jagged(random, start, end, 4, 0.2f);
            Use(used++, fork, Mathf.Lerp(0.35f, 0.6f, Unit()), true);
            if (f == 0)
            {
                int twig = fork.Length / 2;
                Vector3 twigEnd = fork[twig] + (end - start).normalized * remaining * 0.16f + side * remaining * 0.1f + Vector3.down * remaining * 0.08f;
                Use(used++, Jagged(random, fork[twig], twigEnd, 3, 0.22f), 0.25f, true);
            }
        }
        for (int i = used; i < branches.Count; i++) { branches[i].Core.enabled = false; branches[i].Glow.enabled = false; branches[i].World = null; }
    }

    // Midpoint displacement gives the jagged, self-similar look of a real channel.
    static Vector3[] Jagged(System.Random random, Vector3 from, Vector3 to, int levels, float roughness)
    {
        int count = (1 << levels) + 1;
        var points = new Vector3[count];
        points[0] = from; points[count - 1] = to;
        float offset = Vector3.Distance(from, to) * roughness;
        for (int step = count - 1; step > 1; step /= 2, offset *= 0.56f)
            for (int i = step / 2; i < count; i += step)
            {
                Vector3 middle = (points[i - step / 2] + points[i + step / 2]) * 0.5f;
                points[i] = middle + new Vector3((float)random.NextDouble() - 0.5f, ((float)random.NextDouble() - 0.5f) * 0.4f,
                    (float)random.NextDouble() - 0.5f) * (2f * offset);
            }
        return points;
    }

    void Use(int index, Vector3[] points, float weight, bool leaderOnly)
    {
        while (branches.Count <= index)
        {
            var branch = new Branch { Core = Line("Core"), Glow = Line("Glow") };
            branches.Add(branch);
        }
        var b = branches[index];
        b.World = points; b.Weight = weight; b.LeaderOnly = leaderOnly;
        if (b.Drawn == null || b.Drawn.Length != points.Length) b.Drawn = new Vector3[points.Length];
        b.Core.positionCount = b.Glow.positionCount = points.Length;
        var taper = leaderOnly ? AnimationCurve.Linear(0, 1, 1, 0.25f) : AnimationCurve.Linear(0, 0.8f, 1, 1);
        b.Core.widthCurve = taper; b.Glow.widthCurve = taper;
    }

    LineRenderer Line(string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root.transform, false);
        var line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.sharedMaterial = material;
        line.textureMode = LineTextureMode.Stretch;
        line.numCapVertices = 0;
        line.numCornerVertices = 1;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.allowOcclusionWhenDynamic = false;
        line.enabled = false;
        return line;
    }

    // brightness: current stroke level. leader: how much of the stepped-leader forks remain lit.
    internal void Show(Camera view, int layer, float brightness, float leader)
    {
        Vector3 head = view.transform.position;
        float distance = Mathf.Max(Vector3.Distance(head, ground), Vector3.Distance(head, top));
        // Beyond the far plane, draw the same shape closer along each view ray. It looks identical.
        float scale = Mathf.Min(1f, view.farClipPlane * 0.9f / Mathf.Max(1f, distance));
        float viewDistance = Vector3.Distance(head, (ground + top) * 0.5f) * scale;
        float core = Mathf.Max(0.3f, viewDistance * 0.0021f);
        foreach (var b in branches)
        {
            if (b.World == null) continue;
            float level = brightness * b.Weight * (b.LeaderOnly ? leader : 1f);
            bool on = level > 0.01f;
            b.Core.enabled = b.Glow.enabled = on;
            if (!on) continue;
            for (int i = 0; i < b.World.Length; i++) b.Drawn[i] = head + (b.World[i] - head) * scale;
            b.Core.SetPositions(b.Drawn); b.Glow.SetPositions(b.Drawn);
            b.Core.gameObject.layer = b.Glow.gameObject.layer = layer;
            b.Core.widthMultiplier = core * Mathf.Lerp(0.55f, 1f, b.Weight);
            b.Glow.widthMultiplier = core * 8f * Mathf.Lerp(0.6f, 1f, b.Weight);
            var white = new Color(0.86f, 0.9f, 1f, Mathf.Clamp01(level));
            var halo = new Color(0.5f, 0.6f, 1f, Mathf.Clamp01(level * 0.32f));
            b.Core.startColor = b.Core.endColor = white;
            b.Glow.startColor = b.Glow.endColor = halo;
        }
    }

    internal void Hide()
    {
        foreach (var b in branches) { b.Core.enabled = false; b.Glow.enabled = false; }
    }

    internal void Destroy()
    {
        if (root) Object.Destroy(root);
        if (material) Object.Destroy(material);
    }
}
