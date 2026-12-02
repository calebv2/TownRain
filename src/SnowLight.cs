using UnityEngine;
#if QUEST
using Il2Cpp;
#endif

internal static class SnowLight
{
    internal static float Daylight(Light sun)
    {
        float light = sun ? (sun.isActiveAndEnabled ? Mathf.Clamp01(sun.intensity/.55f) *
            Mathf.InverseLerp(-.12f,.55f,-sun.transform.forward.y) : 0f) : 1f;
        var clock = GameTimeManager.Instance;
        if (clock) return Mathf.Min(light, FromClock(clock.DayProgress, clock.DayToNightRatio));
        return sun ? light : Mathf.InverseLerp(.025f,.55f,RenderSettings.ambientLight.grayscale);
    }

    // ATT divides its clock at DayToNightRatio. Map either side to half a solar rotation.
    internal static float FromClock(float progress, float ratio)
    {
        ratio = Mathf.Clamp(ratio,.001f,.999f);
        float t = Mathf.Repeat(progress,1f);
        float phase = t < ratio ? t/ratio : 1f+(t-ratio)/(1f-ratio);
        return Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(-.20f,.55f,Mathf.Sin(Mathf.PI*phase)));
    }

    internal static Color Clouds(float day) => Color.Lerp(new Color(.055f,.08f,.13f),Color.white,day);
    internal static Color Flakes(float day) => Color.Lerp(new Color(.16f,.21f,.29f),Color.white,day);
    internal static Color Ground(float day) => Color.Lerp(new Color(.10f,.14f,.20f),new Color(.80f,.86f,.90f),day);
}
