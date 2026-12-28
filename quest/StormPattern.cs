using System;
using System.Collections.Generic;

internal sealed class StormPattern
{
	private struct Knot
	{
		internal float Time;

		internal float Intensity;

		internal float Dose;
	}

	private struct Gust
	{
		internal float Start;

		internal float Length;

		internal float Strength;
	}

	private readonly List<Knot> knots = new List<Knot>();

	private readonly List<Gust> gusts = new List<Gust>();

	private readonly List<float> strikes = new List<float>();

	internal int StrikeCount => strikes.Count;

	internal StormPattern(int seed, bool snow, float duration, float steadyDuration)
	{
		Random random = new Random(seed * 1723 + 49);
		Random random2 = new Random(seed * 3001 + 678);
		Random random3 = new Random(seed * 4373 + 129);
		Knot item = new Knot
		{
			Intensity = (snow ? 0.47f : 0.53f)
		};
		knots.Add(item);
		while (item.Time < duration)
		{
			float num = Range(random, 15f, 64f);
			Knot knot = new Knot
			{
				Time = item.Time + num,
				Intensity = Range(random, snow ? 0.28f : 0.24f, snow ? 1.05f : 1.19f)
			};
			knot.Dose = item.Dose + num * (item.Intensity + knot.Intensity) * 0.5f;
			knots.Add(knot);
			item = knot;
		}
		float num3;
		for (float num2 = Range(random2, 3f, 16f); num2 < duration; num2 += num3 + Range(random2, 5f, 36f))
		{
			num3 = Range(random2, 4f, 15f);
			gusts.Add(new Gust
			{
				Start = num2,
				Length = num3,
				Strength = Range(random2, 0.26f, 0.84f)
			});
		}
		if (snow)
		{
			return;
		}
		float val;
		for (float num2 = Range(random3, 6f, 18f); num2 < steadyDuration - 3f; num2 += Math.Max(2.5f, val))
		{
			strikes.Add(num2);
			Evaluate(num2, out var intensity, out var _);
			float num4 = Math.Max(0f, Math.Min(1f, (intensity - 0.24f) / 0.95f));
			val = (0f - (70f + -58f * num4 * num4 * (3f - 2f * num4))) * (float)Math.Log(1.0 - random3.NextDouble() * 0.98);
			if (num4 > 0.55f && random3.NextDouble() < 0.22)
			{
				val = Range(random3, 3f, 9f);
			}
		}
	}

	private static float Range(Random random, float from, float to)
	{
		return from + (to - from) * (float)random.NextDouble();
	}

	internal void Evaluate(float age, out float intensity, out float dose)
	{
		age = Math.Max(0f, age);
		int num = 0;
		int num2 = knots.Count - 1;
		while (num < num2)
		{
			int num3 = (num + num2 + 1) / 2;
			if (knots[num3].Time <= age)
			{
				num = num3;
			}
			else
			{
				num2 = num3 - 1;
			}
		}
		Knot knot = knots[num];
		if (num == knots.Count - 1)
		{
			intensity = knot.Intensity;
			dose = knot.Dose + (age - knot.Time) * intensity;
			return;
		}
		Knot knot2 = knots[num + 1];
		float num4 = knot2.Time - knot.Time;
		float num5 = (age - knot.Time) / num4;
		float num6 = knot2.Intensity - knot.Intensity;
		intensity = knot.Intensity + num6 * num5 * num5 * (3f - 2f * num5);
		dose = knot.Dose + num4 * (knot.Intensity * num5 + num6 * num5 * num5 * num5 * (1f - 0.5f * num5));
	}

	internal float GustAt(float age)
	{
		foreach (Gust gust in gusts)
		{
			if (age < gust.Start)
			{
				break;
			}
			if (!(age >= gust.Start + gust.Length))
			{
				float num = (float)Math.Sin(Math.PI * (double)(age - gust.Start) / (double)gust.Length);
				return gust.Strength * num * num;
			}
		}
		return 0f;
	}

	internal int StrikeAt(float precipitationAge)
	{
		int num = strikes.BinarySearch(precipitationAge);
		if (num < 0)
		{
			return ~num - 1;
		}
		return num;
	}

	internal float StrikeTime(int strike)
	{
		return strikes[strike];
	}
}
