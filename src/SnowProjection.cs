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
        Vector3[] points, Collider[] surfaces)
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
        foreach (var surface in surfaces)
        {
            if (ReferenceEquals(surface, null) || !unique.Add(surface) || !surface || surface.attachedRigidbody) continue;
            var renderer = surface.GetComponentInParent<MeshRenderer>();
            if (!renderer || receivers.ContainsKey(renderer) || renderer.GetComponentInParent<Animator>()) continue;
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
#if QUEST
        callback = (Camera.CameraCallback)new System.Action<Camera>(Prepare);
        Camera.onPreCull += callback;
#else
        Camera.onPreCull += Prepare;
#endif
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
        overlay.SetVector("_SnowLight",sun ? -sun.transform.forward : new Vector3(-0.34f,0.82f,0.45f));
        overlay.SetColor("_Tint",new Color(Mathf.Lerp(0.39f,0.86f,day),
            Mathf.Lerp(0.48f,0.91f,day),Mathf.Lerp(0.61f,0.97f,day),Coverage));
    }

    void Prepare(Camera camera)
    {
        if (requestedFrame != Time.frameCount || camera != playerView)
        {
            Detach(camera);
            return;
        }
        if (views.ContainsKey(camera)) return;
        var commands = new CommandBuffer { name = "TownRain settled snow" };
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
        Object.Destroy(surfaceHeights);
        Object.Destroy(overlay);
    }
}
