using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

// Editor-only bake. Every sample depends on its sky direction, never a face seed,
// a camera transform, the editor clock or Unity's shared random state.
public static class RainCloudAsset
{
    const int Side = 256;
    const int Area = Side * Side;
    const float Floor = 77f / 255f;

    public static Cubemap Build()
    {
        var raw = new float[6 * Area];
        for (int face = 0; face < 6; ++face)
        for (int y = 0; y < Side; ++y)
        for (int x = 0; x < Side; ++x)
        {
            float u = (2f * x + 1f) / Side - 1f;
            float v = (2f * y + 1f) / Side - 1f;
            raw[face * Area + y * Side + x] = Density(Direction((CubemapFace)face, u, v));
        }

        // Use the same tone curve for every face. Percentiles keep storms readable
        // even in the deepest troughs without wide areas of solid white cloud.
        var ordered = (float[])raw.Clone();
        Array.Sort(ordered);
        int n = ordered.Length;
        float lo = ordered[n / 200], mid = ordered[n / 2], hi = ordered[n - 1 - n / 200];
        if (!(lo < mid && mid < hi)) throw new InvalidOperationException("Degenerate cloud field");

        // This constructor explicitly requests linear storage on Unity 2020.3.
        var cube = new Cubemap(Side, GraphicsFormat.R8G8B8A8_UNorm, TextureCreationFlags.MipChain);
        try
        {
            if (cube.format != TextureFormat.RGBA32 || cube.graphicsFormat != GraphicsFormat.R8G8B8A8_UNorm)
                throw new InvalidOperationException("Storm coverage requires linear RGBA32");
            cube.name = "TownRain Storm Coverage";
            cube.wrapMode = TextureWrapMode.Clamp;
            cube.filterMode = FilterMode.Trilinear;
            var colors = new Color[Area];
            int[] hist = new int[256], upper = new int[256], horizon = new int[256];
            double sum = 0;
            for (int face = 0; face < 6; ++face)
            {
                for (int p = 0; p < Area; ++p)
                {
                    float value = Tone(raw[face * Area + p], lo, mid, hi);
                    int code = (int)(value * 255f + 0.5f);
                    colors[p] = new Color(code / 255f, 0f, 0f, 1f);
                    hist[code]++;
                    sum += code;
                    bool side = face != (int)CubemapFace.PositiveY && face != (int)CubemapFace.NegativeY;
                    if (face == (int)CubemapFace.PositiveY || (side && p / Side < Side / 2)) upper[code]++;
                    if (side && Math.Abs(p / Side - (Side - 1) * 0.5f) <= 12f) horizon[code]++;
                }
                cube.SetPixels(colors, (CubemapFace)face, 0);
            }
            cube.Apply(true, false);
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "TOWNRAIN_CLOUD_ASSET {0}x{0} faces=6 format={1} mips={2} min={3:F3} p10={4:F3} " +
                "median={5:F3} p90={6:F3} max={7:F3} mean={8:F3} upperMedian={9:F3} horizonP10={10:F3} horizonP90={11:F3}",
                Side, cube.graphicsFormat, cube.mipmapCount, Percentile(hist, 0), Percentile(hist, 10),
                Percentile(hist, 50), Percentile(hist, 90), Percentile(hist, 100), sum / (255.0 * n),
                Percentile(upper, 50), Percentile(horizon, 10), Percentile(horizon, 90)));
            return cube;
        }
        catch
        {
            UnityEngine.Object.DestroyImmediate(cube);
            throw;
        }
    }

    static float Percentile(int[] hist, int percent)
    {
        int total = 0;
        foreach (int count in hist) total += count;
        int index = (total - 1) * percent / 100;
        for (int i = 0; i < hist.Length; ++i)
            if ((index -= hist[i]) < 0) return i / 255f;
        throw new InvalidOperationException("Empty cloud histogram");
    }

    static Vector3 Direction(CubemapFace face, float u, float v)
    {
        // Cube lookup convention. Opposite sides of each shared edge evaluate
        // to the same unit vector, including the two polar faces.
        switch (face)
        {
            case CubemapFace.PositiveX: return new Vector3(1, -v, -u).normalized;
            case CubemapFace.NegativeX: return new Vector3(-1, -v, u).normalized;
            case CubemapFace.PositiveY: return new Vector3(u, 1, v).normalized;
            case CubemapFace.NegativeY: return new Vector3(u, -1, -v).normalized;
            case CubemapFace.PositiveZ: return new Vector3(u, -v, 1).normalized;
            case CubemapFace.NegativeZ: return new Vector3(-u, -v, -1).normalized;
            default: throw new ArgumentOutOfRangeException(nameof(face));
        }
    }

    static float Tone(float value, float lo, float mid, float hi)
    {
        bool high = value >= mid;
        float x = Clamp(high ? (value - mid) / (hi - mid) : (mid - value) / (mid - lo));
        // Lift midtone contrast, then taper the extremes. The gentle shelves
        // suggest painted value bands without sharp transitions at mip levels.
        float t = x * (1.6f - 0.6f * x);
        float tier = t * 5f;
        float f = tier - (float)Math.Floor(tier);
        t += 0.09f * (f * f * (3f - 2f * f) - f);
        return 0.75f + (high ? 0.25f : Floor - 0.75f) * t;
    }

    static float Density(Vector3 d)
    {
        // A curved cloud deck. More layers fit near the horizon than overhead.
        float stretch = 1f / (0.64f + 0.36f * d.y * d.y);
        var p = new Vector3(d.x * stretch, d.y * 1.6f, d.z * stretch);
        var a = Rotate(p * 2.07f) + new Vector3(6.43f, 2.11f, -3.81f);
        var warp = new Vector3(Noise(a, 351u), Noise(a, 709u), Noise(a, 2089u));
        var q = Rotate(p + warp * 0.125f);
        var shear = Rotate(q * 4.43f) + new Vector3(-1.4f, 8.5f, 3.2f);
        q += new Vector3(Noise(shear, 43u), Noise(shear, 937u), Noise(shear, 1879u)) * 0.043f;

        // Carry broad shadow banks across multiple billows. Offset and rotate
        // the rolls independently so their outlines don't line up at any scale.
        float banks = Noise(q * 1.85f, 1729u);
        float rolls = Lobes(q * 3.24f, 4297u);
        var r = Rotate(q);
        float tufts = Lobes(r * 7.38f, 23911u);
        float fringe = Noise(Rotate(r) * 14.15f, 7639u);
        float grain = Noise(q * 27.5f, 9199u);
        return 0.53f * banks + 0.96f * rolls + 0.43f * tufts + 0.103f * fringe + 0.044f * grain;
    }

    // Orthonormal basis with no axis parallel to a cube edge.
    static Vector3 Rotate(Vector3 p)
    {
        return new Vector3(0.36f*p.x - 0.48f*p.y + 0.80f*p.z,
                           0.80f*p.x + 0.60f*p.y,
                          -0.48f*p.x + 0.64f*p.y + 0.60f*p.z);
    }

    static uint Hash(int x, int y, int z, uint seed)
    {
        unchecked
        {
            uint h = seed ^ ((uint)x * 0x8da6b343u) ^ ((uint)y * 0xd8163841u) ^ ((uint)z * 0xcb1ab31fu);
            h ^= h >> 16;
            h *= 0x7feb352du;
            h ^= h >> 15;
            h *= 0x846ca68bu;
            return h ^ (h >> 16);
        }
    }

    static float Clamp(float x) { return x < 0f ? 0f : x > 1f ? 1f : x; }

    // Compact rounded profiles with a soft union at their shoulders. Each
    // profile dies within one cell so no omitted neighbour can affect the edge.
    static float Lobes(Vector3 p, uint seed)
    {
        int x = (int)Math.Floor(p.x), y = (int)Math.Floor(p.y), z = (int)Math.Floor(p.z);
        float best = -0.22f;
        for (int k = z - 1; k <= z + 1; ++k)
        for (int j = y - 1; j <= y + 1; ++j)
        for (int i = x - 1; i <= x + 1; ++i)
        {
            uint h = Hash(i, j, k, seed);
            float dx = p.x - i - (0.08f + (h & 255u) * (0.84f / 255f));
            float dy = p.y - j - (0.08f + ((h >> 8) & 255u) * (0.84f / 255f));
            float dz = p.z - k - (0.08f + ((h >> 16) & 255u) * (0.84f / 255f));
            float radius = 0.54f + (h >> 24) * (0.29f / 255f);
            float puff = radius * radius - (dx*dx + dy*dy + dz*dz);
            float blend = Math.Max(0f, 0.13f - Math.Abs(best - puff));
            best = Math.Max(best, puff) + blend * blend / 0.52f;
        }
        return best;
    }

    static float Noise(Vector3 p, uint seed)
    {
        int x = (int)Math.Floor(p.x), y = (int)Math.Floor(p.y), z = (int)Math.Floor(p.z);
        float dx = p.x - x, dy = p.y - y, dz = p.z - z;
        float a = Curve(dx), b = Curve(dy), c = Curve(dz);
        float sum = 0f;
        for (int k = 0; k < 2; ++k)
        for (int j = 0; j < 2; ++j)
        for (int i = 0; i < 2; ++i)
        {
            uint h = Hash(x + i, y + j, z + k, seed);
            float w = (i == 0 ? 1f-a : a) * (j == 0 ? 1f-b : b) * (k == 0 ? 1f-c : c);
            float ax = dx - i, ay = dy - j, az = dz - k;
            float u = (h & 4u) == 0u ? ax : ay;
            float v = (h & 8u) == 0u ? az : ((h & 4u) == 0u ? ay : ax);
            sum += w * (((h & 1u) == 0u ? u : -u) + ((h & 2u) == 0u ? v : -v));
        }
        return sum;
    }

    static float Curve(float x) { return x * x * x * (x * (x * 6f - 15f) + 10f); }
}
