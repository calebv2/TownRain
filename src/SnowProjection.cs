using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Apply the exposure grid only to opaque geometry found by the outdoor surface scan.
internal sealed class SnowProjection
{
    const CameraEvent Stage = CameraEvent.BeforeForwardAlpha;
    readonly Material overlay;
    readonly Texture2D surfaceHeights;
    readonly Mesh sampledGround;
    readonly Material groundOverlay;
    readonly Dictionary<MeshRenderer, List<int>> receivers = new Dictionary<MeshRenderer, List<int>>();
    readonly Dictionary<Camera, CommandBuffer> views = new Dictionary<Camera, CommandBuffer>();
    readonly List<Camera> removed = new List<Camera>();
    int requestedFrame = -99;
    Camera playerView;
#if QUEST
    readonly Camera.CameraCallback callback;
#endif
    internal float Coverage;

    internal SnowProjection(Shader shader, Vector3 minimum, float spacing, int side,
        Vector3[] points, Collider[] surfaces, Vector3[] normals)
    {
        surfaceHeights = new Texture2D(side,side,TextureFormat.RGBAFloat,false,true)
        {
            filterMode=FilterMode.Point, wrapMode=TextureWrapMode.Clamp
        };
        var pixels = new Color[points.Length];
        for (int i=0;i<points.Length;i++)
            pixels[i]=new Color(points[i].y, ReferenceEquals(surfaces[i], null) ? 0f : 1f, 0f, 0f);
        surfaceHeights.SetPixels(pixels);
        surfaceHeights.Apply(false,true);
        overlay = new Material(shader) { enableInstancing = true };
        overlay.SetTexture("_SnowHeights",surfaceHeights);
        overlay.SetVector("_SnowGrid",new Vector4(minimum.x,minimum.z,spacing,side));
        var unique = new HashSet<Collider>();
        var ground = new HashSet<Collider>();
        foreach (var surface in surfaces)
        {
            if (ReferenceEquals(surface, null) || !unique.Add(surface) || !surface || surface.attachedRigidbody) continue;
            if (surface.GetComponentInParent<Animator>()) continue;
            var renderer = surface.GetComponent<MeshRenderer>();
            if (!renderer)
            {
                ground.Add(surface);
                continue;
            }
            if (receivers.ContainsKey(renderer)) continue;
            var slots = new List<int>();
            var materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                var material = materials[i];
                if (!material || material.renderQueue > 2500 ||
                    material.GetTag("RenderType", false, "Opaque") != "Opaque" ||
                    material.IsKeywordEnabled("_ALPHATEST_ON")) continue;
                string label = (renderer.name + " " + material.name + " " + material.shader.name).ToLowerInvariant();
                if (label.Contains("foliage") || label.Contains("grassblade") || label.Contains("grass blade") ||
                    label.Contains("vegetation") || label.Contains("leaves")) continue;
                slots.Add(i);
            }
            receivers.Add(renderer, slots);
        }
        sampledGround = BuildGroundMesh(side, points, normals, surfaces, ground);
        if (sampledGround)
        {
            groundOverlay = new Material(overlay);
            groundOverlay.SetTexture("_SnowHeights", surfaceHeights);
            groundOverlay.SetVector("_SnowGrid", new Vector4(minimum.x, minimum.z, spacing, side));
            groundOverlay.SetInt("_DepthTest", (int)CompareFunction.LessEqual);
        }
#if QUEST
        callback = (Camera.CameraCallback)new System.Action<Camera>(Prepare);
        Camera.onPreCull += callback;
#else
        Camera.onPreCull += Prepare;
#endif
    }

    static Mesh BuildGroundMesh(int side, Vector3[] points, Vector3[] normals, Collider[] surfaces, HashSet<Collider> ground)
    {
        if (ground.Count == 0) return null;
        var vertices = new Vector3[points.Length];
        var triangles = new List<int>();
        var owners = new int[points.Length];
        Collider last = null;
        int owner = 0;
        for (int i = 0; i < points.Length; i++)
        {
            var current = surfaces[i];
            if (!ReferenceEquals(current, last))
            {
                owner = !ReferenceEquals(current, null) && ground.Contains(current) ? current.GetInstanceID() : 0;
                last = current;
            }
            owners[i] = owner;
            vertices[i] = points[i] + normals[i] * 0.015f;
        }
        for (int z = 0; z < side - 1; z++)
        for (int x = 0; x < side - 1; x++)
        {
            int a = z * side + x;
            AddTriangle(a, a + side, a + 1);
            AddTriangle(a + 1, a + side, a + side + 1);
        }
        if (triangles.Count == 0) return null;
        var mesh = new Mesh { name = "TownRain outdoor ground" };
        mesh.vertices = vertices;
        mesh.normals = normals;
        mesh.triangles = triangles.ToArray();
        mesh.UploadMeshData(true);
        return mesh;

        void AddTriangle(int a, int b, int c)
        {
            if (owners[a] == 0 || owners[a] != owners[b] || owners[a] != owners[c]) return;
            // A consistent tangent plane keeps the coating from bridging steps or cliffs.
            Vector3 ab = points[b] - points[a], ac = points[c] - points[a];
            if (Mathf.Abs(Vector3.Dot(normals[a], ab)) > .09f ||
                Mathf.Abs(Vector3.Dot(normals[a], ac)) > .09f ||
                Mathf.Abs(Vector3.Dot(normals[b], ac-ab)) > .09f) return;
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
        }
    }

    internal void Draw(Camera view)
    {
        if (Coverage <= 0.001f || !view) return;
        requestedFrame = Time.frameCount;
        playerView = view;
        removed.Clear();
        foreach (var camera in views.Keys)
            if (!camera || !camera.isActiveAndEnabled) removed.Add(camera);
        foreach (var camera in removed) Detach(camera);
        var sun = RenderSettings.sun;
        float day = sun ? Mathf.InverseLerp(-0.12f,0.55f,-sun.transform.forward.y) : 1f;
        var light = sun ? -sun.transform.forward : new Vector3(-0.34f,0.82f,0.45f);
        var tint = new Color(Mathf.Lerp(0.39f,0.86f,day),
            Mathf.Lerp(0.48f,0.91f,day),Mathf.Lerp(0.61f,0.97f,day),Coverage);
        overlay.SetVector("_SnowLight", light);
        overlay.SetColor("_Tint", tint);
        if (groundOverlay)
        {
            groundOverlay.SetVector("_SnowLight", light);
            groundOverlay.SetColor("_Tint", tint);
        }
    }

    void Prepare(Camera camera)
    {
        if (requestedFrame != Time.frameCount || (camera != playerView && !camera.stereoEnabled))
        {
            Detach(camera);
            return;
        }
        if (views.ContainsKey(camera)) return;
        var commands = new CommandBuffer { name = "TownRain settled snow" };
        if (sampledGround) commands.DrawMesh(sampledGround, Matrix4x4.identity, groundOverlay, 0, 0);
        foreach (var pair in receivers)
        {
            if (!pair.Key || !pair.Key.enabled || !pair.Key.gameObject.activeInHierarchy) continue;
            foreach (var slot in pair.Value) commands.DrawRenderer(pair.Key, overlay, slot, 0);
        }
        views.Add(camera, commands);
        camera.AddCommandBuffer(Stage, commands);
    }

    void Detach(Camera camera)
    {
        if (!views.TryGetValue(camera,out var commands)) return;
        if (camera) camera.RemoveCommandBuffer(Stage,commands);
        commands.Release();
        views.Remove(camera);
    }

    internal void Destroy()
    {
#if QUEST
        Camera.onPreCull -= callback;
#else
        Camera.onPreCull -= Prepare;
#endif
        removed.Clear();
        removed.AddRange(views.Keys);
        foreach (var camera in removed) Detach(camera);
        if (sampledGround) Object.Destroy(sampledGround);
        if (groundOverlay) Object.Destroy(groundOverlay);
        Object.Destroy(surfaceHeights);
        Object.Destroy(overlay);
    }
}
