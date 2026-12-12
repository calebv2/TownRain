using System;
#if QUEST
using Il2Cpp;
#endif
using System.Collections.Generic;
using MelonLoader;
#if QUEST
using Il2CppAlta.Character;
#else
using Alta.Character;
#endif
#if QUEST
using Il2CppAlta.Chunks;
#else
using Alta.Chunks;
#endif
using UnityEngine;
#if !QUEST
using WeatherParticle = UnityEngine.ParticleSystem.EmitParams;
#endif

using Object = UnityEngine.Object;

#if QUEST
[assembly: MelonInfo(typeof(TownRainTest), "TownRain Quest", "1.12.3", "Town Rain Test")]
[assembly: MelonGame("Alta", "Att_Quest")]
#else
[assembly: MelonInfo(typeof(TownRainTest), "TownRain", "1.12.3", "TownRain")]
[assembly: MelonGame("Alta", "A Township Tale")]
#endif

public sealed partial class TownRainTest : MelonMod
{
#if QUEST
    const int Side = 96;
#else
    const int Side = 128;
#endif
    // The sampled field is a disk of radius Width/2 around where it was sampled. Drops fade out between
    // FadeStart and FadeEnd from the viewer, so there is no visible edge; the haze rings take over beyond.
    const float Width = 200f, Height = 18f, Speed = 17f, SnowSpeed = 2.4f, Rate = 10200f;
    const float FadeStart = 40f, FadeEnd = 88f, Resample = 24f;
    // Rate was tuned for a 164 m square. Scale candidates so the density near the player is unchanged.
    const float CandidateScale = Mathf.PI * (Width / 2) * (Width / 2) / (164f * 164f);
    readonly System.Random random = new System.Random();
    readonly List<Mesh> meshes = new List<Mesh>();
    sealed class SurfaceField
    {
        internal readonly Vector3[] Lanes = new Vector3[Side * Side], Normals = new Vector3[Side * Side];
        internal readonly byte[] WindPaths = new byte[Side * Side];
        internal readonly List<Vector3> Vertices = new List<Vector3>();
        internal readonly List<Color> Colors = new List<Color>();
        internal readonly List<int> Triangles = new List<int>();
        internal readonly List<Vector3[]> Pools = new List<Vector3[]>();
        internal readonly List<Eave> Eaves = new List<Eave>();
        internal readonly Vector3 Center;
        internal int Cursor, Count;
        internal SurfaceField(Vector3 center) { Center = center; }
    }
    SurfaceField field, pendingField;
    List<Vector3[]> pools => field.Pools;
    float dropBudget, rippleBudget;
    GameObject root;
    Material material;
    ParticleSystem drops, ripples;
    ParticleSystem splashes;
    struct Impact { public Vector3 point, normal; public float time; }
    readonly Queue<Impact> impacts = new Queue<Impact>(1200);
    Mesh puddleMesh;
    Vector3[] wetVertices;
    float wetStart, nextGrowth, rainDose;
    const float FillSeconds = 55f;
    Shader weatherShader, snowScreenShader, snowFallShader;
    GpuSnow gpuSnow;
    Color snowTint = Color.white;
    bool ready, rainStarted;
    StormChannel shared;
    readonly WeatherRegions weatherRegions = new WeatherRegions();
    bool weatherSheltered;
    int sharedGeneration = -1;
    bool sharedRain;
    StormSound sound;
    MelonPreferences_Entry<float> flash, rainVolume, snowBrightness;
    MelonPreferences_Entry<bool> gpuSnowfall, wetSurfaces;
#if !QUEST
    WetWorld wetWorld;
    Camera wetView;
    float wetRain, nextWetView;
#endif
    Vector3 strikeAnchor;
    int pattern;
    StormPattern stormPattern;
    float recession = 1f;
    MeshRenderer puddleRenderer;

    float Unit() { return (float)random.NextDouble(); }

    float SnowBrightness => snowBrightness == null ? 1f : Mathf.Clamp(snowBrightness.Value, 0.3f, 1.5f);

    bool snow;
    Mesh nativeSnowflakes;
    Camera weatherView;
#if QUEST
    Camera.CameraCallback skyCallback, skyDoneCallback;
#endif
    // Set while another camera (spectator, reflection probe) renders with the sky renderers hidden.
    bool skyHidden;
    Transform clouds, stormShell;
    MeshRenderer cloudRenderer, stormRenderer;
    Material stormMaterial;
    Light daylight;
    float cloudBuildSeconds;
    const int CoverageBins = 96;
    readonly float[] skyArea = new float[CoverageBins + 1];
    float stormStart, nextLightLookup, stormStrength;
    Material cloudMaterial, waterMaterial, flakeMaterial;
    Texture2D waterTexture;

#if !QUEST
    internal static bool IsDedicatedHost { get; private set; }
#endif

    public override void OnInitializeMelon()
    {
#if !QUEST
        IsDedicatedHost = ApplicationManager.IsHeadless || Application.isBatchMode;
        if (IsDedicatedHost)
        {
            StormHost.Initialize();
            HarmonyInstance.PatchAll(typeof(TownRainTest).Assembly);
            LoggerInstance.Msg("TownRain 1.12.3 initialized as a dedicated weather server.");
            return;
        }
#endif
        using (var stream = typeof(TownRainTest).Assembly.GetManifestResourceStream("TownRain.StereoShader"))
        using (var buffer = new System.IO.MemoryStream())
        {
            stream.CopyTo(buffer);
            var bundle = AssetBundle.LoadFromMemory(buffer.ToArray());
            if (bundle)
            {
                weatherShader = bundle.LoadAsset<Shader>("Assets/StereoWeather.shader");
                snowScreenShader = bundle.LoadAsset<Shader>("Assets/ScreenSnow.shader");
                snowFallShader = bundle.LoadAsset<Shader>("Assets/SnowFall.shader");
                bundle.Unload(false);
            }
        }
        if (!weatherShader || !weatherShader.isSupported) LoggerInstance.Error("Stereo weather shader unavailable.");
        HarmonyInstance.PatchAll(typeof(TownRainTest).Assembly);
        sound = new StormSound();
        nativeSnowflakes = FindNativeSnowflakes();
        var preferences = MelonPreferences.CreateCategory("TownRain");
        flash = preferences.CreateEntry("CloudFlashStrength", 0.45f);
        snowBrightness = preferences.CreateEntry("SnowBrightness", 1f,
            description: "Brightness of falling and settled snow, from 0.3 (dim) to 1.5. 1 is the default.");
        gpuSnowfall = preferences.CreateEntry("GpuSnowfall", true,
            description: "Draw falling snow on the graphics card. Set to false to use the older particle snow.");
        wetSurfaces = preferences.CreateEntry("WetSurfaces", true,
            description: "Darken exposed ground, roofs and rocks while they are wet, and let trees and eaves drip after rain.");
#if !QUEST
        wetWorld = new WetWorld(weatherShader, LoggerInstance);
#endif
        rainVolume = preferences.CreateEntry("RainAmbienceVolume", 0.16f,
            description: "Rain and roof patter volume from 0 (muted) to 1 (full).");
        #if QUEST
        skyCallback = (Camera.CameraCallback)new Action<Camera>(PrepareSky);
        Camera.onPreCull += skyCallback;
        skyDoneCallback = (Camera.CameraCallback)new Action<Camera>(SkyCameraDone);
        Camera.onPostRender += skyDoneCallback;
        #else
        Camera.onPreCull += PrepareSky;
        Camera.onPostRender += SkyCameraDone;
        Camera.onPostRender += StereoKeyword.AfterCamera;
        #endif
#if QUEST
        LoggerInstance.Msg("TownRain Quest 1.12.3 initialized. Waiting for server weather.");
#else
        LoggerInstance.Msg("TownRain 1.12.3 initialized as a weather client. Waiting for server weather.");
#endif
    }

    public override void OnLateInitializeMelon()
    {
#if !QUEST
        if (IsDedicatedHost) return;
#endif
        try { HouseSkyWeather.Install(HarmonyInstance); }
        catch (Exception error) { LoggerInstance.Warning("House sky integration could not start: " + error.Message); }
    }

    static Camera FindView()
    {
        var main = Camera.main;
        if (main && main.isActiveAndEnabled && main.stereoEnabled) return main;
        Camera best = null;
        foreach (var camera in Camera.allCameras)
        {
            if (!camera.isActiveAndEnabled || camera.cameraType != CameraType.Game) continue;
            if (camera.stereoEnabled) return camera;
            if (!camera.targetTexture && (!best || camera.depth < best.depth)) best = camera;
        }
        if (main && main.isActiveAndEnabled) return main;
        return best;
    }

    void SyncSharedStorm()
    {
        var channel = StormChannel.Local;
        if (shared != channel || (sharedRain && !channel))
        {
            if (sharedRain) StopRain();
            ClearSurfaceResidue();
            weatherRegions.Reset();
            sharedRain = false; sharedGeneration = -1; shared = channel;
        }
        if (!channel || !channel.connected) return;
        var view = weatherView && weatherView.isActiveAndEnabled ? weatherView : FindView();
        if (!view) return;
        #if QUEST
        var player = PlayerController.Current?.TryCast<PlayerCharacter>();
#else
        var player = PlayerController.Current as PlayerCharacter;
#endif
        Vector3 position = player && player.Head ? player.RealFeetPosition + Vector3.up * 0.4f : view.transform.position;
        #if QUEST
        var occupied = player ? player.Entity?.Chunk?.TryCast<LocationChunk>() : null;
#else
        var occupied = player ? player.Entity?.Chunk as LocationChunk : null;
#endif
        bool sheltered = weatherRegions.Update(position, occupied);
        if (sheltered != weatherSheltered)
        {
            weatherSheltered = sheltered;
            LoggerInstance.Msg(sheltered ? "Weather suppressed in mines or combat trials." : "Outdoor weather view restored.");
        }
        if (weatherSheltered)
        {
            if (sharedRain) StopRain();
            sharedRain = false;
            return;
        }
        if (!channel.active)
        {
            if (sharedRain) StopRain(leaveResidue: true);
            sharedRain = false; sharedGeneration = channel.generation;
            return;
        }
        cloudBuildSeconds = channel.buildupSeconds;
        if (!sharedRain || sharedGeneration != channel.generation || !root)
        {
            snow = channel.weather == StormChannel.Snow;
            bool sameStorm = sharedRain && sharedGeneration == channel.generation;
            Begin(view, sameStorm, !sameStorm);
            if (!root) return;
            sharedRain = true; sharedGeneration = channel.generation;
            pattern = channel.generation; strikeAnchor = channel.origin;
            stormPattern = new StormPattern(pattern, snow,
                channel.Duration - cloudBuildSeconds, channel.steadySeconds);
            if (!snow && sound != null && !sound.Active) sound.Begin(Time.unscaledTime-channel.startTime,cloudBuildSeconds,stormPattern);
            sound?.SetGeneration(pattern);
            LoggerInstance.Msg("Shared storm "+pattern+" joined at "+(Time.unscaledTime-channel.startTime).ToString("F1")+" seconds.");
        }
        stormStart = channel.startTime;
    }

    public override void OnUpdate()
    {
#if QUEST
        StormChannel.PollLocal();
#else
        if (IsDedicatedHost)
        {
            StormChannel.HostTick();
            UpdatePondIce(StormChannel.HostCold);
            return;
        }
#endif
        IceMotion.Owner = this;
        SyncSharedStorm();
        float cold = shared && shared.connected ? shared.Cold : 0f;
        UpdatePondIce(cold);
        UpdateSurfaceResidue();
#if !QUEST
        UpdateWetWorld();
#endif
        if (weatherSheltered || !root || !shared || !shared.active) return;
        float age = Time.unscaledTime - stormStart;
        recession = Mathf.Clamp01((shared.Duration-age)/shared.clearingSeconds);
        float precipitationAge = age - cloudBuildSeconds;
        stormPattern.Evaluate(precipitationAge, out float intensity, out _);
        if (!snow && sound != null) sound.Tick(weatherView,cloudMaterial,weatherShader,root.layer,age,cloudBuildSeconds,recession,stormPattern,
            shared,strikeAnchor,pattern,flash.Value,rainVolume.Value * Mathf.Lerp(0.55f, 1f, intensity));
        if (stormMaterial) UpdateStormLighting();
        UpdateRainCurtain(age, intensity);
        if (gpuSnow != null)
        {
            // GPU snowfall needs no sampled emission lanes.
            UpdateSnowCover(precipitationAge, stormPattern);
            UpdateGpuSnow(age, precipitationAge, intensity);
            return;
        }
        RefreshSurfaces();
        if (snow) UpdateSnowCover(precipitationAge, stormPattern);
        if (waterMaterial) waterMaterial.SetFloat("_Ice", Mathf.Clamp01(cold / 110f));
        SurfaceField emissionField = field;
        if (pendingField != null && pendingField.Count > 0 &&
            HorizontalDistanceSquared(weatherView.transform.position, field.Center) > 45f * 45f)
            emissionField = pendingField;
        if (emissionField.Count == 0) return;
        if (!snow && !rainStarted)
        {
            if (Time.unscaledTime - stormStart < cloudBuildSeconds) return;
            rainStarted = true;
            wetStart = Time.time + Height / Speed - Mathf.Max(0, age - cloudBuildSeconds);
            LoggerInstance.Msg("Overcast reached. Rain started.");
        }
        if (snow && age < cloudBuildSeconds) return;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        float speed = snow ? SnowSpeed : Speed;
        float rate = (snow ? 1050f : Rate) * intensity * CandidateScale;
        Vector3 viewer = weatherView.transform.position;
#if QUEST
        rate *= 0.55f;
#endif
        float timeLeft = shared.Duration - age;
        float emissionFade = Mathf.Clamp01((timeLeft - Height / speed) /
            Mathf.Max(1f, shared.clearingSeconds - Height / speed));
#if !QUEST
        if (!snow) wetRain = intensity * emissionFade;
#endif
        dropBudget += rate * emissionFade * dt;
        float gust = stormPattern.GustAt(precipitationAge) * recession * (snow ? 0.7f : 1f);
        int n = (int)dropBudget;
        dropBudget -= n;
        var p = new WeatherParticle();
        p.startLifetime = Height / speed;
        for (int i = 0; i < n; i++)
        {
            // Bottom tip stops above the collider. Never scatter away from the checked path.
            int lane = random.Next(emissionField.Count);
            Vector3 surface = emissionField.Lanes[lane];
            // Flakes past about 40 m are smaller than a pixel, so the snow fallback keeps them close.
            bool farFlake=false;
            float fadeStart = snow ? GpuSnow.FadeStart : FadeStart, fadeEnd = snow ? GpuSnow.FadeEnd + 10f : FadeEnd;
            {
                // Soft round edge around the viewer instead of the hard square border of the sampled grid.
                float reach = Mathf.Sqrt(HorizontalDistanceSquared(surface, viewer));
                if (reach > fadeEnd) continue;
                if (reach > fadeStart && Unit() > 1f - Mathf.SmoothStep(0f, 1f, (reach - fadeStart) / (fadeEnd - fadeStart))) continue;
            }
            Vector3 wind = !farFlake && gust > 0.05f && Unit() < gust ? SafeWind(emissionField, lane) : Vector3.zero;
            p.velocity = Vector3.down * speed + wind;
            p.position = surface + Vector3.up * (Height + 0.15f) - wind * p.startLifetime;
            if (weatherRegions.Crosses(p.position, surface)) continue;
            p.rotation3D = wind == Vector3.zero ? Vector3.zero : Quaternion.FromToRotation(Vector3.up, -p.velocity.normalized).eulerAngles;
            p.startSize = Mathf.Lerp(0.085f, 0.19f, Unit());
            p.startColor = new Color(0.83f, 0.93f, 1f, Mathf.Lerp(0.43f, 0.73f, Unit()));
            if (snow)
            {
                p.startSize = Mathf.Lerp(0.045f, 0.105f, Mathf.Pow(Unit(), 1.6f));
                if (nativeSnowflakes) p.startSize /= Mathf.Max(0.01f, nativeSnowflakes.bounds.size.magnitude);
                p.startColor = new Color(0.94f, 0.97f, 1f, Mathf.Lerp(0.67f, 0.99f, Unit()));
                p.rotation3D = new Vector3(Unit()*180, Unit()*180, Unit()*180);
                p.angularVelocity3D = new Vector3(25, 40, 12);
            }
            drops.Emit(p, 1);
            if (!snow && weatherView && impacts.Count < 1200 &&
                (surface - weatherView.transform.position).sqrMagnitude < 28f * 28f &&
                emissionField.Normals[lane].y > 0.4f && Unit() < 0.85f)
                impacts.Enqueue(new Impact { point = surface, normal = emissionField.Normals[lane], time = Time.time + p.startLifetime });
        }
        if (snow) return;
        EmitRunoff(dt, intensity * emissionFade);
        EmitLeaves(dt, gust);
        while (impacts.Count > 0 && impacts.Peek().time <= Time.time)
            EmitSplash(impacts.Dequeue());
        if (Time.time < wetStart) return;
        // Integrate the whole shared storm so late joiners see the right amount of wetness.
        stormPattern.Evaluate(precipitationAge - Height / Speed, out _, out rainDose);
        if (puddleRenderer && !puddleRenderer.enabled)
        {
            GrowPuddles();
            puddleRenderer.enabled = true;
        }
        if (puddleMesh && Time.time >= nextGrowth) GrowPuddles();
        if (cold >= 110f) return;
        rippleBudget += (1f - cold/110f) * pools.Count * 1.8f * dt * recession * intensity;
        while (rippleBudget >= 1f)
        {
            rippleBudget--;
            var pool = pools[random.Next(pools.Count)];
            // Sample inside the fan, leaving room for the expanding ring.
            int a = random.Next(1, pool.Length);
            var edge = Vector3.Lerp(pool[a], pool[a % (pool.Length - 1) + 1], Unit());
            var r = new WeatherParticle();
            float fill = PuddleScale(rainDose);
            r.position = Vector3.Lerp(pool[0], edge, Mathf.Sqrt(Unit()) * fill * 0.45f) + Vector3.up * 0.008f;
            r.velocity = Vector3.zero;
            r.startLifetime = 0.48f + Unit() * 0.25f;
            r.startSize = (0.06f + Unit() * 0.07f) * fill;
            r.startColor = new Color(0.72f, 0.86f, 0.94f, 0.6f);
            ripples.Emit(r, 1);
        }
    }

    void EmitSplash(Impact hit)
    {
        var spray = new WeatherParticle();
        spray.position = hit.point + hit.normal * 0.012f;
        spray.rotation3D = (Quaternion.FromToRotation(Vector3.up, hit.normal) *
            Quaternion.Euler(0, Unit() * 360, 0)).eulerAngles;
        spray.velocity = Vector3.zero;
        spray.startSize = Mathf.Lerp(0.13f, 0.24f, Unit());
        spray.startLifetime = Mathf.Lerp(0.18f, 0.29f, Unit());
        spray.startColor = new Color(0.78f, 0.9f, 1f, 0.88f);
        splashes.Emit(spray, 1);
    }

    void Begin(Camera view, bool keepSound, bool leaveResidue)
    {
        StopRain(keepSound, leaveResidue);
        var shader = weatherShader;
        if (!shader || !shader.isSupported) { LoggerInstance.Warning("Rain shader unavailable."); return; }
        weatherView = view;
        field = new SurfaceField(view.transform.position);
        root = new GameObject("Town Rain Test");
        // Use a layer the headset actually draws, preferring Default.
        root.layer = VisibleLayer(view);
        material = new Material(shader);
        LoggerInstance.Msg("Weather view " + view.name + ", stereo=" + view.stereoEnabled +
            ", eyes=" + view.stereoTargetEye + ", layer=" + root.layer);
        CreateClouds(view);
        CreateStormLighting(view);
        if (snow && snowFallShader && snowFallShader.isSupported && (gpuSnowfall == null || gpuSnowfall.Value))
        {
            gpuSnow = new GpuSnow(snowFallShader, root.transform, root.layer, weatherRegions.Contains);
            CreateHaze(true);
            LoggerInstance.Msg("GPU snowfall active.");
            return;
        }
        drops = MakeParticles(snow ? "Snowflakes" : "Faceted rain", snow ? (nativeSnowflakes ? nativeSnowflakes : SnowflakeMesh()) : DropMesh(), snow ? 8700 : 12300);
        if (snow)
        {
            if (snowScreenShader && snowScreenShader.isSupported)
            {
                flakeMaterial = new Material(snowScreenShader);
                flakeMaterial.SetFloat("_Flake",1f);
                var renderer = drops.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = flakeMaterial;
                renderer.receiveShadows = true;
            }
            CreateHaze(true);
            LoggerInstance.Msg("Sampling exposed surfaces for snow.");
            return;
        }
        CreateRainExtras();
        splashes = MakeParticles("Ground impact crowns", SplashMesh(), 400);
        ConfigureImpact(splashes);
        ripples = MakeParticles("Puddle rings", RingMesh(), 320);
        ConfigureImpact(ripples);
        LoggerInstance.Msg("Sampling roofs and exposed surfaces.");
    }

    static void ConfigureImpact(ParticleSystem system)
    {
#if !QUEST
        var size = system.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0.12f, 1, 1));
        var fade = system.colorOverLifetime;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) });
        fade.enabled = true;
        fade.color = gradient;
#endif
    }

    static int VisibleLayer(Camera view)
    {
        for (int layer = 0; layer < 32; layer++)
            if ((view.cullingMask & (1 << layer)) != 0) return layer;
        return 0;
    }

    void PrepareSky(Camera camera)
    {
#if !QUEST
        StereoKeyword.BeforeCamera(camera);
#endif
        if (!clouds) return;
        // The sky, haze and storm darkening follow the player's view. Any other camera (spectator, UI,
        // reflection) would see them from outside, so they are hidden while it renders.
        // They are shown again as soon as that camera finishes: reflection probes can render in the middle of
        // the headset camera's culling, and leaving the renderers off made the storm darkening and clouds
        // vanish whenever the player looked toward a probe.
        bool ours = camera.cameraType == CameraType.Game && (camera == weatherView || camera.stereoEnabled);
        ShowSky(ours);
        skyHidden = !ours;
        if (!ours) return;
        clouds.position = camera.transform.position;
        clouds.rotation = Quaternion.Euler(0, Time.time * 0.18f, 0);
        clouds.localScale = Vector3.one * Mathf.Clamp(camera.farClipPlane * 0.4f, 1f, 100f);
        clouds.gameObject.layer = VisibleLayer(camera);
        if (hazeRings)
        {
            hazeRings.position = camera.transform.position;
            hazeRings.localScale = Vector3.one * Mathf.Min(1f, camera.farClipPlane * 0.9f / hazeFar);
            hazeRings.gameObject.layer = clouds.gameObject.layer;
        }
        if (stormShell)
        {
            stormShell.position = clouds.position;
            stormShell.localScale = clouds.localScale;
            stormShell.gameObject.layer = clouds.gameObject.layer;
        }
    }

    void ShowSky(bool show)
    {
        if (cloudRenderer) cloudRenderer.enabled = show;
        if (stormRenderer) stormRenderer.enabled = show;
        if (hazeRenderer) hazeRenderer.enabled = show && hazeWanted;
    }

    void SkyCameraDone(Camera camera)
    {
        if (!skyHidden) return;
        skyHidden = false;
        ShowSky(true);
    }

    void CreateStormLighting(Camera view)
    {
        // No storm overlay is drawn any more: the shape that followed the player looked wrong in VR.
        // The material only carries the storm state that the clouds, snow and haze read.
        stormMaterial = new Material(material);
        stormStart = Time.unscaledTime;
        nextLightLookup = 0;
        stormStrength = 0;
        PrepareSky(view);
    }

    void UpdateStormLighting()
    {
        float now = Time.unscaledTime;
        if (now >= nextLightLookup)
        {
            nextLightLookup = now + 2;
            daylight = RenderSettings.sun;
            if (!daylight)
            {
                foreach (var light in Object.FindObjectsOfType<Light>())
                    if (light.type == LightType.Directional && light.isActiveAndEnabled && light != sound?.FlashLight &&
                        (!daylight || light.intensity > daylight.intensity)) daylight = light;
            }
        }
        float day = 1;
        if (daylight)
        {
            float altitude = Mathf.InverseLerp(-0.06f, 0.25f, -daylight.transform.forward.y);
            day = daylight.isActiveAndEnabled ? Mathf.Clamp01(daylight.intensity / 0.55f) * altitude : 0;
        }
        // In linear projects a stronger blend produces the same perceived loss of daylight.
        float maxOpacity = QualitySettings.activeColorSpace == ColorSpace.Linear ? 0.84f : 0.62f;
        float front = Mathf.Min(recession, Mathf.Clamp01((now - stormStart) / cloudBuildSeconds));
        cloudMaterial.SetFloat("_CloudFront", front);
        float bin = front * CoverageBins;
        int lower = (int)bin;
        float coverage = Mathf.Lerp(skyArea[lower], skyArea[Math.Min(lower + 1, CoverageBins)], bin - lower);
        if (snow)
        {
            day = SnowLight.Daylight(daylight);
            cloudMaterial.SetColor("_Tint", SnowLight.Clouds(day));
            if (!flakeMaterial) material.SetColor("_Tint", SnowLight.Flakes(day));
        }
        HouseSkyWeather.SetWeather(coverage, snow, day);
        hazeLight = Mathf.Lerp(0.14f, 1f, day);
        float target = Mathf.Lerp(snow ? 0.015f : 0.12f, maxOpacity, day) * coverage * (snow ? 0.55f : 1f);
        stormStrength = Mathf.MoveTowards(stormStrength, target, Time.unscaledDeltaTime * 0.6f);
        stormMaterial.SetColor("_Tint", new Color(0.008f, 0.014f, 0.025f, stormStrength * (1 - 0.52f * (sound?.Flash ?? 0))));
        if (snow)
        {
            var flakes = SnowLight.Flakes(day) * 0.9f * SnowBrightness;
            snowTint = new Color(flakes.r, flakes.g, flakes.b, 1f);
        }
    }

    ParticleSystem MakeParticles(string name, Mesh mesh, int cap)
    {
        var go = new GameObject(name);
        go.layer = root.layer;
        go.transform.SetParent(root.transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = cap;
#if !QUEST
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
#endif
        var emission = ps.emission; emission.enabled = false;
        var shape = ps.shape; shape.enabled = false;
        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.enableGPUInstancing = false;
        renderer.renderMode = ParticleSystemRenderMode.Mesh;
        renderer.mesh = mesh;
        renderer.alignment = ParticleSystemRenderSpace.World;
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        ps.Play();
        return ps;
    }

    bool SkyHit(float x, float z, float height, out RaycastHit hit)
    {
        return Physics.Raycast(new Vector3(x, height + 512f, z), Vector3.down, out hit,
            768f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !weatherRegions.Contains(hit.point)
            && (ponds.Count == 0 || !IsIceCollider(hit.collider));
    }

    static float HorizontalDistanceSquared(Vector3 a, Vector3 b)
    {
        float x = a.x - b.x, z = a.z - b.z;
        return x * x + z * z;
    }

    void RefreshSurfaces()
    {
        Vector3 head = weatherView.transform.position;
        if (!ready) Sample();
        if (ready && pendingField == null && HorizontalDistanceSquared(head, field.Center) > Resample * Resample)
        {
            pendingField = new SurfaceField(head);

        }
        if (pendingField != null)
        {
            SampleField(pendingField, 256);
            if (pendingField.Cursor == pendingField.Lanes.Length)
            {
                if (pendingField.Count > 0)
                {
                    DropPuddleSurface();
                    field = pendingField;
                    FinishField();
                }
                pendingField = null;
            }
        }
    }

    void Sample()
    {
        if (ready) return;
        SampleField(field, 128);
        if (field.Cursor < field.Lanes.Length) return;
        FinishField();
    }

    static uint CellHash(int x, int z, uint salt)
    {
        unchecked
        {
            uint bits = (uint)x * 0x9e3779b9u ^ (uint)z * 0x85ebca6bu ^ salt;
            bits ^= bits >> 16;
            bits *= 0x7feb352du;
            bits ^= bits >> 15;
            return bits;
        }
    }

    void SampleField(SurfaceField target, int budget)
    {
        float spacing = Width / Side;
        int originX = Mathf.RoundToInt(target.Center.x / spacing) - Side / 2;
        int originZ = Mathf.RoundToInt(target.Center.z / spacing) - Side / 2;
        int end = Math.Min(target.Cursor + budget, target.Lanes.Length);
        for (; target.Cursor < end; target.Cursor++)
        {
            int cell = (target.Cursor * 7919) % target.Lanes.Length;
            int cellX = originX + cell % Side, cellZ = originZ + cell / Side;
            // Only cells inside the inscribed circle: a round field, and about 21% fewer raycasts.
            float fromX = cell % Side - (Side - 1) * 0.5f, fromZ = cell / Side - (Side - 1) * 0.5f;
            if (fromX * fromX + fromZ * fromZ > Side * Side * 0.25f) continue;
            uint hash = CellHash(cellX, cellZ, 37);
            float x = (cellX + (hash & 1023) / 1024f) * spacing;
            float z = (cellZ + ((hash >> 10) & 1023) / 1024f) * spacing;
            if (!SkyHit(x, z, target.Center.y, out var hit) || hit.rigidbody) continue;
            target.Normals[target.Count] = hit.normal;
            target.Lanes[target.Count++] = hit.point;
            float distance = HorizontalDistanceSquared(hit.point, target.Center);
            if (!snow && target.Eaves.Count < 72 && hit.point.y > target.Center.y + 0.8f &&
                distance < 42f * 42f)
                SampleEave(target, hit);
            if (!snow && target.Pools.Count < 140 && hash % 94 == 0 && hit.normal.y > 0.997f)
                TryPuddle(target, hit, new System.Random(unchecked((int)hash)));
        }
    }

    void FinishField()
    {
        var vertices = field.Vertices;
        if (vertices.Count > 0)
        {
            var puddles = MeshData(vertices.ToArray(), field.Colors.ToArray(), field.Triangles.ToArray());
            puddleMesh = puddles;
            puddleMesh.MarkDynamic();
            wetVertices = vertices.ToArray();
            var surface = new GameObject("Puddles");
            surface.layer = root.layer;
            surface.transform.SetParent(root.transform, false);
            surface.AddComponent<MeshFilter>().sharedMesh = puddles;
            var wetShader = weatherShader;
            var renderer = surface.AddComponent<MeshRenderer>();
            puddleRenderer = renderer;
            renderer.enabled = false;
            if (wetShader && wetShader.isSupported)
            {
                waterTexture = new Texture2D(64, 64, TextureFormat.RGBA32, false);
                waterTexture.wrapMode = TextureWrapMode.Clamp;
                var pixels = new Color[64 * 64];
                for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float u = (x + 0.5f) / 32f - 1, v = (y + 0.5f) / 32f - 1;
                    float edge = Mathf.Clamp01((1 - Mathf.Sqrt(u*u + v*v)) * 5f);
                    pixels[y * 64 + x] = new Color(0.055f, 0.095f, 0.12f, 0.50f * edge);
                }
                waterTexture.SetPixels(pixels); waterTexture.Apply(false, true);
                var uv = new Vector2[vertices.Count];
                for (int i = 0; i < uv.Length; i++)
                {
                    int j = i % 11;
                    float angle = (j - 1) * Mathf.PI / 5;
                    uv[i] = new Vector2(0.5f, 0.5f) + (j == 0 ? Vector2.zero :
                        new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 0.5f);
                }
                puddles.uv = uv;
                var waterTint = new Color[vertices.Count];
                for (int i = 0; i < waterTint.Length; i++) waterTint[i] = Color.white;
                puddles.colors = waterTint;
                waterMaterial = new Material(wetShader);
                waterMaterial.mainTexture = waterTexture;
                waterMaterial.SetFloat("_Water", 1);
                waterMaterial.renderQueue = 2997;
                renderer.sharedMaterial = waterMaterial;
            }
            else renderer.sharedMaterial = material;
        }
        ready = true;
        LoggerInstance.Msg((snow ? "Snow active: " : "Rain field prepared: ") + field.Count + " paths, " + pools.Count + " puddles.");
    }

    static float PuddleScale(float seconds)
    {
        return Mathf.Lerp(0.27f, 1f, Mathf.SmoothStep(0, 1, seconds / FillSeconds));
    }

    void GrowPuddles()
    {
        float fill = PuddleScale(rainDose);
        int vertex = 0;
        foreach (var pool in pools)
            foreach (var point in pool)
                wetVertices[vertex++] = Vector3.Lerp(pool[0], point, fill);
        puddleMesh.SetVertices(wetVertices, 0, wetVertices.Length, UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds);
        nextGrowth = rainDose >= FillSeconds ? float.PositiveInfinity : Time.time + 0.12f;
    }

    Mesh SplashMesh()
    {
        // Five little arcs rise from an open centre. One short-lived mesh per impact.
        var v = new Vector3[25];
        var c = new Color[25];
        var indices = new List<int>();
        for (int i = 0; i < 5; i++)
        {
            float angle = i * Mathf.PI * 0.4f;
            var outwards = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            var across = new Vector3(-outwards.z, 0, outwards.x);
            int j = i * 5;
            v[j] = outwards * 0.12f - across * 0.09f;
            v[j+1] = outwards * 0.12f + across * 0.09f;
            v[j+2] = outwards * 0.32f - across * 0.055f + Vector3.up * 0.16f;
            v[j+3] = outwards * 0.32f + across * 0.055f + Vector3.up * 0.16f;
            v[j+4] = outwards * 0.49f + Vector3.up * (0.26f + 0.1f * (i%2));
            for (int k=0; k<5; k++) c[j+k] = Color.white;
            indices.AddRange(new[]{j,j+1,j+2,j+1,j+3,j+2,j+2,j+3,j+4});
        }
        return MeshData(v,c,indices.ToArray());
    }

    void TryPuddle(SurfaceField target, RaycastHit hit, System.Random shape)
    {
        foreach (var pool in target.Pools)
            if ((pool[0] - hit.point).sqrMagnitude < 0.85f * 0.85f) return;
        const int sides = 10;
        var points = new Vector3[sides + 1];
        points[0] = hit.point + Vector3.up * 0.012f;
        float radius = Mathf.Lerp(0.20f, 0.40f, (float)shape.NextDouble()), yaw = (float)shape.NextDouble() * 6.283f;
        for (int i = 0; i < sides; i++)
        {
            float t = i * 2 * Mathf.PI / sides;
            float x = Mathf.Cos(t) * radius * (0.78f + (float)shape.NextDouble() * 0.22f);
            float z = Mathf.Sin(t) * radius * (0.46f + (float)shape.NextDouble() * 0.14f);
            RaycastHit rim;
            if (!SkyHit(hit.point.x + x * Mathf.Cos(yaw) - z * Mathf.Sin(yaw),
                        hit.point.z + x * Mathf.Sin(yaw) + z * Mathf.Cos(yaw), target.Center.y, out rim)
                || rim.collider != hit.collider || Mathf.Abs(rim.point.y - hit.point.y) > 0.035f
                || rim.normal.y < 0.995f) return;
            points[i + 1] = rim.point + Vector3.up * 0.012f;
        }
        int first = target.Vertices.Count;
        target.Vertices.AddRange(points);
        target.Colors.Add(new Color(0.055f, 0.095f, 0.12f, 0.50f));
        for (int i = 0; i < sides; i++)
        {
            target.Colors.Add(Color.Lerp(new Color(0.08f,0.12f,0.14f,0.38f),
                                  new Color(0.12f,0.17f,0.19f,0.42f), (1 + Mathf.Cos(yaw + i * 0.63f)) / 2));
            target.Triangles.Add(first); target.Triangles.Add(first + 1 + (i + 1) % sides); target.Triangles.Add(first + 1 + i);
        }
        target.Pools.Add(points);
    }

    void CreateClouds(Camera view)
    {
        const int bands = 20, segments = 80;
        var verts = new Vector3[(bands+1)*segments];
        var tint = new Color[verts.Length];
        var arrival = new Vector2[verts.Length];
        Array.Clear(skyArea, 0, skyArea.Length);
        var indices = new List<int>();
        for (int row = 0; row <= bands; row++)
        {
            float elevation = Mathf.Lerp(-0.09f, Mathf.PI/2, row/(float)bands);
            for (int col = 0; col < segments; col++)
            {
                float angle = col * 2 * Mathf.PI / segments;
                var d = new Vector3(Mathf.Cos(angle)*Mathf.Cos(elevation), Mathf.Sin(elevation),
                    Mathf.Sin(angle)*Mathf.Cos(elevation));
                int i = row*segments+col;
                verts[i] = d;
                float scale = 2.3f / (0.4f + Mathf.Max(0,d.y));
                float x = d.x*scale+38, z = d.z*scale+71;
                float noise = 0.7f*Mathf.PerlinNoise(x,z) + 0.3f*Mathf.PerlinNoise(x*2.7f,z*2.7f);
                // Windward patches arrive first. Noise breaks the front into separate banks.
                float threshold = Mathf.Clamp(0.50f + 0.24f * d.x + (noise - 0.5f) * 0.94f, 0.06f, 0.89f);
                arrival[i] = new Vector2(threshold, 0);
                if (row < bands && elevation >= 0)
                {
                    float weight = Mathf.Cos(elevation);
                    for (int k = 0; k <= CoverageBins; k++)
                        skyArea[k] += weight * Mathf.SmoothStep(0, 1, (k / (float)CoverageBins - threshold) / 0.10f);
                }
                var low = snow ? new Color(0.39f,0.43f,0.48f) : new Color(0.19f,0.23f,0.29f);
                var high = snow ? new Color(0.75f,0.78f,0.80f) : new Color(0.54f,0.58f,0.62f);
                tint[i] = Color.Lerp(low, high, Mathf.SmoothStep(0,1,Mathf.InverseLerp(0.2f,0.8f,noise)));
                tint[i].a = Mathf.SmoothStep(0,1,Mathf.InverseLerp(-0.09f,0.09f,d.y));
                if (row == bands) continue;
                int j = row*segments+(col+1)%segments;
                indices.Add(i); indices.Add(j); indices.Add(i+segments);
                indices.Add(j); indices.Add(j+segments); indices.Add(i+segments);
            }
        }
        float area = skyArea[CoverageBins];
        for (int k = 0; k <= CoverageBins; k++) skyArea[k] /= area;
        var go = new GameObject("Overcast sky");
        go.layer = root.layer;
        clouds = go.transform;
        clouds.SetParent(root.transform, false);
        clouds.position = view.transform.position;
        PrepareSky(view);
        var skyMesh = MeshData(verts, tint, indices.ToArray());
        skyMesh.uv = arrival;
        go.AddComponent<MeshFilter>().sharedMesh = skyMesh;
        cloudMaterial = new Material(material);
        cloudMaterial.SetFloat("_Sky", 1);
        cloudMaterial.renderQueue = 2990;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.allowOcclusionWhenDynamic = false;
        renderer.sharedMaterial = cloudMaterial;
        cloudRenderer = renderer;
    }

    Mesh DropMesh()
    {
        var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
        for (int i = 0; i < 5; i++)
        {
            float a = i * Mathf.PI * 0.4f, b = (i + 1) * Mathf.PI * 0.4f;
            var u = new Vector3(Mathf.Cos(a)*0.12f, -0.24f, Mathf.Sin(a)*0.12f);
            var w = new Vector3(Mathf.Cos(b)*0.12f, -0.24f, Mathf.Sin(b)*0.12f);
            int start = v.Count;
            v.AddRange(new[] { Vector3.up * 0.95f, w, u, Vector3.down * 0.5f, u, w });
            Color tint = Color.Lerp(new Color(0.48f,0.68f,0.79f), Color.white, (1 + Mathf.Cos(a))/2);
            for (int k = 0; k < 6; k++) { c.Add(tint); t.Add(start+k); }
        }
        return MeshData(v.ToArray(), c.ToArray(), t.ToArray());
    }

    Mesh RingMesh()
    {
        var v = new Vector3[20]; var c = new Color[20]; var t = new int[60];
        for (int i = 0; i < 10; i++)
        {
            float a = i * Mathf.PI / 5;
            var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            int j = 2*i, next = (j+2)%20;
            v[j] = dir * 0.5f; v[j+1] = dir * 0.43f;
            c[j] = c[j+1] = Color.white;
            int k = i*6;
            t[k]=j; t[k+1]=j+1; t[k+2]=next; t[k+3]=next; t[k+4]=j+1; t[k+5]=next+1;
        }
        return MeshData(v,c,t);
    }

    Mesh MeshData(Vector3[] positions, Color[] tint, int[] indices)
    {
        var mesh = new Mesh();
        mesh.vertices = positions; mesh.colors = tint; mesh.triangles = indices;
        mesh.RecalculateBounds(); meshes.Add(mesh); return mesh;
    }

    void DropPuddleSurface()
    {
        if (puddleRenderer) { puddleRenderer.enabled = false; Object.Destroy(puddleRenderer.gameObject); }
        if (puddleMesh) { meshes.Remove(puddleMesh); Object.Destroy(puddleMesh); }
        if (waterMaterial) Object.Destroy(waterMaterial);
        if (waterTexture) Object.Destroy(waterTexture);
        puddleRenderer = null; puddleMesh = null; wetVertices = null;
        waterMaterial = null; waterTexture = null;
        nextGrowth = 0;
    }

    void StopRain(bool keepSound = false, bool leaveResidue = false)
    {
        if (!keepSound) sound?.End();
        HouseSkyWeather.SetWeather(0, false);
        if (leaveResidue) RetireSurfaceCover();
#if !QUEST
        if (leaveResidue && !snow && field != null && wetWorld != null)
        {
            wetWorld.ClearEaves();
            foreach (var eave in field.Eaves) wetWorld.AddEave(eave.Edge, eave.Ground, eave.Normal);
        }
#endif
        ResetRainExtras();
        if (root) { root.SetActive(false); Object.Destroy(root); }
        if (stormMaterial) Object.Destroy(stormMaterial);
        stormShell = null; stormMaterial = null; daylight = null; cloudRenderer = null; stormRenderer = null;
        if (material) Object.Destroy(material);
        if (cloudMaterial) Object.Destroy(cloudMaterial);
        if (flakeMaterial) Object.Destroy(flakeMaterial);
        flakeMaterial = null;
        gpuSnow?.Destroy(); gpuSnow = null;
        if (waterMaterial) Object.Destroy(waterMaterial);
        if (waterTexture) Object.Destroy(waterTexture);
        clouds = null; weatherView = null;
        foreach (var mesh in meshes) if (mesh) Object.Destroy(mesh);

        rainStarted = false; puddleRenderer = null;
        impacts.Clear(); puddleMesh = null; wetVertices = null; splashes = null;
        meshes.Clear();
        root = null; material = null; field = null; pendingField = null;
        dropBudget = rippleBudget = 0; ready = false;
    }

    public override void OnSceneWasUnloaded(int index, string scene)
    {
#if !QUEST
        if (IsDedicatedHost) return;
#endif
        if (!root) StopRain();
    }
    public override void OnDeinitializeMelon()
    {
#if QUEST
        Camera.onPreCull -= skyCallback;
        Camera.onPostRender -= skyDoneCallback;
#else
        if (IsDedicatedHost)
        {
            ClearPondIce();
            StormHost.Shutdown();
            return;
        }
        Camera.onPreCull -= PrepareSky;
        Camera.onPostRender -= SkyCameraDone;
        Camera.onPostRender -= StereoKeyword.AfterCamera;
        StereoKeyword.Reset();
#endif
        StopRain();
        IceMotion.Owner = null;
        ClearPondIce();
        ClearSurfaceResidue();
        HouseSkyWeather.Reset();
        sound?.Dispose();
        if (weatherShader) Object.Destroy(weatherShader);
        if (snowScreenShader) Object.Destroy(snowScreenShader);
        if (snowFallShader) Object.Destroy(snowFallShader);
    }
}
