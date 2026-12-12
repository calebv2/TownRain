using System;
using System.Collections.Generic;
using UnityEngine;

internal sealed class StormSound
{
    const float SoundSpeed = 340f, WarningSeconds = 1.15f, Visible = 1.1f;
    WeatherPlayback playback;
    GameObject sources;
    bool audioReported;
    LightningBolt bolt;
    Light flashLight;
    internal Light FlashLight => flashLight;
    internal float Flash { get; private set; }
    internal bool Active => playback != null;
    float nextProbe, underCover;
    bool covered;
    int previousStrike;

    struct Strike
    {
        internal int Index;
        internal float Time;
        internal Vector3 Point;
        internal bool Target, Warned, Heard, Grounded;
        internal float Second, Third;
    }
    readonly List<Strike> strikes = new List<Strike>();
    struct Rumble { internal float Due, Volume; internal int Effect; }
    readonly List<Rumble> rumbles = new List<Rumble>();

    internal void Begin(float age, float buildup, StormPattern pattern)
    {
        End();
        sources=new GameObject("Storm ambience");
        playback = new WeatherPlayback();
        audioReported = false;
        previousStrike = pattern.StrikeAt(age - buildup - 1f);
        nextProbe = 0;
        underCover = 0;
    }

    // Shelter test shared by the roof sound and the server's lightning. Cast downward from above so the
    // local avatar at the ray origin is not hit. Static scenery counts as a roof, and so do placed building
    // pieces, which sit on kinematic bodies. Loose and carried objects do not, and a kinematic body must be
    // a metre above the head so raised hands and held tools never count.
    internal static bool HasRoof(Vector3 head)
    {
        var hits = Physics.RaycastAll(head + Vector3.up * 120f, Vector3.down, 119.4f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            var hit = hits[i];
            var body = hit.rigidbody;
            if (!body || (body.isKinematic && hit.point.y > head.y + 1f)) return true;
        }
        return false;
    }

    // Fallback for servers without the lightning protocol: every client derives the same strikes.
    internal static Vector3 StrikePoint(Vector3 anchor,int generation,int strike)
    {
        var rng=new System.Random(generation*37+strike*739);
        float angle=(float)rng.NextDouble()*Mathf.PI*2;
        float radius=Mathf.Sqrt(Mathf.Lerp(140f*140f,1300f*1300f,(float)rng.NextDouble()));
        return anchor+new Vector3(Mathf.Cos(angle)*radius,0,Mathf.Sin(angle)*radius);
    }

    void Add(int index, float time, Vector3 point, bool target)
    {
        foreach (var known in strikes) if (known.Index == index) return;
        var random = new System.Random(index * 131 + 7);
        float second = 0.055f + (float)random.NextDouble() * 0.06f;
        float third = random.NextDouble() < 0.6 ? second + 0.07f + (float)random.NextDouble() * 0.1f : -1f;
        strikes.Add(new Strike { Index = index, Time = time, Point = point, Target = target, Second = second, Third = third });
    }

    // Two or three return strokes, each a sharp spike, plus a short afterglow.
    static float Strokes(in Strike strike, float t, out float leader)
    {
        leader = t < 0 ? 0 : Mathf.Exp(-t * 9f);
        if (t < 0) return 0;
        float level = Mathf.SmoothStep(0, 1, t / 0.025f) * Mathf.Exp(-Mathf.Max(0, t - 0.025f) * 26f);
        if (t >= strike.Second) level = Mathf.Max(level, 0.85f * Mathf.Exp(-(t - strike.Second) * 30f));
        if (strike.Third > 0 && t >= strike.Third) level = Mathf.Max(level, 0.7f * Mathf.Exp(-(t - strike.Third) * 30f));
        return level + 0.12f * Mathf.Exp(-t * 3.5f);
    }

    internal void Tick(Camera view,Material clouds,Shader shader,int layer,float age,float buildup,float strength,StormPattern pattern,
        StormChannel channel,Vector3 anchor,int generation,float flashLevel,float ambienceVolume)
    {
        if(!sources || !view) return;
        if (!audioReported && (playback.OutputReady || playback.Error != null))
        {
            audioReported = true;
            if (playback.Error != null) MelonLoader.MelonLogger.Warning(playback.Error);
            else MelonLoader.MelonLogger.Msg("Town Rain connected to the default audio output.");
        }
        float now = Time.unscaledTime;
        Vector3 head=view.transform.position;
        if(now>=nextProbe)
        {
            nextProbe=now+0.24f;
            covered=HasRoof(head);
        }
        underCover=Mathf.MoveTowards(underCover,covered?1:0,Time.unscaledDeltaTime*1.8f);
        float wet=Mathf.Clamp01((age-buildup)/2f)*strength;
        float ambience = wet * Mathf.Clamp01(ambienceVolume);
        playback.Outside = ambience * Mathf.Lerp(.64f,.18f,underCover);
        playback.Shelter = ambience * underCover * .74f;

        float stormStart = now - age;
        if (channel && channel.SupportsLightning)
        {
            while (channel.Strikes.Count > 0)
            {
                var notice = channel.Strikes.Dequeue();
                Add(notice.Index, notice.Time, notice.Point, notice.Target);
            }
        }
        else
        {
            int strike = pattern.StrikeAt(age - buildup);
            if (strike > previousStrike)
            {
                previousStrike = strike;
                if (strength >= 0.5f)
                {
                    var point = StrikePoint(anchor, generation, strike);
                    point.y = head.y;
                    Add(strike, stormStart + buildup + pattern.StrikeTime(strike), point, false);
                }
            }
        }
        UpdateLightning(view, clouds, shader, layer, now, head, strength, flashLevel);
        for (int i = rumbles.Count - 1; i >= 0; i--)
        {
            if (now < rumbles[i].Due) continue;
            playback.Play(rumbles[i].Effect, rumbles[i].Volume);
            rumbles.RemoveAt(i);
        }
    }

    void UpdateLightning(Camera view, Material clouds, Shader shader, int layer, float now, Vector3 head, float strength, float flashLevel)
    {
        float brightest = 0, leaderOfBrightest = 0;
        int shown = -1;
        for (int i = strikes.Count - 1; i >= 0; i--)
        {
            var s = strikes[i];
            float t = now - s.Time;
            if (t > Visible + 1f) { strikes.RemoveAt(i); continue; }
            if (s.Target && !s.Warned && t >= -WarningSeconds)
            {
                s.Warned = true;
                if (t < 0.2f) playback.Play(WeatherPlayback.Crackle, 0.55f);
            }
            if (t >= 0 && !s.Grounded)
            {
                s.Grounded = true;
                // The client knows its own terrain best; snap the bolt to the ground it can see.
                if (Physics.Raycast(new Vector3(s.Point.x, Mathf.Max(s.Point.y, head.y) + 600f, s.Point.z), Vector3.down, out var ground, 1400f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !s.Target) s.Point = ground.point;
            }
            if (t >= 0 && !s.Heard)
            {
                s.Heard = true;
                float distance = Vector3.Distance(head, s.Point);
                if (t < 1.5f)
                {
                    float delay = distance / SoundSpeed - t;
                    float cover = Mathf.Lerp(.95f, .58f, underCover);
                    rumbles.Add(new Rumble { Due = now + Mathf.Max(0, delay), Effect = WeatherPlayback.Thunder,
                        Volume = Mathf.Clamp(1f - distance / 1600f, 0.3f, 1f) * cover });
                    if (distance < 160f)
                        rumbles.Add(new Rumble { Due = now + Mathf.Max(0, delay), Effect = WeatherPlayback.Crack,
                            Volume = Mathf.Lerp(0.9f, 0.3f, distance / 160f) * cover });
                }
            }
            strikes[i] = s;
            if (t < 0 || t > Visible) continue;
            float level = Strokes(s, t, out float leader);
            float near = Mathf.Lerp(1f, 0.4f, Mathf.InverseLerp(200f, 1400f, Vector3.Distance(head, s.Point)));
            level *= near;
            if (level > brightest) { brightest = level; leaderOfBrightest = leader; shown = i; }
        }
        Flash = Mathf.Clamp01(flashLevel) * Mathf.Clamp01(brightest) * Mathf.Max(strength, 0.35f);
        clouds.SetFloat("_Lightning", Flash * 2.5f);
        if (shown < 0)
        {
            bolt?.Hide();
            if (flashLight) flashLight.enabled = false;
            return;
        }
        var strike = strikes[shown];
        if (bolt == null) bolt = new LightningBolt(sources.transform, shader);
        bolt.Build(generationSalt + strike.Index, strike.Point);
        clouds.SetVector("_LightningDir", (bolt.Top - head).normalized);
        bolt.Show(view, layer, Mathf.Clamp01(brightest * 1.3f) * Mathf.Max(strength, 0.5f), leaderOfBrightest);
        if (!flashLight)
        {
            var go = new GameObject("TownRain lightning flash");
            go.transform.SetParent(sources.transform, false);
            flashLight = go.AddComponent<Light>();
            flashLight.type = LightType.Directional;
            flashLight.color = new Color(0.78f, 0.85f, 1f);
            flashLight.shadows = LightShadows.None;
            flashLight.renderMode = LightRenderMode.ForceVertex;
        }
        // A brief directional light from the bolt lights up the scene. Vertex lighting keeps it cheap.
        flashLight.transform.rotation = Quaternion.LookRotation((strike.Point - bolt.Top).normalized * 0.4f + (head - bolt.Top).normalized * 0.6f);
        flashLight.intensity = Flash * 1.4f;
        flashLight.enabled = Flash > 0.02f;
    }

    int generationSalt;
    internal void SetGeneration(int generation) { if (generationSalt != generation * 5003) { generationSalt = generation * 5003; strikes.Clear(); rumbles.Clear(); } }

    internal void End()
    {
        bolt?.Destroy(); bolt = null;
        if(sources){sources.SetActive(false);UnityEngine.Object.Destroy(sources);} sources=null;
        flashLight = null; Flash = 0;
        strikes.Clear(); rumbles.Clear();
        playback?.Dispose(); playback = null;
    }
    internal void Dispose()
    {
        End();
    }
}
