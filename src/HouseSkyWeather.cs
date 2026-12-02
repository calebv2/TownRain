using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

// House Mod supplies a fresh sky property block on each clock refresh.
internal static class HouseSkyWeather
{
    static readonly int NativeGradient = Shader.PropertyToID("_NativeGradient");
    static readonly int Daylight = Shader.PropertyToID("_Daylight");
    static readonly int SunColor = Shader.PropertyToID("_SunColor");
    static readonly int[] SkyColors =
    {
        Shader.PropertyToID("_NativeSkyBottom"),
        Shader.PropertyToID("_NativeSkyMiddle"),
        Shader.PropertyToID("_NativeSkyTop")
    };

    static float coverage, outdoorDay;
    static bool snowfall;
    static bool installed;

    internal static void Install(HarmonyLib.Harmony harmony)
    {
        if (installed) return;
        var preview = AccessTools.TypeByName("HouseMod.Visuals.HouseSkyPreview");
        if (preview == null) return;
        var refresh = AccessTools.DeclaredMethod(preview, "Refresh", Type.EmptyTypes);
        if (refresh == null) return;
        harmony.Patch(refresh, transpiler: new HarmonyMethod(typeof(HouseSkyWeather), nameof(UseWeatherSky)));
        installed = true;
    }

    internal static void SetWeather(float cloudCoverage, bool snow, float day = 1f)
    {
        coverage = Mathf.Clamp01(cloudCoverage);
        snowfall = snow;
        outdoorDay = day;
    }

    internal static void Reset()
    {
        coverage = 0f;
        installed = false;
    }

    static IEnumerable<CodeInstruction> UseWeatherSky(IEnumerable<CodeInstruction> instructions)
    {
        var original = AccessTools.Method(typeof(Renderer), nameof(Renderer.SetPropertyBlock),
            new[] { typeof(MaterialPropertyBlock) });
        var replacement = AccessTools.DeclaredMethod(typeof(HouseSkyWeather), nameof(ApplySky));
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(original))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = replacement;
            }
            yield return instruction;
        }
    }

    static void ApplySky(Renderer renderer, MaterialPropertyBlock block)
    {
        if (coverage > 0.001f && block != null)
        {
            float daylight = Mathf.Clamp01(block.GetFloat(Daylight));
            if (snowfall) daylight = Mathf.Min(daylight, outdoorDay);
            float strength = coverage * Mathf.Lerp(0.35f, 1f, daylight);
            var overcast = snowfall ? new Color(0.47f, 0.53f, 0.62f) : new Color(0.23f, 0.28f, 0.36f);
            bool nativeSky = block.GetFloat(NativeGradient) > 0.5f;
            var material = renderer.sharedMaterial;
            if (nativeSky || (material && material.HasProperty(SkyColors[2])))
            {
                block.SetFloat(NativeGradient, 1f);
                for (int i = 0; i < SkyColors.Length; i++)
                {
                    int property = SkyColors[i];
                    Color original = nativeSky ? block.GetColor(property) : material.GetColor(property);
                    Color grey = overcast * Mathf.Lerp(snowfall ? 0.085f : 0.34f, 1f, daylight) * (1.10f - i * 0.12f);
                    grey.a = original.a;
                    block.SetColor(property, Color.Lerp(original, grey, strength));
                }
            }
            var sun = block.GetColor(SunColor);
            float dim = 1f - 0.84f * coverage;
            block.SetColor(SunColor, new Color(sun.r*dim, sun.g*dim, sun.b*dim, sun.a));
        }
        renderer.SetPropertyBlock(block);
    }
}
