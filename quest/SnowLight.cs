using System;
using UnityEngine;

internal static class SnowLight
{
	internal static float Daylight(Light sun)
	{
		float num = ((!sun) ? 1f : (sun.isActiveAndEnabled ? (Mathf.Clamp01(sun.intensity / 0.55f) * Mathf.InverseLerp(-0.12f, 0.55f, 0f - sun.transform.forward.y)) : 0f));
		GameTimeManager instance = GameTimeManager.Instance;
		if ((bool)instance)
		{
			return Mathf.Min(num, FromClock(instance.DayProgress, instance.DayToNightRatio));
		}
		if (!sun)
		{
			return Mathf.InverseLerp(0.025f, 0.55f, RenderSettings.ambientLight.grayscale);
		}
		return num;
	}

	internal static float FromClock(float progress, float ratio)
	{
		ratio = Mathf.Clamp(ratio, 0.001f, 0.999f);
		float num = Mathf.Repeat(progress, 1f);
		float num2 = ((num < ratio) ? (num / ratio) : (1f + (num - ratio) / (1f - ratio)));
		return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.2f, 0.55f, Mathf.Sin((float)Math.PI * num2)));
	}

	internal static Color Clouds(float day)
	{
		return Color.Lerp(new Color(0.055f, 0.08f, 0.13f), Color.white, day);
	}

	internal static Color Flakes(float day)
	{
		return Color.Lerp(new Color(0.16f, 0.21f, 0.29f), Color.white, day);
	}
}
