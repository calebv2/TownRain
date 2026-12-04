using System;
using System.Collections.Generic;

internal sealed class StormPattern
{
    struct Knot
    {
        internal float Time, Intensity, Dose;
    }
    struct Gust
    {
        internal float Start, Length, Strength;
    }

    readonly List<Knot> knots = new List<Knot>();
    readonly List<Gust> gusts = new List<Gust>();
    readonly List<float> strikes = new List<float>();

    internal StormPattern(int seed, bool snow, float duration, float steadyDuration)
    {
        var intensity = new Random(unchecked(seed * 1723 + 49));
        var wind = new Random(unchecked(seed * 3001 + 678));
        var lightning = new Random(unchecked(seed * 4373 + 129));
        var previous = new Knot { Intensity = snow ? 0.47f : 0.53f };
        knots.Add(previous);
        while (previous.Time < duration)
        {
            float span = Range(intensity, 15, 64);
            var next = new Knot
            {
                Time = previous.Time + span,
                Intensity = Range(intensity, snow ? 0.28f : 0.24f, snow ? 1.05f : 1.19f)
            };
            next.Dose = previous.Dose + span * (previous.Intensity + next.Intensity) * 0.5f;
            knots.Add(next);
            previous = next;
        }

        float when = Range(wind, 3, 16);
        while (when < duration)
        {
            float length = Range(wind, 4, 15);
            gusts.Add(new Gust { Start = when, Length = length, Strength = Range(wind,0.26f,0.84f) });
            when += length + Range(wind, 5, 36);
        }

        if (snow) return;
        // Heavier rain brings more lightning: about one strike every 70 s in light rain,
        // every 12 s in a downpour, with occasional quick follow-up strikes.
        when = Range(lightning, 6, 18);
        while (when < steadyDuration - 3f)
        {
            strikes.Add(when);
            Evaluate(when, out float heavy, out _);
            float storm = Math.Max(0f, Math.Min(1f, (heavy - 0.24f) / 0.95f));
            float meanGap = 70f + (12f - 70f) * storm * storm * (3f - 2f * storm);
            float gap = -meanGap * (float)Math.Log(1.0 - lightning.NextDouble() * 0.98);
            if (storm > 0.55f && lightning.NextDouble() < 0.22) gap = Range(lightning, 3, 9);
            when += Math.Max(2.5f, gap);
        }
    }

    internal int StrikeCount => strikes.Count;

    static float Range(Random random, float from, float to) =>
        from + (to-from) * (float)random.NextDouble();

    internal void Evaluate(float age, out float intensity, out float dose)
    {
        age = Math.Max(0, age);
        int low = 0, high = knots.Count - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (knots[middle].Time <= age) low = middle;
            else high = middle - 1;
        }
        var first = knots[low];
        if (low == knots.Count - 1)
        {
            intensity = first.Intensity;
            dose = first.Dose + (age - first.Time) * intensity;
            return;
        }
        var next = knots[low+1];
        float span = next.Time - first.Time, u = (age - first.Time) / span;
        float difference = next.Intensity - first.Intensity;
        intensity = first.Intensity + difference * u*u*(3f-2f*u);
        dose = first.Dose + span * (first.Intensity*u + difference*u*u*u*(1f-0.5f*u));
    }

    internal float GustAt(float age)
    {
        foreach (var gust in gusts)
        {
            if (age < gust.Start) break;
            if (age >= gust.Start + gust.Length) continue;
            float envelope = (float)Math.Sin(Math.PI * (age - gust.Start) / gust.Length);
            return gust.Strength * envelope * envelope;
        }
        return 0;
    }

    internal int StrikeAt(float precipitationAge)
    {
        int index = strikes.BinarySearch(precipitationAge);
        return index >= 0 ? index : ~index - 1;
    }

    internal float StrikeTime(int strike) => strikes[strike];
}
