using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

internal sealed class SnowProjection
{
    internal delegate bool Probe(float x, float z, float height, out RaycastHit hit);
    const int Width = 32;
#if QUEST
    const int Radius = 4, Budget = 72, Fine = 48;
#else
    const int Radius = 6, Budget = 128, Fine = 64;
#endif
    const int Coarse = 8;
    readonly Probe probe;
    readonly Material material;
    readonly GameObject root;
    readonly Dictionary<Vector2Int, Tile> cache = new Dictionary<Vector2Int, Tile>();
    readonly Queue<Job> jobs = new Queue<Job>();
    readonly List<Vector2Int> expired = new List<Vector2Int>();
    readonly Dictionary<Collider,bool> allowed = new Dictionary<Collider,bool>();
    Vector2Int center;
    bool scheduled;
    float nextRefresh;
    int cursor;
    readonly Vector3[] points = new Vector3[(Fine+1)*(Fine+1)];
    readonly Vector3[] normals = new Vector3[(Fine+1)*(Fine+1)];
    internal float Coverage;

    sealed class Tile
    {
        internal Mesh Mesh;
        internal GameObject Object;
        internal int Resolution;
        internal float Built;
        internal void Release()
        {
            if (Object) { Object.SetActive(false); UnityEngine.Object.Destroy(Object); }
            if (Mesh) UnityEngine.Object.Destroy(Mesh);
        }
    }
    struct Job { internal Vector2Int Key; internal int Cells; }

    internal SnowProjection(Shader shader,int layer,Probe probe)
    {
        this.probe = probe;
        material = new Material(shader) { renderQueue = 2998 };
        root = new GameObject("TownRain snow tiles") { layer=layer };
    }

    static int Ring(Vector2Int a,Vector2Int b) =>
        Mathf.Max(Mathf.Abs(a.x-b.x),Mathf.Abs(a.y-b.y));

    void Schedule(Vector2Int at)
    {
        center=at;
        scheduled=true;
        jobs.Clear(); cursor=0;
        allowed.Clear();
        expired.Clear();
        foreach(var pair in cache)
            if(Ring(pair.Key,at)>Radius+1) expired.Add(pair.Key);
        foreach(var key in expired) { cache[key].Release(); cache.Remove(key); }
        // Give newcomers an immediate broad layer. Swap each tile only after its finer mesh is ready.
        for(int ring=0;ring<=Radius;ring++)
        {
            for(int z=-ring;z<=ring;z++) for(int x=-ring;x<=ring;x++)
            {
                if(Mathf.Max(Mathf.Abs(x),Mathf.Abs(z))!=ring) continue;
                var key=new Vector2Int(at.x+x,at.y+z);
                bool exists=cache.TryGetValue(key,out var tile);
                bool retry=exists && Time.unscaledTime-tile.Built>(tile.Mesh ? 120f : 12f);
                if(!exists || (retry && (ring>1 || tile.Resolution==Coarse)) || (ring>2 && tile.Resolution>Coarse))
                    jobs.Enqueue(new Job { Key=key,Cells=Coarse });
            }
            if(ring==1 || ring==2)
            {
                int reach=ring-1;
                for(int z=-reach;z<=reach;z++) for(int x=-reach;x<=reach;x++)
                {
                    if(Mathf.Max(Mathf.Abs(x),Mathf.Abs(z))!=reach) continue;
                    var key=new Vector2Int(at.x+x,at.y+z);
                    if(!cache.TryGetValue(key,out var tile) || tile.Resolution<Fine ||
                        Time.unscaledTime-tile.Built>(tile.Mesh ? 120f : 12f))
                        jobs.Enqueue(new Job { Key=key,Cells=Fine });
                }
            }
        }
        nextRefresh=Time.unscaledTime+15f;
    }

    internal void Draw(Camera view, Light daylight=null)
    {
        if (!view) { Hide(); return; }
        var pos=view.transform.position;
        var at=new Vector2Int(Mathf.FloorToInt(pos.x/Width),Mathf.FloorToInt(pos.z/Width));
        if(!scheduled || at!=center || (jobs.Count==0 && Time.unscaledTime>=nextRefresh)) Schedule(at);
        if(jobs.Count>0) Scan(jobs.Peek(),pos.y);
        if(Coverage<=.001f) { Hide(); return; }
        if(!root.activeSelf) root.SetActive(true);
        var sun=daylight ? daylight : RenderSettings.sun;
        float day=sun ? (sun.isActiveAndEnabled ? Mathf.Clamp01(sun.intensity/.55f)*Mathf.InverseLerp(-.12f,.55f,-sun.transform.forward.y) : 0f) : .5f;
        material.SetVector("_SnowLight",sun ? -sun.transform.forward : new Vector3(-.34f,.82f,.45f));
        material.SetColor("_Tint",new Color(Mathf.Lerp(.17f,.80f,day),Mathf.Lerp(.24f,.86f,day),
            Mathf.Lerp(.34f,.9f,day),Coverage));
    }

    void Scan(Job job,float height)
    {
        int side=job.Cells+1, count=side*side;
        float spacing=(float)Width/job.Cells;
        int end=Mathf.Min(cursor+Budget,count);
        for(;cursor<end;cursor++)
        {
            float x=job.Key.x*Width+(cursor%side)*spacing;
            float z=job.Key.y*Width+(cursor/side)*spacing;
            normals[cursor]=Vector3.zero;
            points[cursor]=new Vector3(x,height,z);
            if(!probe(x,z,height,out var hit) || hit.rigidbody || hit.normal.y<.38f) continue;
            var collider=hit.collider;
            if(!allowed.TryGetValue(collider,out bool ok))
            {
                ok=!collider.GetComponentInParent<Animator>();
                allowed[collider]=ok;
            }
            if(!ok) continue;
            normals[cursor]=hit.normal;
            points[cursor]=hit.point+Vector3.up*.025f;
        }
        if(cursor<count) return;
        var tile=Build(job,side,spacing);
        if(cache.TryGetValue(job.Key,out var old)) old.Release();
        cache[job.Key]=tile;
        jobs.Dequeue(); cursor=0;
    }

    Tile Build(Job job,int side,float spacing)
    {
        var tile=new Tile { Resolution=job.Cells,Built=Time.unscaledTime };
        var indices=new List<int>(job.Cells*job.Cells*6);
        var uses=new byte[side*side];
        var possible=new byte[uses.Length];
        for(int z=0;z<job.Cells;z++) for(int x=0;x<job.Cells;x++)
        {
            int a=z*side+x, b=a+1,c=a+side,d=c+1;
            // Follow the terrain crease and avoid cutting a diagonal through the lower surface.
            if(Mathf.Abs(points[a].y-points[d].y)<Mathf.Abs(points[b].y-points[c].y))
            { Add(a,c,d); Add(a,d,b); }
            else { Add(a,c,b); Add(b,c,d); }
        }
        if(indices.Count==0) return tile;
        var verts=new Vector3[uses.Length]; var norms=new Vector3[uses.Length];
        var colors=new Color32[uses.Length];
        var origin=new Vector3(job.Key.x*Width,0,job.Key.y*Width);
        for(int i=0;i<uses.Length;i++)
        {
            verts[i]=points[i]-origin; norms[i]=normals[i];
            colors[i]=new Color32(255,255,255,(byte)(uses[i]<possible[i]?0:255));
        }
        tile.Mesh=new Mesh {name="TownRain snow tile"};
        tile.Mesh.vertices=verts; tile.Mesh.normals=norms; tile.Mesh.colors32=colors;
        tile.Mesh.triangles=indices.ToArray(); tile.Mesh.UploadMeshData(true);
        tile.Object=new GameObject("Settled snow") {layer=root.layer};
        tile.Object.transform.SetParent(root.transform,false);
        tile.Object.transform.localPosition=origin;
        tile.Object.AddComponent<MeshFilter>().sharedMesh=tile.Mesh;
        var renderer=tile.Object.AddComponent<MeshRenderer>();
        renderer.sharedMaterial=material; renderer.shadowCastingMode=ShadowCastingMode.Off; renderer.receiveShadows=false;
        return tile;

        void Add(int a,int b,int c)
        {
            possible[a]++; possible[b]++; possible[c]++;
            if(normals[a].y==0 || normals[b].y==0 || normals[c].y==0) return;
            Vector3 ab=points[b]-points[a],ac=points[c]-points[a];
            float tolerance=.12f+spacing*.19f;
            if(Mathf.Abs(Vector3.Dot(normals[a],ab))>tolerance ||
               Mathf.Abs(Vector3.Dot(normals[a],ac))>tolerance ||
               Mathf.Abs(Vector3.Dot(normals[b],ac-ab))>tolerance) return;
            indices.Add(a);indices.Add(b);indices.Add(c);
            uses[a]++; uses[b]++; uses[c]++;
        }
    }
    internal void Hide() { if(root.activeSelf) root.SetActive(false); }
    internal void Destroy()
    {
        Hide();
        foreach(var tile in cache.Values) tile.Release();
        Object.Destroy(root); Object.Destroy(material);
    }
}
