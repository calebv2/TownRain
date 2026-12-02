using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

internal sealed class SnowProjection
{
    readonly GameObject surfaceObject;
    readonly Material overlay;
    readonly Mesh sampledGround;
    internal float Coverage;

    internal SnowProjection(Shader shader, int layer, int side, Vector3[] points, Collider[] surfaces, Vector3[] normals)
    {
        var valid = new HashSet<Collider>();
        var checkedSurfaces = new HashSet<Collider>();
        foreach (var surface in surfaces)
        {
            if (ReferenceEquals(surface,null) || !checkedSurfaces.Add(surface) || !surface ||
                surface.attachedRigidbody || surface.GetComponentInParent<Animator>()) continue;
            valid.Add(surface);
        }
        sampledGround = BuildGroundMesh(side,points,normals,surfaces,valid);
        if (!sampledGround) return;
        surfaceObject = new GameObject("TownRain snow cover");
        surfaceObject.SetActive(false);
        surfaceObject.layer = layer;
        surfaceObject.AddComponent<MeshFilter>().sharedMesh = sampledGround;
        overlay = new Material(shader);
        overlay.renderQueue = 2998;
        var renderer = surfaceObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = overlay;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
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
            vertices[i] = points[i] + normals[i] * 0.024f;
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
            if (owners[a] == 0 || owners[b] == 0 || owners[c] == 0) return;
            // A consistent tangent plane keeps the coating from bridging steps or cliffs.
            Vector3 ab = points[b] - points[a], ac = points[c] - points[a];
            if (Mathf.Abs(Vector3.Dot(normals[a], ab)) > .15f ||
                Mathf.Abs(Vector3.Dot(normals[a], ac)) > .15f ||
                Mathf.Abs(Vector3.Dot(normals[b], ac-ab)) > .15f) return;
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
        }
    }

    internal bool HasSurface => sampledGround;
    internal void Draw(Camera view)
    {
        if (!surfaceObject) return;
        if (Coverage <= .001f || !view) { Hide(); return; }
        var sun = RenderSettings.sun;
        float day = sun ? Mathf.InverseLerp(-.12f,.55f,-sun.transform.forward.y) : 1f;
        overlay.SetVector("_SnowLight", sun ? -sun.transform.forward : new Vector3(-.34f,.82f,.45f));
        overlay.SetColor("_Tint", new Color(Mathf.Lerp(.39f,.86f,day), Mathf.Lerp(.48f,.91f,day),
            Mathf.Lerp(.61f,.97f,day), Coverage));
        if (!surfaceObject.activeSelf) surfaceObject.SetActive(true);
    }

    internal void Hide()
    {
        if (surfaceObject && surfaceObject.activeSelf) surfaceObject.SetActive(false);
    }

    internal void Destroy()
    {
        Hide();
        if (surfaceObject) Object.Destroy(surfaceObject);
        if (sampledGround) Object.Destroy(sampledGround);
        if (overlay) Object.Destroy(overlay);
    }
}
