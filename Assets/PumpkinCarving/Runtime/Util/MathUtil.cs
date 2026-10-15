using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>Small deterministic math helpers shared by the procedural generators.</summary>
    public static class MathUtil
    {
        public const float TwoPi = Mathf.PI * 2f;

        /// <summary>Integer hash → [0,1). Stable across platforms.</summary>
        public static float Hash01(int x)
        {
            unchecked
            {
                uint h = (uint)x;
                h ^= 2747636419u;
                h *= 2654435769u;
                h ^= h >> 16;
                h *= 2654435769u;
                h ^= h >> 16;
                h *= 2654435769u;
                return (h & 0x00FFFFFF) / 16777216f;
            }
        }

        public static float Hash01(int x, int y) => Hash01(x * 73856093 ^ y * 19349663);
        public static float Hash01(int x, int y, int z) => Hash01(x * 73856093 ^ y * 19349663 ^ z * 83492791);

        public static float Range(int seed, float min, float max) => Mathf.Lerp(min, max, Hash01(seed));

        static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

        /// <summary>Smooth value noise in 2D, roughly [-1,1].</summary>
        public static float ValueNoise(float x, float y, int seed = 0)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            float a = Hash01(ix, iy, seed), b = Hash01(ix + 1, iy, seed);
            float c = Hash01(ix, iy + 1, seed), d = Hash01(ix + 1, iy + 1, seed);
            float ux = Fade(fx), uy = Fade(fy);
            return Mathf.Lerp(Mathf.Lerp(a, b, ux), Mathf.Lerp(c, d, ux), uy) * 2f - 1f;
        }

        /// <summary>Smooth value noise in 3D, roughly [-1,1].</summary>
        public static float ValueNoise(Vector3 p, int seed = 0)
        {
            int ix = Mathf.FloorToInt(p.x), iy = Mathf.FloorToInt(p.y), iz = Mathf.FloorToInt(p.z);
            float fx = p.x - ix, fy = p.y - iy, fz = p.z - iz;
            float ux = Fade(fx), uy = Fade(fy), uz = Fade(fz);
            float n000 = Hash01(ix, iy, iz + seed * 7919), n100 = Hash01(ix + 1, iy, iz + seed * 7919);
            float n010 = Hash01(ix, iy + 1, iz + seed * 7919), n110 = Hash01(ix + 1, iy + 1, iz + seed * 7919);
            float n001 = Hash01(ix, iy, iz + 1 + seed * 7919), n101 = Hash01(ix + 1, iy, iz + 1 + seed * 7919);
            float n011 = Hash01(ix, iy + 1, iz + 1 + seed * 7919), n111 = Hash01(ix + 1, iy + 1, iz + 1 + seed * 7919);
            float x00 = Mathf.Lerp(n000, n100, ux), x10 = Mathf.Lerp(n010, n110, ux);
            float x01 = Mathf.Lerp(n001, n101, ux), x11 = Mathf.Lerp(n011, n111, ux);
            return Mathf.Lerp(Mathf.Lerp(x00, x10, uy), Mathf.Lerp(x01, x11, uy), uz) * 2f - 1f;
        }

        public static float Fbm(float x, float y, int octaves, int seed = 0)
        {
            float sum = 0f, amp = 0.5f, freq = 1f;
            for (int i = 0; i < octaves; i++)
            {
                sum += ValueNoise(x * freq, y * freq, seed + i * 31) * amp;
                freq *= 2.03f;
                amp *= 0.5f;
            }
            return sum;
        }

        public static float Smooth01(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        public static float EaseOutBack(float t, float overshoot = 1.70158f)
        {
            t = Mathf.Clamp01(t) - 1f;
            return t * t * ((overshoot + 1f) * t + overshoot) + 1f;
        }

        public static float EaseOutCubic(float t) { t = 1f - Mathf.Clamp01(t); return 1f - t * t * t; }
        public static float EaseInOutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            return t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) / 2f;
        }

        public static float EaseOutElastic(float t)
        {
            t = Mathf.Clamp01(t);
            if (t <= 0f || t >= 1f) return t;
            const float c4 = TwoPi / 3f;
            return Mathf.Pow(2f, -10f * t) * Mathf.Sin((t * 10f - 0.75f) * c4) + 1f;
        }

        /// <summary>Wraps a horizontal UV delta into [-0.5, 0.5].</summary>
        public static float WrapDelta(float du)
        {
            du -= Mathf.Round(du);
            return du;
        }

        /// <summary>Frame-rate independent exponential smoothing factor.</summary>
        public static float Damp(float sharpness, float dt) => 1f - Mathf.Exp(-sharpness * dt);

        public static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out var c);
            return c;
        }
    }
}
