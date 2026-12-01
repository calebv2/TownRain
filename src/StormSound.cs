using System;
using UnityEngine;

internal sealed class StormSound
{
    WeatherPlayback playback;
    GameObject sources;
    bool audioReported;
    Material boltMaterial;
    LineRenderer bolt;
    int drawnStrike;
    internal float Flash { get; private set; }
    internal bool Active => playback != null;
    float nextProbe, underCover;
    bool covered;
    int previousStrike;
    float due;
    float thunderDistance;

    internal void Begin(float age, float buildup, StormPattern pattern)
    {
        End();
        sources=new GameObject("Storm ambience");

        playback = new WeatherPlayback();
        audioReported = false;
        previousStrike = pattern.StrikeAt(age - buildup - 1f);
        drawnStrike = -1;
        due = float.PositiveInfinity;
        nextProbe = 0;
        underCover = 0;
    }

    internal static Vector3 StrikePoint(Vector3 anchor,int generation,int strike)
    {
        var rng=new System.Random(generation*37+strike*739);
        float angle=(float)rng.NextDouble()*Mathf.PI*2;
        float radius=160f+(float)rng.NextDouble()*220f;
        return anchor+new Vector3(Mathf.Cos(angle)*radius,100f+(float)rng.NextDouble()*35f,Mathf.Sin(angle)*radius);
    }

    void DrawBolt(Material clouds, Vector3 point, int strike, int layer)
    {
        if (!bolt)
        {
            var visual = new GameObject("Shared lightning bolt");
            visual.transform.SetParent(sources.transform, false);
            bolt = visual.AddComponent<LineRenderer>();
            bolt.useWorldSpace = true;
            bolt.widthMultiplier = 1.5f;
            bolt.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            bolt.receiveShadows = false;
            boltMaterial = new Material(clouds.shader);
            bolt.sharedMaterial = boltMaterial;
        }
        bolt.gameObject.layer = layer;
        if (drawnStrike == strike) return;
        drawnStrike = strike;
        var random = new System.Random(strike + 432);
        var points = new Vector3[8];
        for (int i = 0; i < points.Length; i++)
        {
            float x = ((float)random.NextDouble() - 0.5f) * 18f;
            float z = ((float)random.NextDouble() - 0.5f) * 18f;
            points[i] = point + new Vector3(x, 21f - i * 8f, z);
        }
        bolt.positionCount = points.Length;
        bolt.SetPositions(points);
    }

    internal void Tick(Camera view,Material clouds,int layer,float age,float buildup,float strength,StormPattern pattern,Vector3 anchor,int generation,float flashLevel,float ambienceVolume)
    {
        if(!sources || !view) return;
        if (!audioReported && (playback.OutputReady || playback.Error != null))
        {
            audioReported = true;
            if (playback.Error != null) MelonLoader.MelonLogger.Warning(playback.Error);
            else MelonLoader.MelonLogger.Msg("Town Rain connected to the default audio output.");
        }
        Vector3 head=view.transform.position;
        if(Time.unscaledTime>=nextProbe)
        {
            nextProbe=Time.unscaledTime+0.24f;
            RaycastHit hit;
            // Cast downward from above to avoid hitting the local avatar at the ray origin.
            covered=Physics.Raycast(head+Vector3.up*120,Vector3.down,out hit,119.4f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && !hit.rigidbody;
        }
        underCover=Mathf.MoveTowards(underCover,covered?1:0,Time.unscaledDeltaTime*1.8f);
        float wet=Mathf.Clamp01((age-buildup)/2f)*strength;
        float ambience = wet * Mathf.Clamp01(ambienceVolume);
        playback.Outside = ambience * Mathf.Lerp(.64f,.18f,underCover);
        playback.Shelter = ambience * underCover * .74f;
        int strike=pattern.StrikeAt(age - buildup);
        if(strike<0)return;
        float elapsed=age-buildup-pattern.StrikeTime(strike);
        Vector3 point=StrikePoint(anchor,generation,strike);
        if(strike>previousStrike)
        {
            previousStrike=strike;
            float distance = Vector3.Distance(head,point);
            float delay=distance/343f;
            if(elapsed<1f && strength >= 0.5f){due=Time.unscaledTime+Mathf.Max(0,delay-elapsed);thunderDistance=distance;}
        }
        clouds.SetVector("_LightningDir",(point-head).normalized);
        float glow=Mathf.SmoothStep(0,1,elapsed/.15f)*Mathf.Exp(-Mathf.Max(0,elapsed-.15f)*3f);
        Flash = Mathf.Clamp01(flashLevel) * glow * strength;
        clouds.SetFloat("_Lightning", Flash * 2.5f);
        if (Flash > 0.025f && elapsed < 0.62f)
        {
            DrawBolt(clouds,point,strike,layer);
            bolt.enabled = true;
            boltMaterial.SetColor("_Tint",new Color(0.77f,0.88f,1f,Mathf.Clamp01(Flash * 1.7f)));
        }
        else if (bolt) bolt.enabled = false;
        if(Time.unscaledTime>=due)
        {
            due = float.PositiveInfinity;
            float distanceVolume = Mathf.Clamp(1f - thunderDistance / 1600f, 0.30f, 1f);
            playback.PlayThunder(distanceVolume * Mathf.Lerp(.95f,.58f,underCover));
        }
    }
    internal void End()
    {
        if(sources){sources.SetActive(false);UnityEngine.Object.Destroy(sources);} sources=null;
        if(boltMaterial) UnityEngine.Object.Destroy(boltMaterial);
        bolt = null; boltMaterial = null; Flash = 0;
        playback?.Dispose(); playback = null;
    }
    internal void Dispose()
    {
        End();
    }
}
