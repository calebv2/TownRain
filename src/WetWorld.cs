#if !QUEST
using System.Collections.Generic;
using System.Linq;
using Alta.Woodcutting;
using UnityEngine;
using Object = UnityEngine.Object;

// The world after rain: exposed scenery near the player darkens and turns glossier while it is wet,
// then dries over several minutes, and trees and roof eaves keep dripping for a while after the rain stops.
// Surfaces are changed only through per-renderer property blocks, never by editing shared materials,
// and renderers that already carry the game's own property block are left alone.
internal sealed class WetWorld
{
    const float Radius = 40f, ForgetRadius = 55f, ScanSeconds = 1.5f;
    const float SoakSeconds = 75f, DrySeconds = 480f, SnowDrySeconds = 120f;
    const float Darkest = 0.62f, WetGloss = 0.6f, DripRange = 22f;
    static readonly string[] ColorNames = { "_Color", "_BaseColor" };
    static readonly string[] GlossNames = { "_Glossiness", "_Smoothness" };

    sealed class Surface
    {
        internal Renderer Renderer;
        internal bool Exposed, Whole;
        internal int[] Slots;            // material indexes that take wetness
        internal int[] ColorIds, GlossIds;
        internal Color[] BaseColors;
        internal float[] BaseGloss;
        internal float Applied;
    }

    struct Eave { internal Vector3 Edge, Ground, Normal; }
    struct Landing { internal Vector3 Point, Normal; internal float Time; }

    readonly Shader shader;
    readonly Dictionary<int, Surface> surfaces = new Dictionary<int, Surface>();
    readonly List<Surface> active = new List<Surface>();
    readonly Collider[] nearby = new Collider[2048];
    readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
    readonly HashSet<int> trees = new HashSet<int>();
    readonly List<Vector3> canopy = new List<Vector3>();
    readonly List<Eave> eaves = new List<Eave>();
    readonly List<Landing> landings = new List<Landing>(64);
    readonly Dictionary<string, int> census = new Dictionary<string, int>();
    readonly System.Random random = new System.Random();
    readonly MelonLoader.MelonLogger.Instance log;
    GameObject body;
    ParticleSystem drips, rings;
    Material material;
    readonly List<Mesh> meshes = new List<Mesh>();
    float wetness, nextScan, dripBudget, eaveBudget;
    int cursor;
    bool censusLogged;

    internal float Wetness => wetness;

    internal WetWorld(Shader shader, MelonLoader.MelonLogger.Instance log)
    {
        this.shader = shader;
        this.log = log;
    }

    // rain: 0 to 1, how hard it is raining now (0 when it is not). snowing: snow is falling.
    internal void Update(Camera view, float rain, bool snowing, bool sheltered, bool dripsAllowed)
    {
        float dt = Mathf.Min(Time.deltaTime, 0.1f);
        if (rain > 0.01f) wetness = Mathf.Min(1f, wetness + dt * rain / SoakSeconds);
        else wetness = Mathf.Max(0f, wetness - dt / (snowing ? SnowDrySeconds : DrySeconds));
        if (!view) return;
        Vector3 head = view.transform.position;
        if (wetness > 0f && Time.unscaledTime >= nextScan && !sheltered)
        {
            nextScan = Time.unscaledTime + ScanSeconds;
            Scan(head, rain <= 0.01f && dripsAllowed);
        }
        ApplySome(head);
        UpdateDrips(view, head, rain, sheltered || !dripsAllowed);
        if (wetness <= 0f && active.Count == 0 && surfaces.Count > 0) { surfaces.Clear(); trees.Clear(); canopy.Clear(); }
    }

    internal void ClearEaves() => eaves.Clear();
    internal void AddEave(Vector3 edge, Vector3 ground, Vector3 normal)
    {
        if (eaves.Count < 200) eaves.Add(new Eave { Edge = edge, Ground = ground, Normal = normal });
    }

    void Scan(Vector3 head, bool findTrees)
    {
        int count = Physics.OverlapSphereNonAlloc(head, Radius, nearby, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var collider = nearby[i];
            if (!collider) continue;
            var owner = collider.attachedRigidbody;
            if (owner && !owner.isKinematic) continue;
            if (findTrees) FindCanopy(collider);
            var renderer = collider.GetComponent<MeshRenderer>();
            if (!renderer && collider.transform.parent) renderer = collider.transform.parent.GetComponent<MeshRenderer>();
            if (!renderer || surfaces.ContainsKey(renderer.GetInstanceID())) continue;
            var surface = Inspect(renderer, collider);
            surfaces[renderer.GetInstanceID()] = surface;
            if (surface.Exposed) active.Add(surface);
        }
        if (!censusLogged && surfaces.Count >= 150)
        {
            censusLogged = true;
            log.Msg("Wet surfaces: " + active.Count + " of " + surfaces.Count + " nearby renderers take wetness. Shaders: " +
                string.Join(", ", census.OrderByDescending(p => p.Value).Take(10).Select(p => p.Key + " x" + p.Value)));
            log.Msg("Tree drips: " + trees.Count + " trees, " + canopy.Count + " canopy points.");
        }
    }

    Surface Inspect(Renderer renderer, Collider collider)
    {
        var surface = new Surface { Renderer = renderer };
        if (!renderer.enabled || renderer.HasPropertyBlock()) return surface;
        var bounds = renderer.bounds;
        // Big pieces such as terrain are always out in the weather. Smaller ones must see the sky.
        if (bounds.size.x < 8f && bounds.size.z < 8f)
        {
            var top = new Vector3(bounds.center.x, bounds.max.y + 0.05f, bounds.center.z);
            foreach (var hit in Physics.RaycastAll(top, Vector3.up, 80f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider == collider) continue;
                var owner = hit.rigidbody;
                if (!owner || owner.isKinematic) return surface;
            }
        }
        var materials = renderer.sharedMaterials;
        var slots = new List<int>();
        var colorIds = new List<int>();
        var glossIds = new List<int>();
        var colors = new List<Color>();
        var gloss = new List<float>();
        for (int m = 0; m < materials.Length; m++)
        {
            var material = materials[m];
            if (!material || material.renderQueue > 2500) continue;
            string name = material.shader ? material.shader.name : "?";
            int colorId = -1, glossId = -1;
            foreach (var property in ColorNames) if (material.HasProperty(property)) { colorId = Shader.PropertyToID(property); break; }
            foreach (var property in GlossNames) if (material.HasProperty(property)) { glossId = Shader.PropertyToID(property); break; }
            census.TryGetValue(name + (colorId < 0 ? " (no colour)" : ""), out int seen);
            census[name + (colorId < 0 ? " (no colour)" : "")] = seen + 1;
            if (colorId < 0) continue;
            slots.Add(m); colorIds.Add(colorId); glossIds.Add(glossId);
            colors.Add(material.GetColor(colorId));
            gloss.Add(glossId < 0 ? 0f : material.GetFloat(glossId));
        }
        if (slots.Count == 0) return surface;
        surface.Exposed = true;
        surface.Whole = materials.Length == 1;
        surface.Slots = slots.ToArray(); surface.ColorIds = colorIds.ToArray(); surface.GlossIds = glossIds.ToArray();
        surface.BaseColors = colors.ToArray(); surface.BaseGloss = gloss.ToArray();
        return surface;
    }

    void ApplySome(Vector3 head)
    {
        int budget = Mathf.Min(active.Count, 90);
        for (int step = 0; step < budget && active.Count > 0; step++)
        {
            if (cursor >= active.Count) cursor = 0;
            var surface = active[cursor];
            var renderer = surface.Renderer;
            if (!renderer)
            {
                active.RemoveAt(cursor);
                continue;
            }
            bool far = (renderer.bounds.ClosestPoint(head) - head).sqrMagnitude > ForgetRadius * ForgetRadius;
            float target = far ? 0f : wetness;
            if (Mathf.Abs(target - surface.Applied) >= 0.025f || (target == 0f && surface.Applied > 0f))
                Apply(surface, target);
            if (far && surface.Applied == 0f)
            {
                active.RemoveAt(cursor);
                surfaces.Remove(renderer.GetInstanceID());
                continue;
            }
            cursor++;
        }
    }

    void Apply(Surface surface, float amount)
    {
        var renderer = surface.Renderer;
        bool whole = surface.Whole;
        for (int i = 0; i < surface.Slots.Length; i++)
        {
            if (amount <= 0f)
            {
                if (whole) renderer.SetPropertyBlock(null); else renderer.SetPropertyBlock(null, surface.Slots[i]);
                continue;
            }
            block.Clear();
            var color = surface.BaseColors[i];
            float dark = Mathf.Lerp(1f, Darkest, amount);
            block.SetColor(surface.ColorIds[i], new Color(color.r * dark, color.g * dark, color.b * dark, color.a));
            if (surface.GlossIds[i] >= 0)
            {
                float baseGloss = surface.BaseGloss[i];
                block.SetFloat(surface.GlossIds[i], Mathf.Lerp(baseGloss, Mathf.Max(baseGloss, WetGloss), amount));
            }
            if (whole) renderer.SetPropertyBlock(block); else renderer.SetPropertyBlock(block, surface.Slots[i]);
        }
        surface.Applied = amount;
    }

    void FindCanopy(Collider collider)
    {
        var tree = collider.GetComponentInParent<WoodcutTree>();
        if (!tree || !trees.Add(tree.GetInstanceID())) return;
        float trunk = tree.transform.position.y;
        int before = canopy.Count;
        var pending = new Stack<WoodcutTree.MapNode>();
        if (tree.Root != null) pending.Push(tree.Root);
        while (pending.Count > 0 && canopy.Count - before < 24)
        {
            var node = pending.Pop();
            foreach (var attachment in node.Attachments)
                if (attachment && attachment.transform.position.y > trunk + 2f) canopy.Add(attachment.transform.position);
            foreach (var child in node.Children.Values) pending.Push(child);
        }
        if (canopy.Count > before) return;
        // No leaf attachments: spread drip points under the top of the tree's colliders.
        var colliders = tree.GetComponentsInChildren<Collider>();
        if (colliders.Length == 0) return;
        var bounds = colliders[0].bounds;
        foreach (var part in colliders) bounds.Encapsulate(part.bounds);
        if (bounds.size.y < 4f) return;
        for (int i = 0; i < 6; i++)
            canopy.Add(new Vector3(bounds.center.x, bounds.max.y - Mathf.Min(2f, bounds.size.y * 0.3f), bounds.center.z));
    }

    void UpdateDrips(Camera view, Vector3 head, float rain, bool hidden)
    {
        if (hidden)
        {
            if (body && body.activeSelf) body.SetActive(false);
            landings.Clear();
            return;
        }
        if (body && !body.activeSelf) body.SetActive(true);
        float strength = rain > 0.01f ? 0f : Mathf.Pow(wetness, 1.5f);
        if (strength > 0.01f && !body) CreateDrips(view);
        if (!body) return;
        float dt = Mathf.Min(Time.deltaTime, 0.1f);
        dripBudget += dt * strength * Mathf.Min(45f, canopy.Count * 0.6f);
        eaveBudget += dt * strength * Mathf.Min(18f, eaves.Count * 0.8f);
        while (dripBudget >= 1f && canopy.Count > 0)
        {
            dripBudget--;
            var leaf = canopy[random.Next(canopy.Count)];
            if ((leaf - head).sqrMagnitude > DripRange * DripRange) continue;
            float angle = (float)random.NextDouble() * Mathf.PI * 2f, reach = Mathf.Sqrt((float)random.NextDouble()) * 1.6f;
            var start = leaf + new Vector3(Mathf.Cos(angle) * reach, -0.3f - (float)random.NextDouble() * 0.6f, Mathf.Sin(angle) * reach);
            Drop(start, 0.2f);
        }
        dripBudget = Mathf.Min(dripBudget, 4f);
        while (eaveBudget >= 1f && eaves.Count > 0)
        {
            eaveBudget--;
            var eave = eaves[random.Next(eaves.Count)];
            if ((eave.Edge - head).sqrMagnitude > DripRange * DripRange) continue;
            Drop(eave.Edge + new Vector3((float)random.NextDouble() - 0.5f, 0, (float)random.NextDouble() - 0.5f) * 0.4f, 0.5f);
        }
        eaveBudget = Mathf.Min(eaveBudget, 4f);
        for (int i = landings.Count - 1; i >= 0; i--)
        {
            if (landings[i].Time > Time.time) continue;
            var landing = landings[i];
            landings.RemoveAt(i);
            rings.Emit(new ParticleSystem.EmitParams
            {
                position = landing.Point + landing.Normal * 0.01f,
                rotation3D = Quaternion.FromToRotation(Vector3.up, landing.Normal).eulerAngles,
                velocity = Vector3.zero, startSize = 0.1f + (float)random.NextDouble() * 0.06f,
                startLifetime = 0.35f, startColor = new Color(0.75f, 0.86f, 0.94f, 0.55f)
            }, 1);
        }
        if (wetness <= 0f && landings.Count == 0 && body) DestroyDrips();
    }

    void Drop(Vector3 start, float speed)
    {
        if (!Physics.Raycast(start, Vector3.down, out var hit, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
            hit.distance < 0.4f) return;
        float g = Mathf.Max(1f, -Physics.gravity.y);
        float seconds = (-speed + Mathf.Sqrt(speed * speed + 2f * g * hit.distance)) / g;
        drips.Emit(new ParticleSystem.EmitParams
        {
            position = start, velocity = Vector3.down * speed, startLifetime = seconds,
            startSize = 0.05f + (float)random.NextDouble() * 0.03f, startColor = new Color(0.8f, 0.9f, 1f, 0.8f)
        }, 1);
        if (landings.Count < 64) landings.Add(new Landing { Point = hit.point, Normal = hit.normal, Time = Time.time + seconds });
    }

    void CreateDrips(Camera view)
    {
        if (!shader || !shader.isSupported) return;
        int layer = 0;
        for (int l = 0; l < 32; l++) if ((view.cullingMask & (1 << l)) != 0) { layer = l; break; }
        body = new GameObject("TownRain wet world") { layer = layer };
        material = new Material(shader);
        drips = Particles("Tree and eave drips", DropMesh(), 160, layer, gravity: true);
        rings = Particles("Drip rings", RingMesh(), 120, layer, gravity: false);
        var size = rings.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0.15f, 1, 1));
        var fade = rings.colorOverLifetime;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) });
        fade.enabled = true;
        fade.color = gradient;
    }

    ParticleSystem Particles(string name, Mesh mesh, int cap, int layer, bool gravity)
    {
        var go = new GameObject(name) { layer = layer };
        go.transform.SetParent(body.transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = cap;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        main.gravityModifier = gravity ? 1f : 0f;
        var emission = ps.emission; emission.enabled = false;
        var shape = ps.shape; shape.enabled = false;
        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Mesh;
        renderer.mesh = mesh;
        renderer.alignment = ParticleSystemRenderSpace.World;
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        ps.Play();
        return ps;
    }

    Mesh DropMesh()
    {
        // A small teardrop: wide below, pointed above.
        var v = new[] { new Vector3(0, -0.5f, 0), new Vector3(0.28f, -0.2f, 0), new Vector3(0, -0.2f, 0.28f),
            new Vector3(-0.28f, -0.2f, 0), new Vector3(0, -0.2f, -0.28f), new Vector3(0, 0.6f, 0) };
        var c = new[] { new Color(0.9f, 0.96f, 1f), new Color(0.7f, 0.82f, 0.92f), new Color(0.85f, 0.92f, 1f),
            new Color(0.62f, 0.75f, 0.86f), new Color(0.8f, 0.9f, 0.98f), new Color(0.95f, 0.98f, 1f, 0.6f) };
        var t = new[] { 0,2,1, 0,3,2, 0,4,3, 0,1,4, 5,1,2, 5,2,3, 5,3,4, 5,4,1 };
        return Build(v, c, t);
    }

    Mesh RingMesh()
    {
        var v = new Vector3[24]; var c = new Color[24]; var t = new int[72];
        for (int i = 0; i < 12; i++)
        {
            float a = i * Mathf.PI / 6;
            var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            int j = 2 * i, next = (j + 2) % 24;
            v[j] = dir * 0.5f; v[j + 1] = dir * 0.42f;
            c[j] = c[j + 1] = Color.white;
            int k = i * 6;
            t[k] = j; t[k + 1] = j + 1; t[k + 2] = next; t[k + 3] = next; t[k + 4] = j + 1; t[k + 5] = next + 1;
        }
        return Build(v, c, t);
    }

    Mesh Build(Vector3[] v, Color[] c, int[] t)
    {
        var mesh = new Mesh { vertices = v, colors = c, triangles = t };
        mesh.RecalculateBounds();
        meshes.Add(mesh);
        return mesh;
    }

    void DestroyDrips()
    {
        if (body) Object.Destroy(body);
        if (material) Object.Destroy(material);
        foreach (var mesh in meshes) if (mesh) Object.Destroy(mesh);
        meshes.Clear();
        body = null; material = null; drips = null; rings = null;
        landings.Clear(); eaves.Clear();
        dripBudget = eaveBudget = 0;
    }

    // Puts every touched renderer back the way it was.
    internal void Dispose()
    {
        foreach (var surface in active) if (surface.Renderer && surface.Applied > 0f) Apply(surface, 0f);
        active.Clear(); surfaces.Clear(); trees.Clear(); canopy.Clear();
        DestroyDrips();
        wetness = 0f;
    }
}
#endif
