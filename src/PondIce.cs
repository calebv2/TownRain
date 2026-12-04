using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
#if QUEST
using Il2Cpp;
using Il2CppAlta.Character;
#else
using Alta.Character;
#endif
using Object = UnityEngine.Object;

public sealed partial class TownRainTest
{
    sealed class PondSurface
    {
        internal MeshRenderer Source;
        internal Mesh Mesh;
        internal int Slot, Cursor;
        internal Bounds Bounds;
        internal GameObject Sheet;
        internal MeshCollider Collider;
        internal Mesh CollisionMesh;
        internal int LastStep = -1;
        internal bool[] Inside;
        internal Material Ice;
        internal Texture2D Shore;
        internal int Side;
        internal Color[] Samples;
        internal float[] Heights;
    }

    // About one sample per 1.5 m, so the solid ice follows the visible frozen edge on big lakes too.
    static int PondSide(Bounds bounds) =>
        Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(bounds.size.x, bounds.size.z) / 1.5f), 24, 64);

    readonly List<PondSurface> ponds = new List<PondSurface>();
    readonly List<Vector3> observers = new List<Vector3>();
    MeshRenderer[] pondCandidates;
    int candidateCursor;
    float nextPondSearch;
    bool PhysicsOnly
    {
        get
        {
#if QUEST
            return false;
#else
            return IsDedicatedHost;
#endif
        }
    }
    Vector3 lastPondSearch;

    void ClearPondIce()
    {
        foreach (var pond in ponds) ReleasePond(pond);
        ponds.Clear();
        pondCandidates = null;
        nextPondSearch = 0;
    }

    static void ReleasePond(PondSurface pond)
    {
        if (pond.Sheet) { pond.Sheet.SetActive(false); Object.Destroy(pond.Sheet); }
        if (pond.CollisionMesh) Object.Destroy(pond.CollisionMesh);
        if (pond.Ice) Object.Destroy(pond.Ice);
        if (pond.Shore) Object.Destroy(pond.Shore);
    }

    void RegisterPond(MeshRenderer source, Vector3 head)
    {
        if (!source || !source.enabled || source.bounds.SqrDistance(head) > 120f * 120f) return;
        foreach (var existing in ponds) if (existing.Source == source) return;
        var filter = source.GetComponent<MeshFilter>();
        if (!filter || !filter.sharedMesh) return;
        var bounds = source.bounds;
        if (Mathf.Min(bounds.size.x,bounds.size.z) < 1f || bounds.size.y > 1.5f) return;
        var materials = source.sharedMaterials;
        for (int slot = 0; slot < materials.Length && slot < filter.sharedMesh.subMeshCount; slot++)
        {
            var mat = materials[slot];
            if (!mat || !mat.shader) continue;
            string surface = (mat.name + " " + mat.shader.name).ToLowerInvariant();
            string label = source.name.ToLowerInvariant();
            float nativeArea;
            bool generatedLake = label.StartsWith("lake ") && float.TryParse(label.Substring(5), out nativeArea);
            if ((!generatedLake && !surface.Contains("water")) || surface.Contains("waterfall") ||
                !(label.Contains("pond") || label.Contains("lake"))) continue;
            Material ice = null;
            if (!PhysicsOnly)
            {
                ice = new Material(weatherShader);
                ice.renderQueue = Mathf.Max(3001,mat.renderQueue + 1);
                ice.SetFloat("_Pond",1);
                ice.SetVector("_PondBounds",new Vector4(bounds.min.x,bounds.min.z,1f/bounds.size.x,1f/bounds.size.z));
            }
            int side = PondSide(bounds);
            ponds.Add(new PondSurface { Source=source, Mesh=filter.sharedMesh, Slot=slot, Bounds=bounds, Ice=ice,
                Side=side, Samples=new Color[side*side] });
            return;
        }
    }

    void UpdatePondIce(float cold)
    {
        if (cold <= 35f || (!PhysicsOnly && (weatherSheltered || !weatherShader)))
        {
            if (ponds.Count > 0 || pondCandidates != null) ClearPondIce();
            nextPondSearch = 0;
            return;
        }
        Camera view = PhysicsOnly ? null : (weatherView && weatherView.isActiveAndEnabled ? weatherView : FindView());
        if (!PhysicsOnly && !view) return;
        if (Time.unscaledTime >= nextPondSearch || (view && (view.transform.position-lastPondSearch).sqrMagnitude > 35f*35f))
        {
            observers.Clear();
#if !QUEST
            if (PhysicsOnly) StormChannel.CollectIceObservers(observers);
            else
#endif
                observers.Add(view.transform.position);
            nextPondSearch = Time.unscaledTime + 8f;
            if (view) lastPondSearch = view.transform.position;
            // Generated ATT lakes can be separate scene roots with no water collider.
            if (observers.Count > 0 && pondCandidates == null)
            {
                pondCandidates = Object.FindObjectsOfType<MeshRenderer>();
                candidateCursor = 0;
            }
        }
        if (pondCandidates != null)
        {
            int end = Mathf.Min(pondCandidates.Length,candidateCursor+96);
            for (;candidateCursor<end;candidateCursor++)
            {
                var renderer=pondCandidates[candidateCursor];
                if (!renderer || !NearObserver(renderer.bounds)) continue;
                string label=renderer.name.ToLowerInvariant();
                if (!label.Contains("pond") && !label.Contains("lake")) continue;
                foreach(var observer in observers) RegisterPond(renderer,observer);
            }
            if (candidateCursor==pondCandidates.Length) pondCandidates=null;
        }
        int budget = 24;
        for (int i=ponds.Count-1;i>=0;i--)
        {
            var pond = ponds[i];
            if (!pond.Source || !NearObserver(pond.Bounds))
            {
                ReleasePond(pond);
                ponds.RemoveAt(i);
                continue;
            }
            bool visible = pond.Source.enabled && pond.Source.gameObject.activeInHierarchy;
            if (pond.Sheet && pond.Sheet.activeSelf != visible) pond.Sheet.SetActive(visible);
            if (!visible) continue;
            int side = pond.Side, cells = side*side;
            while (budget > 0 && pond.Cursor < cells)
            {
                budget--;
                int cell = pond.Cursor++;
                var b = pond.Bounds;
                var pos = new Vector3(b.min.x + (cell%side+.5f)*b.size.x/side,b.center.y,
                    b.min.z + (cell/side+.5f)*b.size.z/side);
                bool roof = Physics.Raycast(pos+Vector3.up*.12f,Vector3.up,256f,Solids,QueryTriggerInteraction.Ignore);
                float depth = Physics.Raycast(pos-Vector3.up*.04f,Vector3.down,out var bed,12f,Solids,QueryTriggerInteraction.Ignore)
                    ? bed.distance : 12f;
                // Blue: the ground seen from above lies below the water line, for meshes that cannot be read.
                bool wet = !Physics.Raycast(pos+Vector3.up*40f,Vector3.down,out var top,80f,Solids,QueryTriggerInteraction.Ignore)
                    || IsIceCollider(top.collider) || top.point.y < pos.y-.03f;
                pond.Samples[cell] = new Color(Mathf.Clamp01(depth/6f),roof ? 0f : 1f,wet ? 1f : 0f,1);
            }
            if (pond.Cursor < cells) continue;
            if (PhysicsOnly || (shared && shared.SupportsIce)) UpdateSheet(pond, Mathf.Clamp01((cold-35f)/1765f));
            if (PhysicsOnly) continue;
            if (!pond.Shore)
            {
                pond.Shore = new Texture2D(side,side,TextureFormat.RGBA32,false,true);
                pond.Shore.wrapMode=TextureWrapMode.Clamp;
                pond.Shore.SetPixels(pond.Samples);
                pond.Shore.Apply(false,true);
                pond.Ice.mainTexture=pond.Shore;

            }
            pond.Ice.SetFloat("_Ice",Mathf.Clamp01((cold-35f)/1765f));
            Graphics.DrawMesh(pond.Mesh,pond.Source.localToWorldMatrix,pond.Ice,pond.Source.gameObject.layer,
                view,pond.Slot,null,ShadowCastingMode.Off,false);
        }
    }
    bool NearObserver(Bounds bounds)
    {
        foreach (var pos in observers) if (bounds.SqrDistance(pos) <= 135f*135f) return true;
        return false;
    }

    static float Cross(Vector2 a,Vector2 b) => a.x*b.y-a.y*b.x;

    // Rasterize the actual water triangles once. The mesh can be concave or have islands.
    // Each grid corner inside the water also records the water surface height there.
    static bool[] Footprint(PondSurface pond)
    {
        int side=pond.Side, corners=side+1;
        var inside = new bool[corners*corners];
        var heights = new float[corners*corners];
        var b = pond.Bounds;
        for (int i=0;i<heights.Length;i++) heights[i]=b.center.y;
        pond.Heights=heights;
        if (!pond.Mesh.isReadable)
        {
            // Fall back to the raycast water test, one cell at a time.
            for(int z=0;z<side;z++) for(int x=0;x<side;x++)
            {
                if (pond.Samples[z*side+x].b < .5f) continue;
                int c=z*corners+x;
                inside[c]=inside[c+1]=inside[c+corners]=inside[c+corners+1]=true;
            }
            return inside;
        }
        var verts = pond.Mesh.vertices;
        var indices = pond.Mesh.GetTriangles(pond.Slot);
        var grid = new Vector2[verts.Length];
        var level = new float[verts.Length];
        for (int i=0;i<verts.Length;i++)
        {
            var p = pond.Source.localToWorldMatrix.MultiplyPoint3x4(verts[i]);
            grid[i]=new Vector2((p.x-b.min.x)*side/b.size.x,(p.z-b.min.z)*side/b.size.z);
            level[i]=p.y;
        }
        for (int i=0;i+2<indices.Length;i+=3)
        {
            var a=grid[indices[i]]; var c=grid[indices[i+1]]; var d=grid[indices[i+2]];
            float area=Cross(c-a,d-a);
            if (Mathf.Abs(area)<.00001f) continue;
            int x0=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.x,Mathf.Min(c.x,d.x))));
            int z0=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.y,Mathf.Min(c.y,d.y))));
            int x1=Mathf.Min(side,Mathf.CeilToInt(Mathf.Max(a.x,Mathf.Max(c.x,d.x))));
            int z1=Mathf.Min(side,Mathf.CeilToInt(Mathf.Max(a.y,Mathf.Max(c.y,d.y))));
            for(int z=z0;z<=z1;z++) for(int x=x0;x<=x1;x++)
            {
                var point=new Vector2(x,z);
                float u=Cross(point-a,d-a)/area, v=Cross(c-a,point-a)/area;
                if(u<-.00001f || v<-.00001f || u+v>1.00001f) continue;
                inside[z*corners+x]=true;
                heights[z*corners+x]=level[indices[i]]+(level[indices[i+1]]-level[indices[i]])*u+(level[indices[i+2]]-level[indices[i]])*v;
            }
        }
        return inside;
    }

    // Matches the ice shader's shoreline mask, so wherever ice shows, it holds a player.
    static bool CellFrozen(PondSurface pond,int x,int z,float freeze)
    {
        int side=pond.Side;
        var own=pond.Samples[z*side+x];
        if (own.g<.5f) return false;
        // The shader blends neighbouring samples, so the shallowest neighbour decides when ice can first show here.
        float bed=own.r;
        for(int dz=-1;dz<=1;dz++) for(int dx=-1;dx<=1;dx++)
            bed=Mathf.Min(bed,pond.Samples[Mathf.Clamp(z+dz,0,side-1)*side+Mathf.Clamp(x+dx,0,side-1)].r);
        // Lowest edge distance anywhere in the cell, in the same 0 to 1 units as the shader.
        float edge=Mathf.Min(Mathf.Min(x,side-1-x),Mathf.Min(z,side-1-z))/(float)side;
        var b=pond.Bounds;
        float wx=b.min.x+(x+.5f)*b.size.x/side, wz=b.min.z+(z+.5f)*b.size.z/side;
        float threshold=Mathf.Min(bed,Mathf.Clamp01(edge*4))*.86f+.025f*Mathf.Sin(wx*.63f+wz*.41f);
        return freeze>=.03f && freeze>threshold-.03f;
    }

    static void UpdateSheet(PondSurface pond,float freeze)
    {
        int step=Mathf.FloorToInt(freeze*40);
        if (pond.LastStep==step) return;
        pond.LastStep=step;
        if (pond.Inside==null) pond.Inside=Footprint(pond);
        // Round up, so the solid sheet is never behind the ice that is drawn.
        float reached=Mathf.Min(1f,(step+1)/40f);
        int side=pond.Side, corners=side+1;
        var vertices=new List<Vector3>();
        var triangles=new List<int>();
        var b=pond.Bounds;
        float w=b.size.x/side,h=b.size.z/side;
        var heights=pond.Heights;
        var cornerIndex=new int[4];
        var offsets=new[] { Vector3.zero, Vector3.forward*h, new Vector3(w,0,h), Vector3.right*w };
        for(int z=0;z<side;z++) for(int x=0;x<side;x++)
        {
            int corner=z*corners+x;
            cornerIndex[0]=corner; cornerIndex[1]=corner+corners; cornerIndex[2]=corner+corners+1; cornerIndex[3]=corner+1;
            // Any water corner counts: shoreline cells hold too, so there is no gap between bank and ice.
            float level=0; int wet=0;
            foreach(int c in cornerIndex) if(pond.Inside[c]) { level+=heights[c]; wet++; }
            if(wet==0 || !CellFrozen(pond,x,z,reached)) continue;
            level/=wet;
            var origin=new Vector3(b.min.x+x*w,0,b.min.z+z*h);
            int start=vertices.Count;
            for(int k=0;k<4;k++)
            {
                int c=cornerIndex[k];
                var point=origin+offsets[k];
                point.y=(pond.Inside[c] ? heights[c] : level)+.015f;
                vertices.Add(point);
            }
            triangles.Add(start);triangles.Add(start+1);triangles.Add(start+2);
            triangles.Add(start);triangles.Add(start+2);triangles.Add(start+3);
        }
        if (pond.Collider) pond.Collider.sharedMesh=null;
        if (pond.CollisionMesh) Object.Destroy(pond.CollisionMesh);
        pond.CollisionMesh=null;
        if(vertices.Count==0) return;
        if (!pond.Sheet)
        {
            pond.Sheet=new GameObject("TownRain solid pond ice");
            // Default is solid ground. The water trigger layer can ignore player movement.
            pond.Collider=pond.Sheet.AddComponent<MeshCollider>();
        }
        var mesh=new Mesh {name="TownRain frozen pond cells"};
        mesh.vertices=vertices.ToArray(); mesh.triangles=triangles.ToArray();
        pond.CollisionMesh=mesh; pond.Collider.sharedMesh=mesh;
    }

    bool IsIceCollider(Collider collider)
    {
        foreach (var pond in ponds) if (pond.Collider && collider==pond.Collider) return true;
        return false;
    }

    internal bool StandingOnIce(Vector3 feet)
    {
        if (ponds.Count==0 || !Physics.Raycast(feet+Vector3.up*.14f,Vector3.down,out var hit,.26f,
            Solids,QueryTriggerInteraction.Ignore)) return false;
        return IsIceCollider(hit.collider);
    }
}

[HarmonyPatch(typeof(SmoothLocomotion), nameof(SmoothLocomotion.ApplyMovement))]
internal static class IceMotion
{
    internal static TownRainTest Owner;
    static Vector3 glide, lastPosition;
    static bool skating;
    static void Prefix(SmoothLocomotion __instance, ref Vector3 __0, bool __1)
    {
        if (!__1 || Owner==null) return;
#if QUEST
        var player=PlayerController.Current?.TryCast<PlayerCharacter>();
#else
        var player=PlayerController.Current as PlayerCharacter;
#endif
        if (!player || !player.IsLocalPlayer || player.SmoothLocomotion!=__instance) return;
        var feet=__instance.Position;
        if (!player.IsAlive || player.IsDowned || !Owner.StandingOnIce(feet))
        {
            skating=false;
            return;
        }
        float dt=Mathf.Min(Time.deltaTime,.05f);
        if(dt<=0) return;
        var desired=new Vector3(__0.x,0,__0.z)/dt;
        if (!skating || (feet-lastPosition).sqrMagnitude>1f) glide=desired;
        lastPosition=feet;
        skating=true;
        glide=Vector3.MoveTowards(glide,Vector3.ClampMagnitude(desired,4f),
            (desired.sqrMagnitude>.01f ? 2.6f : 1.35f)*dt);
        glide=Vector3.ClampMagnitude(glide,4f);
        __0.x=glide.x*dt; __0.z=glide.z*dt;
    }
}
