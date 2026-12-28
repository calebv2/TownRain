using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using Obj=UnityEngine.Object;
using Log=MelonLoader.MelonLogger;

// Own just the native cloud input and the storm grade. The original outdoor
// material stays selected, preserving the game's time, motion, fog and fades.
public sealed partial class TownRainTest
{
    int[] rainIds;
    Color[] rainBefore, rainAfter;
    Material rainBoundSky, rainLastSky, rainBlend;
    Shader rainBlendShader;
    Cubemap rainBanks;
    Texture rainSource, rainWritten;
    RenderTexture rainTarget, rainFace;
    int rainStep, rainFrame, rainOwn;
    bool rainDirect, rainSkyActive, rainSkyNoted, rainReadyNoted, rainSkyMiss;


    static int[] RainIds()
    {
        var k=new int[8];
        k[0]=Shader.PropertyToID("_ColorTop");
        k[1]=Shader.PropertyToID("_ColorMid");
        k[2]=Shader.PropertyToID("_ColorBot");
        k[3]=Shader.PropertyToID("_CloudColor");
        k[4]=Shader.PropertyToID("_SunColor");
        k[5]=Shader.PropertyToID("_CloudsIntensity");
        k[6]=Shader.PropertyToID("_CloudsInterference");
        k[7]=Shader.PropertyToID("_DaySkyMap");
        return k;
    }

    static void RainLoadBanks(TownRainTest t)
    {
        if(t.rainBanks && t.rainBlendShader) return;
        var stream=typeof(TownRainTest).Assembly.GetManifestResourceStream("TownRain.NativeClouds126");
        if(stream==null) throw new InvalidDataException("Cloud asset missing");
        var bytes=new byte[stream.Length];
        try {
            int pos=0;
            while(pos<bytes.Length){
                int len=stream.Read(bytes,pos,bytes.Length-pos);
                if(len==0) throw new EndOfStreamException();
                pos+=len;
            }
        } finally {stream.Dispose();}
        var bundle=AssetBundle.LoadFromMemory(bytes);
        if(!bundle) throw new InvalidDataException("Cloud asset could not load");
        try {
            t.rainBanks=bundle.LoadAsset("assets/stormbanks126.cubemap",typeof(Cubemap)) as Cubemap;
            t.rainBlendShader=bundle.LoadAsset("assets/nativestormblend.shader",typeof(Shader)) as Shader;
        } finally {bundle.Unload(false);}
        if(!t.rainBanks || !t.rainBlendShader) throw new InvalidDataException("Cloud resources unavailable");
    }

    static void RainWarm(TownRainTest t)
    {
        if(IsDedicatedHost) return;
        try { RainLoadBanks(t); }
        catch(Exception e){ Log.Warning("TOWNRAIN_WORLD_SKY preload failed "+e.Message); }
    }

    static void RainDropBuffers(TownRainTest t)
    {
        if(t.rainBlend) Obj.Destroy(t.rainBlend);
        if(t.rainTarget){t.rainTarget.Release();Obj.Destroy(t.rainTarget);}
        if(t.rainFace){t.rainFace.Release();Obj.Destroy(t.rainFace);}
        t.rainTarget=null; t.rainFace=null; t.rainBlend=null;
        t.rainStep=-1;
    }

    static void RainDispose(TownRainTest t)
    {
        RainDetach(t);
        if(t.rainBanks) Obj.Destroy(t.rainBanks);
        if(t.rainBlendShader) Obj.Destroy(t.rainBlendShader);
        t.rainBanks=null; t.rainBlendShader=null;
    }

    static bool RainGpu(TownRainTest t)
    {
        if(!t.rainBlendShader.isSupported || SystemInfo.copyTextureSupport==CopyTextureSupport.None)
            return false;
        t.rainBlend=new Material(t.rainBlendShader);
        t.rainBlend.hideFlags=HideFlags.HideAndDontSave;
        t.rainBlend.SetTexture("_ClearDay",t.rainSource);
        t.rainBlend.SetTexture("_RainBanks",t.rainBanks);
        int size=t.rainBanks.width;
        t.rainTarget=new RenderTexture(size,size,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
        t.rainTarget.dimension=TextureDimension.Cube;
        t.rainTarget.hideFlags=HideFlags.HideAndDontSave;
        t.rainTarget.name="TownRain storm sky";
        t.rainTarget.useMipMap=true;
        t.rainTarget.autoGenerateMips=false;
        t.rainTarget.filterMode=FilterMode.Trilinear;
        t.rainTarget.wrapMode=TextureWrapMode.Clamp;
        t.rainFace=new RenderTexture(size,size,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
        t.rainFace.hideFlags=HideFlags.HideAndDontSave;
        return t.rainTarget.Create() && t.rainFace.Create();
    }

    // No CPU texture download or game asset edits. This runs at most once per
    // coverage step. There are no face draws in a steady storm.
    static void RainBake(TownRainTest t,int step)
    {
        RenderTexture active=RenderTexture.active;
        try {
            t.rainBlend.SetFloat("_Amount",step/48f);
            for(int f=0;f<6;f++){
                t.rainBlend.SetFloat("_Face",f);
                Graphics.Blit(Texture2D.blackTexture,t.rainFace,t.rainBlend,0);
                Graphics.CopyTexture(t.rainFace,0,0,t.rainTarget,f,0);
            }
            t.rainTarget.GenerateMips();
        } finally {RenderTexture.active=active;}
    }

    static void RainBindMap(TownRainTest t,Material sky,int step)
    {
        if(t.rainStep==step && (t.rainDirect || (t.rainTarget && t.rainTarget.IsCreated()))) return;
        Texture mask;
        if(!t.rainDirect){
            try {
                if(!t.rainTarget || !t.rainTarget.IsCreated() || !t.rainFace || !t.rainFace.IsCreated()){
                    RainDropBuffers(t);
                    if(!RainGpu(t)) throw new InvalidOperationException("Cube blending unavailable");
                }
                RainBake(t,step);
            }catch(Exception e){
                t.rainDirect=true;
                Log.Warning("TOWNRAIN_WORLD_SKY direct cloud mask fallback "+e.Message);
            }
        }
        if(t.rainDirect) mask=step>=12 ? (Texture)t.rainBanks : t.rainSource;
        else mask=t.rainTarget;
        if(!ReferenceEquals(t.rainWritten,mask)){
            sky.SetTexture(t.rainIds[7],mask);
            t.rainWritten=mask;
        }
        if(sky.GetTexture(t.rainIds[7])!=mask) throw new InvalidOperationException("Day sky map binding failed");
        t.rainStep=step;
    }

    static Color RainStormColor(Color c,int slot,float amount,float day,float flash)
    {
        float d=Mathf.Clamp01(day),f=Mathf.Clamp01(flash);
        // The cloud channel controls both color AND opacity in SinglePass.
        // Darkening clouds alone makes them disappear against the clear sky.
        Color winter;
        if(slot==0) winter=new Color(0.009f+0.097f*d,0.014f+0.123f*d,0.026f+0.148f*d,c.a);
        else if(slot==1) winter=new Color(0.013f+0.177f*d,0.020f+0.211f*d,0.036f+0.242f*d,c.a);
        else if(slot==2) winter=new Color(0.018f+0.275f*d,0.027f+0.302f*d,0.046f+0.322f*d,c.a);
        else if(slot==3) winter=new Color(0.158f+0.492f*d,0.182f+0.519f*d,0.227f+0.524f*d,c.a);
        else winter=new Color(0.05f+0.37f*d,0.05f+0.37f*d,0.06f+0.39f*d,c.a);
        if(slot!=4){winter.r+=f*0.13f;winter.g+=f*0.15f;winter.b+=f*0.18f;}
        return Color.Lerp(c,winter,amount*(slot==2 ? 0.85f : 0.985f));
    }

    static void RainGrade(TownRainTest t,Material sky,float amount,float day,float flash)
    {
        var ids=t.rainIds;
        var orig=t.rainBefore;
        var written=t.rainAfter;
        for(int i=0;i<7;i++){
            int key=ids[i];
            if(!sky.HasProperty(key)) continue;
            bool fresh=(t.rainOwn&(1<<i))==0;
            if(i<5){
                Color current=sky.GetColor(key);
                if(fresh || current!=written[i])orig[i]=current;
                var color=RainStormColor(orig[i],i,amount,day,flash);
                if(color!=current) sky.SetColor(key,color);
                written[i]=color;
            }else{
                float current=sky.GetFloat(key);
                if(fresh || current!=written[i].r)orig[i].r=current;
                float v=Mathf.Lerp(orig[i].r,i==5 ? 1f : 0.16f,amount);
                if(current!=v)sky.SetFloat(key,v);
                written[i].r=v;
            }
            t.rainOwn|=1<<i;
        }
    }

    static void RainDetach(TownRainTest t)
    {
        RainReleaseLighting(t);
        Material sky=t.rainBoundSky;
        if(sky){
            int[] ids=t.rainIds;
            if(t.rainWritten && sky.HasProperty(ids[7]) && sky.GetTexture(ids[7])==t.rainWritten)
                sky.SetTexture(ids[7],t.rainSource);
            for(int i=0;i<7;i++){
                if((t.rainOwn&(1<<i))==0 || !sky.HasProperty(ids[i])) continue;
                if(i<5){
                    if(sky.GetColor(ids[i])==t.rainAfter[i])sky.SetColor(ids[i],t.rainBefore[i]);
                }
                else if(sky.GetFloat(ids[i])==t.rainAfter[i].r)sky.SetFloat(ids[i],t.rainBefore[i].r);
            }
        }
        t.rainBoundSky=null;t.rainSource=null;t.rainWritten=null;
        t.rainOwn=0;t.rainDirect=false;t.rainSkyNoted=false;t.rainReadyNoted=false;
        t.rainFrame=-1;
        RainDropBuffers(t);
    }
}
