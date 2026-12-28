using System;
using UnityEngine;

public sealed partial class TownRainTest
{
    float rainCloudiness, rainDay;
    Material rainGlareSky;
    Color rainDiscBefore, rainDiscAfter;
    Vector4 rainHaloBefore, rainHaloAfter;
    Camera rainCamera;
    Light rainSun, rainCandidate;
    object rainCallbacks;
    object[] rainDepths;
    bool rainIsSun, rainAmbient, rainGlobal, rainLightingNoted, rainLightingFault;
    float rainSunBefore, rainSunAfter;
    Color rainAmbientBefore, rainAmbientAfter, rainGlobalBefore, rainGlobalAfter;


    // Preserve the original cloud front timing used by outdoor lighting, housing
    // and lightning, independent of the former dome geometry. Reuse on restarts.
    static void RainCoverage(float[] area)
    {
        if(area[96]==1f) return;
        Array.Clear(area,0,area.Length);
        for(int row=0;row<20;row++)
        {
            float e=Mathf.Lerp(-0.09f,Mathf.PI/2f,row/20f);
            if(e<0f) continue;
            float weight=Mathf.Cos(e);
            float scale=2.3f/(0.4f+Mathf.Max(0f,Mathf.Sin(e)));
            for(int col=0;col<80;col++)
            {
                float angle=col*2*Mathf.PI/80f;
                float dx=Mathf.Cos(angle)*weight;
                float x=dx*scale+38f,z=Mathf.Sin(angle)*weight*scale+71f;
                float noise=0.7f*Mathf.PerlinNoise(x,z)+0.3f*Mathf.PerlinNoise(x*2.7f,z*2.7f);
                float threshold=Mathf.Clamp(0.5f+0.24f*dx+(noise-0.5f)*0.94f,0.06f,0.89f);
                for(int k=0;k<=96;k++)
                    area[k]+=weight*Mathf.SmoothStep(0f,1f,(k/96f-threshold)/0.1f);
            }
        }
        float sum=area[96];
        for(int k=0;k<=96;k++) area[k]/=sum;
    }

    static bool RainUseNative(TownRainTest t)
    {
        if(t.snow) return false;
        RainCoverage(t.skyArea);
        // StormSound still writes flash and direction to its material. Maintain
        // this data sink without allocating a renderer, game object or mesh.
        t.cloudMaterial=new Material(t.material);
        t.cloudMaterial.SetFloat("_Sky",1f);
        if(t.rainIds==null)
        {
            t.rainIds=RainIds();
            t.rainBefore=new Color[7];
            t.rainAfter=new Color[7];
        }
        t.rainFrame=-1;
        t.rainStep=-1;
        t.rainSkyActive=true;
        return true;
    }

    static void RainCloseSky(TownRainTest t)
    {
        t.rainSkyActive=false;
        try { RainDetach(t); }
        catch(Exception e) { MelonLoader.MelonLogger.Warning("TOWNRAIN_WORLD_SKY restore error "+e.Message); }
        t.rainCloudiness=0f;
        t.rainSkyMiss=false;
        t.rainLastSky=null;
    }

    // This belongs to the scene. No viewer selection and no post-render undo.
    static void RainDrive(TownRainTest t,float day)
    {
        if(!t.rainSkyActive || t.snow) return;
        try {
            t.rainDay=day;
            Material sky=RenderSettings.skybox;
            if(!ReferenceEquals(t.rainBoundSky,null) &&
               (sky!=t.rainBoundSky || !sky || !t.root || t.weatherSheltered || !(t.rainCloudiness>0.001f)))
                RainDetach(t);
            if(!sky || !sky.shader || !t.root || t.weatherSheltered || !(t.rainCloudiness>0.001f)) return;
            int key=t.rainIds[7];
            if(!t.rainBoundSky){
                if(ReferenceEquals(t.rainLastSky,sky) && t.rainSkyMiss) return;
                t.rainLastSky=sky;
                t.rainSkyMiss=false;
                if(sky.shader.name!="Test/Skybox SinglePass" || !sky.HasProperty(key)){
                    t.rainSkyMiss=true;
                    MelonLoader.MelonLogger.Msg("TOWNRAIN_WORLD_SKY leaving alternate scene sky alone "+sky.shader.name);
                    return;
                }
                var source=sky.GetTexture(key);
                if(!source || source.dimension!=UnityEngine.Rendering.TextureDimension.Cube)return;
                RainLoadBanks(t);
                t.rainSource=source;
                t.rainBoundSky=sky;
                t.rainStep=-1;
                t.rainFrame=-1;
            }
            if(t.rainWritten && sky.GetTexture(key)!=t.rainWritten){
                RainDetach(t);
                t.rainSkyMiss=true;
                MelonLoader.MelonLogger.Warning("TOWNRAIN_WORLD_SKY native cloud map replaced externally, released ownership.");
                return;
            }
            int step=Mathf.Clamp(Mathf.RoundToInt(t.rainCloudiness*48f),1,48);
            RainBindMap(t,sky,step);
            if(!t.rainSkyNoted && step>=12){
                t.rainSkyNoted=true;
                MelonLoader.MelonLogger.Msg("TOWNRAIN_WORLD_SKY shared outdoor material bound. Native shader "+sky.shader.name+" cloud map "+t.rainWritten.name);
            }
        } catch(Exception e){
            RainCloseSky(t);
            MelonLoader.MelonLogger.Warning("TOWNRAIN_WORLD_SKY sky update stopped "+e.Message);
        }
    }

    static void RainBeforeSky(TownRainTest t,Camera camera)
    {
        if(!t.rainSkyActive || !t.rainBoundSky || !camera || camera.cameraType!=CameraType.Game) return;
        try {
            // Reconcile with DayTimeManager's latest native colors once per frame.
            // All outdoor cameras, including the stream, use the same material.
            int frame=Time.frameCount;
            if(t.rainFrame==frame) return;
            Material sky=t.rainBoundSky;
            if(RenderSettings.skybox!=sky || sky.GetTexture(t.rainIds[7])!=t.rainWritten)return;
            float flash=t.sound==null ? 0f : t.sound.Flash;
            RainGrade(t,sky,t.rainCloudiness,t.rainDay,flash);
            t.rainFrame=frame;
            if(!t.rainReadyNoted && t.rainStep==48){
                t.rainReadyNoted=true;
                MelonLoader.MelonLogger.Msg("TOWNRAIN_WORLD_SKY overcast 48/48 verified, grade bits "+t.rainOwn+" direct "+t.rainDirect);
            }
        } catch(Exception e){
            RainCloseSky(t);
            MelonLoader.MelonLogger.Warning("TOWNRAIN_WORLD_SKY sky grade stopped "+e.Message);
        }
    }

    // Coordinates follow the exact cell convention in SampleField. Only the
    // sampling window streams as we walk. No simulated drops are repositioned.
    static Vector3 RainAnchor(Vector3 center,Vector3 viewer,bool snow)
    {
        if(snow) return viewer;
        const float cell=1.5625f;
        return new Vector3((float)Math.Round(center.x/cell)*cell,center.y,
                           (float)Math.Round(center.z/cell)*cell);
    }

    static int RainSelect(Vector3 viewer,Vector3 old,Vector3 next,bool available,bool snow)
    {
        float x=old.x-viewer.x,z=old.z-viewer.z,dxz=x*x+z*z;
        if(snow) return available && dxz>2025f ? 1 : 0;
        bool vertical=Math.Abs(old.y-viewer.y)>24f;
        if(available && (dxz>2025f || vertical))
        {
            float a=next.x-viewer.x,b=next.z-viewer.z;
            if(a*a+b*b<=6400f && Math.Abs(next.y-viewer.y)<=24f) return 1;
        }
        // Allow the new area's static terrain and colliders to arrive first.
        return !vertical && dxz<=6400f ? 0 : -1;
    }

    static SurfaceField RainEmission(TownRainTest t)
    {
        var old=t.field;
        var next=t.pendingField;
        bool available=next!=null && next.Count>0;
        int pick=RainSelect(t.weatherView.transform.position,old.Center,
                            available?next.Center:old.Center,available,t.snow);
        return pick<0 ? null : pick==0 ? old : next;
    }

    static float RainScaledRate(float rate,bool snow,int count,int cursor,int size)
    {
        if(snow) return rate;
        if(count<=0 || cursor<=0 || size<=0) return 0f;
        // Do not concentrate a full storm on the first few hits after travel.
        // Scale by accepted lanes as well as sampling progress. This preserves
        // local drops per lane without concentrating the missing far lanes on roofs.
        return rate*Math.Min(.82f*Math.Min(1f,(float)cursor/size),count/12864f);
    }

    // Give only the falling rain a tapered trail, once per new particle
    // system. Leave its head, contact clearance and triangle count intact.
    // Runoff uses a different instance of the original droplet mesh.
    static Mesh RainStreak(Mesh mesh)
    {
        var vertices=mesh.vertices;
        // This Unity mesh-particle renderer expects packed RGBA vertex
        // data. A Float32 color stream produced false hues and weak alpha.
        var source=mesh.colors;
        var colors=new Color32[vertices.Length];
        for(int i=0;i<vertices.Length;i++){
            vertices[i].x*=0.68f;
            vertices[i].z*=0.68f;
            var color=Color.Lerp(source[i],Color.white,0.32f);
            color.a=0.70f;
            if(vertices[i].y>0f){
                vertices[i].y=1.95f;
                color.a=0.13f;
            }
            colors[i]=color;
        }
        mesh.vertices=vertices;
        mesh.colors32=colors;
        mesh.RecalculateBounds();
        return mesh;
    }

    // Apply to the visual rate only, before travel and end-of-storm fades.
    static float RainIntensity(float raw,bool snow)
    {
        if(snow || !(raw>0f)) return raw;
        return Math.Min(1.30f,0.70f+0.50f*raw);
    }

    // HollowAtmosphere also owns the world lights between these callbacks.
    // Cache its depth functions only when camera subscribers change. Avoid
    // scene searches, compile-time dependencies and per-frame reflection.
    static bool RainHollow(TownRainTest t,Camera camera)
    {
        var group=Camera.onPreCull;
        if(!ReferenceEquals(group,t.rainCallbacks)){
            t.rainDepths=null;
            if(group!=null){
                var calls=group.GetInvocationList();
                int count=0;
                foreach(var callback in calls){
                    object owner=callback.Target;
                    if(owner==null || owner.GetType().FullName!="ForestRewrite.HollowAtmosphere")continue;
                    var field=owner.GetType().GetField("Depth",System.Reflection.BindingFlags.Instance |
                        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                    var depth=field==null ? null : field.GetValue(owner) as Func<Vector3,float>;
                    if(depth==null) return true; // still initializing
                    if(t.rainDepths==null)t.rainDepths=new object[calls.Length];
                    t.rainDepths[count++]=depth;
                }
            }
            t.rainCallbacks=group;
        }
        if(t.rainDepths==null)return false;
        Vector3 p=camera.transform.position;
        foreach(object item in t.rainDepths){
            if(item==null)break;
            if(((Func<Vector3,float>)item)(p)>0f)return true;
        }
        return false;
    }

    static Color RainRGB(Color c,float factor)
    {
        return new Color(c.r*factor,c.g*factor,c.b*factor,c.a);
    }

    // The native PC shader adds both the disc and the glow on top of
    // the cloud field. Suppress the halo first as weather builds. Keep
    // the original solar direction, alpha and the entire low-sun band.
    static void RainShadeSun(TownRainTest t,Material sky,float amount)
    {
        Vector4 v=sky.GetVector("_SunVector");
        if(!(v.y>0.15f && v.w>0f) || !sky.HasProperty("_SunColor"))return;
        float k=Mathf.Clamp01(amount)*Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.15f,.65f,v.y));
        if(!(k>.0001f))return;
        t.rainDiscBefore=sky.GetColor("_SunColor");
        t.rainDiscAfter=RainRGB(t.rainDiscBefore,1f-.82f*k*k);
        t.rainHaloBefore=v;
        v.w*=1f-.82f*k;
        t.rainHaloAfter=v;
        t.rainGlareSky=sky;
        sky.SetColor("_SunColor",t.rainDiscAfter);
        sky.SetVector("_SunVector",v);
    }

    static void RainRestoreLighting(TownRainTest t)
    {
        if(ReferenceEquals(t.rainCamera,null))return;
        try {
            if(t.rainSun && t.rainSun.intensity==t.rainSunAfter)
                t.rainSun.intensity=t.rainSunBefore;
            if(t.rainAmbient && RenderSettings.ambientMode==UnityEngine.Rendering.AmbientMode.Flat &&
               RenderSettings.ambientLight.Equals(t.rainAmbientAfter))
                RenderSettings.ambientLight=t.rainAmbientBefore;
            if(t.rainGlobal && Shader.GetGlobalColor("_ATTLocationAmbient").Equals(t.rainGlobalAfter))
                Shader.SetGlobalColor("_ATTLocationAmbient",t.rainGlobalBefore);
            var sky=t.rainGlareSky;
            if(sky){
                if(sky.GetColor("_SunColor").Equals(t.rainDiscAfter))sky.SetColor("_SunColor",t.rainDiscBefore);
                Vector4 v=sky.GetVector("_SunVector");
                if(v.w==t.rainHaloAfter.w){
                    v.w=t.rainHaloBefore.w;
                    sky.SetVector("_SunVector",v);
                }
            }
        } catch(Exception e){
            t.rainLightingFault=true;
            MelonLoader.MelonLogger.Warning("TOWNRAIN_DOWNPOUR restore stopped "+e.Message);
        } finally {
            t.rainGlareSky=null;
            t.rainAmbient=false;
            t.rainGlobal=false;
            t.rainSun=null;
            t.rainCamera=null;
        }
    }

    static void RainEndLighting(TownRainTest t,Camera camera)
    {
        if(ReferenceEquals(t.rainCamera,camera))RainRestoreLighting(t);
    }

    static void RainReleaseLighting(TownRainTest t)
    {
        RainRestoreLighting(t);
        t.rainCallbacks=null;
        t.rainDepths=null;
        t.rainCandidate=null;
        t.rainLightingNoted=false;
        t.rainLightingFault=false;
    }

    static void RainApplyLighting(TownRainTest t,Camera camera)
    {
        // Keep this separate from the sky's once-per-frame material update.
        // VR and spectator passes each receive one temporary exposure change.
        if(!t.rainSkyActive || t.snow || t.weatherSheltered || t.rainLightingFault ||
           !ReferenceEquals(t.rainCamera,null) || !camera || camera.cameraType!=CameraType.Game)return;
        try {
            var sky=t.rainBoundSky;
            var light=t.daylight;
            if(!sky || RenderSettings.skybox!=sky || !light || !light.isActiveAndEnabled ||
               light.type!=LightType.Directional || !(light.intensity>0.01f))return;
            // The game's sun slot can be unset and the daylight fallback
            // can select MoonLight. Never dim moonlight or lightning.
            if(!ReferenceEquals(light,t.rainCandidate)){
                t.rainCandidate=light;
                t.rainIsSun=string.Equals(light.name,"Sunlight",StringComparison.OrdinalIgnoreCase);
            }
            float amount=Mathf.Clamp01(t.rainCloudiness)*Mathf.Clamp01(t.rainDay);
            if(!t.rainIsSun || !(amount>0.001f) || sky.IsKeywordEnabled("_DISABLED") ||
               (sky.HasProperty("_Fade") && sky.GetFloat("_Fade")>=0.99f) || RainHollow(t,camera))return;
            t.rainCamera=camera;
            t.rainSun=light;
            t.rainSunBefore=light.intensity;
            t.rainSunAfter=t.rainSunBefore*(1f-0.29f*amount);
            light.intensity=t.rainSunAfter;
            if(RenderSettings.ambientMode==UnityEngine.Rendering.AmbientMode.Flat){
                t.rainAmbientBefore=RenderSettings.ambientLight;
                t.rainAmbientAfter=RainRGB(t.rainAmbientBefore,1f-0.12f*amount);
                t.rainAmbient=true;
                RenderSettings.ambientLight=t.rainAmbientAfter;
                // The shared location channel holds linear RGB. Leave its
                // active flag and alpha untouched, including in modded scenes.
                if(Shader.GetGlobalFloat("_ATTLocationAmbientActive")>0f){
                    t.rainGlobalBefore=Shader.GetGlobalColor("_ATTLocationAmbient");
                    t.rainGlobalAfter=RainRGB(t.rainGlobalBefore,1f-0.24f*amount);
                    t.rainGlobal=true;
                    Shader.SetGlobalColor("_ATTLocationAmbient",t.rainGlobalAfter);
                }
            }
            RainShadeSun(t,sky,amount);
            if(!t.rainLightingNoted && amount>0.05f){
                t.rainLightingNoted=true;
                MelonLoader.MelonLogger.Msg("TOWNRAIN_DOWNPOUR outdoor sun active. Full storm sun x0.71, flat ambient x0.88, location x0.76, daytime sun glare reduced. Flat="+t.rainAmbient+" location="+t.rainGlobal);
            }
        } catch(Exception e){
            RainRestoreLighting(t);
            t.rainLightingFault=true;
            MelonLoader.MelonLogger.Warning("TOWNRAIN_DOWNPOUR keeping native lighting "+e.Message);
        }
    }

    // Cover the near court on the original world grid. For the full disk,
    // reserve one stable lane per 2x2 block, not necessarily the same corner.
    // The other three lanes fade out gradually and have their own slots.
    // 96*96 + 3*48*48 = 16128 slots within the original 16384 budget.
    static bool RainCell(Vector3 center,int index,out uint hash,out float x,out float z)
    {
        const float cell=1.5625f;
        hash=0;x=0;z=0;
        if((uint)index>=16128u)return false;
        int cx=(int)Math.Round(center.x/cell),cz=(int)Math.Round(center.z/cell);
        bool extra=index>=9216;
        int side=extra?48:96;
        int block=extra?(index-9216)/3:index;
        int bx=(cx>>1)+block%side-side/2;
        int bz=(cz>>1)+block/side-side/2;
        int sub=(int)(CellHash(bx,bz,7901u)&3u);
        if(extra)sub=(sub+1+(index-9216)%3)&3;
        int ix=2*bx+(sub&1),iz=2*bz+(sub>>1);
        hash=CellHash(ix,iz,37u);
        x=(ix+(hash&1023)/1024f)*cell;
        z=(iz+((hash>>10)&1023)/1024f)*cell;
        float dx=x-cx*cell,dz=z-cz*cell,dist=dx*dx+dz*dz;
        if(!extra)return dist<144f*144f;
        if(dist>=72f*72f)return false;
        if(dist<=46f*46f)return true;
        float u=((float)Math.Sqrt(dist)-46f)/26f;
        return (CellHash(ix,iz,1873u)&65535u)/65536f>=u*u*(3f-2f*u);
    }

    // WeatherRegions caches a 380 x 220 x 380 box, updated within 24 m.
    // Include the full wind offset. Skip unsupported paths after long
    // jumps until the replacement scan reaches the actual player.
    static float RainHeight(Vector3 head,Vector3 surface,bool snow)
    {
        if(snow)return 18f;
        float dx=head.x-surface.x, dz=head.z-surface.z,dy=head.y-surface.y;
        if(dx*dx+dz*dz>158f*158f || dy>84f || dy< -60f)return -1f;
        return Math.Max(24f,18f+dy);
    }

    // Keep the same time of flight and wetness timing. The wind cache
    // certifies only regular 24 m paths. Taller rain goes straight down.
    static float RainSpeed(float original,float height)
    {
        return height==18f ? original : height*(17f/18f);
    }
    static float RainStart(float height)
    {
        return height==18f ? 18.15f : height+.125f;
    }
    static float RainWindRise(float original,bool snow)
    {
        return snow ? original : 24f;
    }
    static float RainWindTip(float original,bool snow)
    {
        return snow ? original : .125f;
    }

    // Run once per weather system. Preserve the original topology and
    // mesh owner. Unity's mesh particles need packed RGBA for this shader.
    static Mesh RainImpactMesh(Mesh mesh)
    {
        var v=mesh.vertices;
        for(int i=0;i<v.Length;i++)
        {
            v[i].x*=1.22f;
            v[i].z*=1.22f;
            v[i].y*=1.55f;
        }
        mesh.vertices=v;
        mesh.colors32=mesh.colors32;
        mesh.RecalculateBounds();
        return mesh;
    }

    // The puddle's growth and orientation remain native.
    static Mesh RainRingMesh(Mesh mesh)
    {
        mesh.colors32=mesh.colors32;
        return mesh;
    }

    // A player above a street should still see the landing. Keep the
    // near-ground shape unchanged and gently compensate for distance.
    static float RainCrownSize(float size,TownRainTest t,Vector3 point)
    {
        if(!t.weatherView)return size;
        var p=t.weatherView.transform.position;
        float dx=p.x-point.x,dy=p.y-point.y,dz=p.z-point.z;
        float d2=dx*dx+dy*dy+dz*dz;
        if(d2<=144f)return size;
        return size*Math.Min(2.1f,1f+((float)Math.Sqrt(d2)-12f)*.022f);
    }
}
