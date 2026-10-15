using System;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>Tiny offline synthesiser used to generate every sound in the app at startup.</summary>
    public sealed class Synth
    {
        public const int Rate = 22050;
        readonly System.Random m_Rng;

        public Synth(int seed) { m_Rng = new System.Random(seed); }

        public float Noise() => (float)(m_Rng.NextDouble() * 2.0 - 1.0);
        public float Rand01() => (float)m_Rng.NextDouble();

        public static float[] Buffer(float seconds) => new float[Mathf.CeilToInt(seconds * Rate)];

        public static AudioClip ToClip(string name, float[] data, bool normalize = true, float peak = 0.85f)
        {
            if (normalize)
            {
                float max = 1e-6f;
                foreach (var s in data) max = Mathf.Max(max, Mathf.Abs(s));
                float g = peak / max;
                for (int i = 0; i < data.Length; i++) data[i] *= g;
            }
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Makes a loop seamless by cross-fading its tail into its head.</summary>
        public static float[] MakeLoop(float[] data, float fadeSeconds)
        {
            int f = Mathf.Min(data.Length / 2, Mathf.CeilToInt(fadeSeconds * Rate));
            int n = data.Length - f;
            var outBuf = new float[n];
            Array.Copy(data, outBuf, n);
            for (int i = 0; i < f; i++)
            {
                float t = i / (float)f;
                outBuf[i] = data[i] * t + data[n + i] * (1f - t);
            }
            return outBuf;
        }

        // ---- Filters -----------------------------------------------------------------------------

        public struct OnePole
        {
            float m_Z;
            public float LowPass(float x, float cutoff)
            {
                float a = Mathf.Exp(-2f * Mathf.PI * cutoff / Rate);
                m_Z = x * (1f - a) + m_Z * a;
                return m_Z;
            }
        }

        /// <summary>RBJ band-pass biquad (constant skirt gain).</summary>
        public struct BandPass
        {
            float m_X1, m_X2, m_Y1, m_Y2;
            public float Process(float x, float freq, float q)
            {
                float w0 = 2f * Mathf.PI * Mathf.Clamp(freq, 20f, Rate * 0.45f) / Rate;
                float alpha = Mathf.Sin(w0) / (2f * q);
                float b0 = alpha, b2 = -alpha, a0 = 1f + alpha, a1 = -2f * Mathf.Cos(w0), a2 = 1f - alpha;
                float y = (b0 * x + b2 * m_X2 - a1 * m_Y1 - a2 * m_Y2) / a0;
                m_X2 = m_X1; m_X1 = x; m_Y2 = m_Y1; m_Y1 = y;
                return y;
            }
        }

        public static float Env(float t, float attack, float decay)
        {
            if (t < 0f) return 0f;
            if (t < attack) return t / attack;
            return Mathf.Exp(-(t - attack) / Mathf.Max(decay, 1e-4f));
        }

        public static float NoteHz(int midi) => 440f * Mathf.Pow(2f, (midi - 69) / 12f);

        /// <summary>Music-box / celesta tone: fundamental, octave and an inharmonic tine partial.</summary>
        public static void AddBell(float[] buf, float start, int midi, float vel, float decay = 1.4f)
        {
            float f = NoteHz(midi);
            int s0 = Mathf.FloorToInt(start * Rate);
            int len = Mathf.Min(buf.Length - s0, Mathf.CeilToInt(decay * 4f * Rate));
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)Rate;
                float e = Env(t, 0.003f, decay);
                float s = Mathf.Sin(2f * Mathf.PI * f * t)
                          + 0.35f * Mathf.Sin(2f * Mathf.PI * f * 2f * t) * Mathf.Exp(-t * 3f)
                          + 0.18f * Mathf.Sin(2f * Mathf.PI * f * 2.76f * t) * Mathf.Exp(-t * 6f);
                buf[s0 + i] += s * e * vel;
            }
        }
    }
}
