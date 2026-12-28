using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

internal static class HouseSkyWeather
{
	private static readonly int NativeGradient = Shader.PropertyToID("_NativeGradient");

	private static readonly int Daylight = Shader.PropertyToID("_Daylight");

	private static readonly int SunColor = Shader.PropertyToID("_SunColor");

	private static readonly int[] SkyColors = new int[3]
	{
		Shader.PropertyToID("_NativeSkyBottom"),
		Shader.PropertyToID("_NativeSkyMiddle"),
		Shader.PropertyToID("_NativeSkyTop")
	};

	private static PropertyInfo reading;

	private static float coverage;

	private static float outdoorDay;

	private static bool snowfall;

	private static bool installed;

	internal static void Install(HarmonyLib.Harmony harmony)
	{
		if (installed)
		{
			return;
		}
		Type type = QuestTypes.Find("HouseMod.Visuals.HouseSkyPreview");
		if (!(type == null))
		{
			MethodInfo methodInfo = AccessTools.DeclaredMethod(type, "Refresh", Type.EmptyTypes);
			reading = AccessTools.Property(type, "ReadingNativeClock");
			if (!(methodInfo == null) && reading != null)
			{
				harmony.Patch(methodInfo, null, new HarmonyMethod(typeof(HouseSkyWeather), "AfterRefresh"));
				installed = true;
			}
		}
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

	// The house sky fills its settings afresh each time it reads the game's clock; grade them right after.
	private static void AfterRefresh(object __instance, MaterialPropertyBlock ___properties, MeshRenderer ___skyRenderer)
	{
		if (coverage > 0.001f && ___properties != null && (bool)___skyRenderer && (bool)reading.GetValue(__instance))
		{
			ApplySky(___skyRenderer, ___properties);
		}
	}

	private static void ApplySky(Renderer renderer, MaterialPropertyBlock block)
	{
		if (coverage > 0.001f && block != null)
		{
			float num = Mathf.Clamp01(block.GetFloat(Daylight));
			if (snowfall)
			{
				num = Mathf.Min(num, outdoorDay);
			}
			float t = coverage * Mathf.Lerp(0.35f, 1f, num);
			Color color = (snowfall ? new Color(0.47f, 0.53f, 0.62f) : new Color(0.23f, 0.28f, 0.36f));
			bool flag = block.GetFloat(NativeGradient) > 0.5f;
			Material sharedMaterial = renderer.sharedMaterial;
			if (flag || ((bool)sharedMaterial && sharedMaterial.HasProperty(SkyColors[2])))
			{
				block.SetFloat(NativeGradient, 1f);
				for (int i = 0; i < SkyColors.Length; i++)
				{
					int nameID = SkyColors[i];
					Color a = (flag ? block.GetColor(nameID) : sharedMaterial.GetColor(nameID));
					Color b = color * Mathf.Lerp(snowfall ? 0.085f : 0.34f, 1f, num) * (1.1f - (float)i * 0.12f);
					b.a = a.a;
					block.SetColor(nameID, Color.Lerp(a, b, t));
				}
			}
			Color color2 = block.GetColor(SunColor);
			float num2 = 1f - 0.84f * coverage;
			block.SetColor(SunColor, new Color(color2.r * num2, color2.g * num2, color2.b * num2, color2.a));
		}
		renderer.SetPropertyBlock(block);
	}
}
