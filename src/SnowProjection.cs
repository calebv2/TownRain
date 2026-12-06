using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

internal sealed class SnowProjection
{
    internal delegate bool Probe(float x, float z, float height, out RaycastHit hit);
    readonly int Width;
    readonly bool distant;
    readonly SnowProjection horizon;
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
    // Reused between tile builds so walking around does not churn the garbage collector.
    readonly List<int> indices = new List<int>(Fine*Fine*6);
    readonly byte[] uses = new byte[(Fine+1)*(Fine+1)], possible = new byte[(Fine+1)*(Fine+1)];
    // Finished tiles are only re-checked for new buildings or felled trees this often.
    const float Stale = 480f;
    internal float Coverage, Brightness = 1f;

    sealed class Tile
    {
        internal Vector3[] FlakeLanes;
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

    internal SnowProjection(Shader shader,int layer,Probe probe,bool distant=false)
    {
        this.probe = probe;
        this.distant = distant;
        Width = distant ? 96 : 32;
        if (!distant) horizon = new SnowProjection(shader,layer,probe,true);
        // Draw before the storm overlay (2995) so settled snow darkens with the overcast like the ground it covers.
        material = new Material(shader) { renderQueue = 2994 };
        root = new GameObject(distant ? "TownRain distant snow tiles" : "TownRain snow tiles") { layer=layer };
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
        {
            int ring=Ring(pair.Key,at);
            if(ring>Radius+1) expired.Add(pair.Key);
            else if(pair.Value.Object) pair.Value.Object.SetActive(ring<=Radius);
        }
        foreach(var key in expired) { cache[key].Release(); cache.Remove(key); }
        // Give newcomers an immediate broad layer. Swap each tile only after its finer mesh is ready.
        for(int ring=0;ring<=Radius;ring++)
        {
            for(int z=-ring;z<=ring;z++) for(int x=-ring;x<=ring;x++)
            {
                if(Mathf.Max(Mathf.Abs(x),Mathf.Abs(z))!=ring) continue;
                var key=new Vector2Int(at.x+x,at.y+z);
                bool exists=cache.TryGetValue(key,out var tile);
                bool retry=exists && Time.unscaledTime-tile.Built>(tile.Mesh ? Stale : 12f);
                if(!exists || (retry && (ring>1 || tile.Resolution==Coarse)) || (ring>2 && tile.Resolution>Coarse))
                    jobs.Enqueue(new Job { Key=key,Cells=Coarse });
            }
            if(!distant && (ring==1 || ring==2))
            {
                int reach=ring-1;
                for(int z=-reach;z<=reach;z++) for(int x=-reach;x<=reach;x++)
                {
                    if(Mathf.Max(Mathf.Abs(x),Mathf.Abs(z))!=reach) continue;
                    var key=new Vector2Int(at.x+x,at.y+z);
                    if(!cache.TryGetValue(key,out var tile) || tile.Resolution<Fine ||
                        Time.unscaledTime-tile.Built>(tile.Mesh ? Stale : 12f))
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
        if (horizon != null)
        {
            var ax=Mathf.FloorToInt(pos.x/Width); var az=Mathf.FloorToInt(pos.z/Width);
            horizon.material.SetVector("_SnowNearRect",new Vector4((ax-Radius)*Width,(az-Radius)*Width,
                (ax+Radius+1)*Width,(az+Radius+1)*Width));
            horizon.Coverage=Coverage;
            horizon.Brightness=Brightness;
            horizon.Draw(view,daylight);
        }
        var at=new Vector2Int(Mathf.FloorToInt(pos.x/Width),Mathf.FloorToInt(pos.z/Width));
        if(!scheduled || at!=center || (jobs.Count==0 && Time.unscaledTime>=nextRefresh)) Schedule(at);
        if(jobs.Count>0) Scan(jobs.Peek(),pos.y);
        if(Coverage<=.001f) { Hide(); return; }
        if(!root.activeSelf) root.SetActive(true);
        var sun=daylight ? daylight : RenderSettings.sun;
        material.SetFloat("_Coverage",Coverage);
        material.SetFloat("_Brightness",Brightness);
        material.SetFloat("_Opacity",Mathf.Lerp(.72f,1f,SnowLight.Daylight(sun)));
    }

    void Scan(Job job,float height)
    {
        int side=job.Cells+1, count=side*side;
        float spacing=(float)Width/job.Cells;
        // Coarse and distant grids skip bumps between samples, so lift them further to keep them out of the ground.
        float lift=.025f+spacing*.03f;
        int end=Mathf.Min(cursor+(distant ? Budget/4 : Budget-Budget/4),count);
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
            points[cursor]=hit.point+Vector3.up*lift;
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
        int total=side*side;
        indices.Clear();
        System.Array.Clear(uses,0,total);
        System.Array.Clear(possible,0,total);
        for(int z=0;z<job.Cells;z++) for(int x=0;x<job.Cells;x++)
        {
            int a=z*side+x, b=a+1,c=a+side,d=c+1;
            // Follow the terrain crease and avoid cutting a diagonal through the lower surface.
            if(Mathf.Abs(points[a].y-points[d].y)<Mathf.Abs(points[b].y-points[c].y))
            { Add(a,c,d); Add(a,d,b); }
            else { Add(a,c,b); Add(b,c,d); }
        }
        if(indices.Count==0) return tile;
        if (distant)
        {
            tile.FlakeLanes = new Vector3[12];
            for(int j=0;j<tile.FlakeLanes.Length;j++)
                tile.FlakeLanes[j]=points[indices[j*indices.Count/tile.FlakeLanes.Length]];
        }
        var verts=new Vector3[total]; var norms=new Vector3[total];
        var colors=new Color32[total];
        var origin=new Vector3(job.Key.x*Width,0,job.Key.y*Width);
        for(int i=0;i<total;i++)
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
        renderer.sharedMaterial=material; renderer.shadowCastingMode=ShadowCastingMode.Off; renderer.receiveShadows=true;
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
    internal bool TryDistantFlake(Vector3 head,float width,System.Random rng,out Vector3 point)
    {
        point=Vector3.zero;
        float dx=((float)rng.NextDouble()-.5f)*width*3;
        float dz=((float)rng.NextDouble()-.5f)*width*3;
        var key=new Vector2Int(Mathf.FloorToInt((head.x+dx)/horizon.Width),Mathf.FloorToInt((head.z+dz)/horizon.Width));
        if(!horizon.cache.TryGetValue(key,out var tile) || tile.FlakeLanes==null) return false;
        point=tile.FlakeLanes[rng.Next(tile.FlakeLanes.Length)];
        float distance=Mathf.Max(Mathf.Abs(point.x-head.x),Mathf.Abs(point.z-head.z));
        return distance>width*.5f && distance<=width*1.5f;
    }
    internal void Hide() { horizon?.Hide(); if(root && root.activeSelf) root.SetActive(false); }
    internal void Destroy()
    {
        Hide();
        horizon?.Destroy();
        foreach(var tile in cache.Values) tile.Release();
        if (root) Object.Destroy(root);
        if (material) Object.Destroy(material);
    }
}
