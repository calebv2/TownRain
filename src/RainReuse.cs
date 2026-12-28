using System;
using System.Diagnostics;
using UnityEngine;

// Reuses the sampled rain field and its puddle surface while the player walks.
public sealed partial class TownRainTest
{
    SurfaceField rainSpare;
    long rainTotalTicks, rainPeakTicks;
    int rainFrames, rainMisses, rainWait;
    Vector2[] rainUv;
    Color[] rainTint;


    // Keep the original player-centred 24 m trigger. Only discard work when
    // a walking player returns safely inside the current field, with 2 m
    // hysteresis. Never infer a future position, reuse hits or skip travel.
    static bool RainReturned(Vector3 old, Vector3 next, Vector3 head, bool snow)
    {
        if (snow || Math.Abs(next.y-old.y)>1.5f || Math.Abs(head.y-old.y)>1.5f) return false;
        float a=next.x-old.x, b=next.z-old.z, x=head.x-old.x, z=head.z-old.z;
        float distance=a*a+b*b;
        return distance>576f && distance<=729f && x*x+z*z<=484f;
    }

    static bool RainTravel(Vector3 a, Vector3 b)
    {
        float x = a.x-b.x, z = a.z-b.z, y = a.y-b.y;
        return x*x+z*z > 6400f || y > 24f || y < -24f;
    }

    static void RainReset(SurfaceField f, Vector3 center)
    {
        f.Center = center;
        f.Cursor = 0;
        f.Count = 0;
        // No positions, shelter or wind decisions survive a new sampling pass.
        Array.Clear(f.WindPaths,0,f.WindPaths.Length);
        Array.Clear(f.Lanes,0,f.Lanes.Length);
        Array.Clear(f.Normals,0,f.Normals.Length);
        f.Pools.Clear();
        f.Vertices.Clear();
        f.Colors.Clear();
        f.Triangles.Clear();
        f.Eaves.Clear();
    }

    // Timing is local to a single sampled field. No frame-by-frame log, retained
    // timeline, synchronisation, files or network messages. The final update
    // includes the vanilla field publication work and its existing log call.
    static void RainMeasure(TownRainTest instance,long started,int cursor,bool done,long publication)
    {
        long end=Stopwatch.GetTimestamp();
        long ticks=end-started;
        if(cursor==0)
        {
            instance.rainTotalTicks=0;
            instance.rainPeakTicks=0;
            instance.rainFrames=0;
        }
        ++instance.rainFrames;
        instance.rainTotalTicks+=ticks;
        if(ticks>instance.rainPeakTicks) instance.rainPeakTicks=ticks;
        if(!done) return;
        double ms=1000.0/Stopwatch.Frequency;
        MelonLoader.MelonLogger.Msg(string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "TOWNRAIN_FIELD_TIME updates={0} work_ms={1:F3} peak_update_ms={2:F3} publish_ms={3:F3}",
            instance.rainFrames,instance.rainTotalTicks*ms,instance.rainPeakTicks*ms,
            publication>0 ? (end-publication)*ms : -1.0));
    }

    static void RainRefresh(TownRainTest instance)
    {
        var head = instance.weatherView.transform.position;
        if (!instance.ready)
        {
            if (RainTravel(instance.field.Center,head)) RainReset(instance.field,head);
            int cursor=instance.field.Cursor;
            long start=Stopwatch.GetTimestamp();
            instance.Sample();
            RainMeasure(instance,start,cursor,instance.ready,0);
        }
        if (instance.ready && instance.pendingField == null)
        {
            var old = instance.field.Center;
            if (HorizontalDistanceSquared(head,old) > 576f || RainTravel(old,head))
            {
                var spare = instance.rainSpare;
                if (instance.rainMisses>0 && spare!=null)
                {
                    if (HorizontalDistanceSquared(head,spare.Center)>16f ||
                        Math.Abs(head.y-spare.Center.y)>4f)
                        instance.rainMisses=instance.rainWait=0;
                    else if (instance.rainWait>0)
                    {
                        --instance.rainWait;
                        return;
                    }
                }
                instance.rainSpare = null;
                if (spare == null) spare = new SurfaceField(head);
                else RainReset(spare,head);
                instance.pendingField = spare;
            }
            else if (instance.rainMisses>0) instance.rainMisses=instance.rainWait=0;
        }
        var pending = instance.pendingField;
        if (pending == null) return;
        // Never publish a scan of the previous destination after a long jump.
        if (RainTravel(pending.Center,head))
        {
            RainReset(pending,head);
            instance.rainMisses=instance.rainWait=0;
        }
        else if (RainReturned(instance.field.Center,pending.Center,head,instance.snow))
        {
            instance.rainSpare=pending;
            instance.pendingField=null;
            instance.rainMisses=instance.rainWait=0;
            return;
        }
        int before=pending.Cursor;
        long started=Stopwatch.GetTimestamp();
        instance.SampleField(pending,256);
        if (pending.Cursor != pending.Lanes.Length)
        {
            RainMeasure(instance,started,before,false,0);
            return;
        }
        instance.pendingField = null;
        if (pending.Count <= 0)
        {
            // A newly streaming scene may temporarily have no colliders.
            // Preserve 1.12.3's immediate first retry. After two consecutive
            // misses, skip at most 64 updates at this location only.
            instance.rainSpare = pending;
            if (instance.rainMisses<2) ++instance.rainMisses;
            if (instance.rainMisses>=2) instance.rainWait=64;
            return;
        }
        long publication=Stopwatch.GetTimestamp();
        instance.rainMisses=instance.rainWait=0;
        instance.rainSpare = instance.field;
        instance.field = pending;
        instance.FinishField();
        RainMeasure(instance,started,before,true,publication);
    }

    // Reuse an intact render surface only when the exact shader and texture
    // remain valid. Otherwise use the original resource destruction and creation.
    static bool RainRefreshPuddles(TownRainTest instance)
    {
        var f = instance.field;
        var mesh = instance.puddleMesh;
        var renderer = instance.puddleRenderer;
        var mat = instance.waterMaterial;
        var shader = instance.weatherShader;
        if (!mesh || !renderer || !mat || !shader || !shader.isSupported ||
            !instance.waterTexture || f.Vertices.Count == 0 ||
            mat.shader != shader || mat.mainTexture != instance.waterTexture ||
            renderer.sharedMaterial != mat || !instance.root ||
            renderer.transform.parent != instance.root.transform)
        {
            instance.DropPuddleSurface();
            return false;
        }
        var filter = renderer.GetComponent<MeshFilter>();
        if (!filter || filter.sharedMesh != mesh)
        {
            instance.DropPuddleSurface();
            return false;
        }
        renderer.enabled = false;
        int n = f.Vertices.Count;
        if (instance.wetVertices == null || instance.wetVertices.Length != n)
            instance.wetVertices = new Vector3[n];
        f.Vertices.CopyTo(instance.wetVertices);
        mesh.Clear(false);
        mesh.SetVertices(f.Vertices);
        mesh.SetTriangles(f.Triangles,0,true);
        // 1.12.3 uses one centre and ten perimeter vertices per puddle.
        if (instance.rainUv == null || instance.rainUv.Length != n)
        {
            instance.rainUv = new Vector2[n];
            instance.rainTint = new Color[n];
            for (int i=0; i<n; ++i)
            {
                int j = i % 11;
                float angle = (j-1)*Mathf.PI/5f;
                instance.rainUv[i] = new Vector2(0.5f,0.5f) +
                    (j==0 ? Vector2.zero : new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*0.5f);
                instance.rainTint[i] = Color.white;
            }
        }
        mesh.uv = instance.rainUv;
        mesh.colors = instance.rainTint;
        instance.nextGrowth = 0;
        return true;
    }
}
