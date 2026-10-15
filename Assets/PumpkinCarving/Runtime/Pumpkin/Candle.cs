using UnityEngine;
using UnityEngine.Rendering;

namespace PumpkinCarving
{
    public enum FlameStyle { Classic, Ghostly, Witchy, Bloodmoon, Spectral }

    /// <summary>
    /// Pillar candle with a procedural flame. Drives the light intensity used by the pumpkin
    /// shaders and by the jack-o'-lantern projection.
    /// </summary>
    public sealed class Candle : MonoBehaviour
    {
        public bool Lit { get; private set; }
        public float Intensity { get; private set; }
        public Color LightColor { get; private set; } = new Color(1f, 0.56f, 0.2f);
        public FlameStyle Style { get; private set; }
        public float Brightness { get; set; } = 1f;

        /// <summary>World position of the flame's optical centre (used for lighting).</summary>
        public Vector3 FlamePosition => m_FlameRoot != null ? m_FlameRoot.position + Vector3.up * (0.018f * m_Scale) : transform.position;

        Transform m_FlameRoot;
        MeshRenderer m_Flame, m_Halo, m_WickTip;
        Material m_FlameMat, m_HaloMat, m_WaxMat, m_WickMat;
        float m_Scale = 1f;
        float m_Ignite;      // 0..1 ignition animation
        float m_Target;      // 0 or 1
        float m_Seed;
        float m_Gust;

        static Mesh s_Quad;

        public static Color StyleColor(FlameStyle s)
        {
            switch (s)
            {
                case FlameStyle.Ghostly: return new Color(0.45f, 1f, 0.42f);
                case FlameStyle.Witchy: return new Color(0.72f, 0.36f, 1f);
                case FlameStyle.Bloodmoon: return new Color(1f, 0.16f, 0.07f);
                case FlameStyle.Spectral: return new Color(0.35f, 0.7f, 1f);
                default: return new Color(1f, 0.56f, 0.2f);
            }
        }

        static Color StyleCore(FlameStyle s)
        {
            switch (s)
            {
                case FlameStyle.Ghostly: return new Color(0.85f, 1f, 0.8f);
                case FlameStyle.Witchy: return new Color(0.95f, 0.8f, 1f);
                case FlameStyle.Bloodmoon: return new Color(1f, 0.65f, 0.4f);
                case FlameStyle.Spectral: return new Color(0.85f, 0.95f, 1f);
                default: return new Color(1f, 0.93f, 0.68f);
            }
        }

        public void Build(float scale)
        {
            m_Scale = scale;
            m_Seed = Random.value * 100f;
            float radius = 0.021f * scale, height = 0.05f * scale;

            m_WaxMat = PumpkinAssets.NewMaterial("PumpkinCarving/EnvLit", "CandleWax");
            m_WaxMat.SetColor("_BaseColor", new Color(0.93f, 0.86f, 0.70f));
            m_WaxMat.SetFloat("_Rough", 0.55f);
            m_WaxMat.SetFloat("_Wrap", 0.5f);
            m_WaxMat.SetFloat("_Pattern", 5);
            m_WaxMat.SetFloat("_Translucency", 0.6f);

            var wax = new GameObject("Wax");
            wax.transform.SetParent(transform, false);
            wax.AddComponent<MeshFilter>().sharedMesh = BuildWax(radius, height, m_Seed);
            var waxMr = wax.AddComponent<MeshRenderer>();
            waxMr.sharedMaterial = m_WaxMat;
            waxMr.shadowCastingMode = ShadowCastingMode.Off;

            // Wick: short, slightly curled, glowing tip.
            m_WickMat = PumpkinAssets.NewMaterial("PumpkinCarving/EnvLit", "Wick");
            m_WickMat.SetColor("_BaseColor", new Color(0.05f, 0.04f, 0.035f));
            float wickBase = height - 0.004f * scale;
            var path = new[]
            {
                new Vector3(0, wickBase, 0), new Vector3(0.0005f * scale, wickBase + 0.005f * scale, 0),
                new Vector3(0.0018f * scale, wickBase + 0.009f * scale, 0.0006f * scale),
            };
            var wick = new GameObject("Wick");
            wick.transform.SetParent(transform, false);
            wick.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Tube("Wick", path, new[] { 0.0011f * scale, 0.001f * scale, 0.0008f * scale }, 6, Color.white);
            m_WickTip = wick.AddComponent<MeshRenderer>();
            m_WickTip.sharedMaterial = m_WickMat;
            m_WickTip.shadowCastingMode = ShadowCastingMode.Off;

            if (s_Quad == null) s_Quad = ProcMesh.Quad("FlameQuad", 1f, 1f);

            m_FlameRoot = new GameObject("Flame").transform;
            m_FlameRoot.SetParent(transform, false);
            m_FlameRoot.localPosition = new Vector3(0.0012f * scale, wickBase + 0.004f * scale, 0f);

            m_FlameMat = PumpkinAssets.NewMaterial("PumpkinCarving/Flame", "Flame");
            m_FlameMat.SetVector("_Size", new Vector4(0.0115f * scale, 0.042f * scale, 0, 0));
            m_FlameMat.SetFloat("_Seed", m_Seed);
            var flame = new GameObject("FlameQuad");
            flame.transform.SetParent(m_FlameRoot, false);
            flame.AddComponent<MeshFilter>().sharedMesh = s_Quad;
            m_Flame = flame.AddComponent<MeshRenderer>();
            m_Flame.sharedMaterial = m_FlameMat;
            m_Flame.shadowCastingMode = ShadowCastingMode.Off;
            // Billboard is built in the vertex shader; bounds must cover it.
            s_Quad.bounds = new Bounds(Vector3.zero, Vector3.one * 0.5f);

            m_HaloMat = PumpkinAssets.NewMaterial("PumpkinCarving/Glow", "CandleHalo");
            m_HaloMat.SetFloat("_Size", 0.16f * scale);
            m_HaloMat.SetFloat("_Falloff", 5f);
            var halo = new GameObject("Halo");
            halo.transform.SetParent(m_FlameRoot, false);
            halo.transform.localPosition = new Vector3(0, 0.016f * scale, 0);
            halo.AddComponent<MeshFilter>().sharedMesh = s_Quad;
            m_Halo = halo.AddComponent<MeshRenderer>();
            m_Halo.sharedMaterial = m_HaloMat;
            m_Halo.shadowCastingMode = ShadowCastingMode.Off;

            SetStyle(FlameStyle.Classic);
            SetLit(false, true);
        }

        static Mesh BuildWax(float radius, float height, float seed)
        {
            int s = Mathf.FloorToInt(seed);
            // Profile: bottom centre → side → melted lip → pool → wick base.
            Vector2 Profile(float t)
            {
                if (t < 0.08f) return new Vector2(Mathf.Lerp(0f, radius, t / 0.08f), 0f);
                if (t < 0.7f) return new Vector2(radius, Mathf.Lerp(0f, height, (t - 0.08f) / 0.62f));
                if (t < 0.8f)
                {
                    float k = (t - 0.7f) / 0.1f;
                    return new Vector2(radius * (1f - 0.12f * k), height + 0.002f * Mathf.Sin(k * Mathf.PI));
                }
                float q = (t - 0.8f) / 0.2f;
                return new Vector2(radius * 0.88f * (1f - q), height - 0.004f * Mathf.Sin(q * Mathf.PI * 0.5f));
            }

            float Drips(float u, float v)
            {
                // Wax drips run down from the lip.
                float a = u * MathUtil.TwoPi;
                float d = 0f;
                for (int i = 0; i < 5; i++)
                {
                    float c = MathUtil.Hash01(s * 13 + i) * MathUtil.TwoPi;
                    float len = MathUtil.Range(s * 17 + i, 0.15f, 0.55f);
                    float w = MathUtil.Range(s * 19 + i, 0.08f, 0.18f);
                    float da = Mathf.DeltaAngle(a * Mathf.Rad2Deg, c * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                    float along = Mathf.InverseLerp(0.7f, 0.7f - len * 0.62f, v);
                    d += Mathf.Exp(-da * da / (w * w)) * (along > 0f && along < 1f ? Mathf.Sqrt(1f - along) : 0f);
                }
                float lip = v > 0.65f && v < 0.8f ? 1f + 0.05f * Mathf.Sin(a * 7f + s) : 1f;
                return (1f + 0.07f * Mathf.Min(d, 1f)) * lip;
            }

            return ProcMesh.Lathe("CandleWax", Profile, 32, 24, (u, v) => Color.white, Drips);
        }

        public void SetStyle(FlameStyle style)
        {
            Style = style;
            LightColor = StyleColor(style);
            if (m_FlameMat != null)
            {
                m_FlameMat.SetColor("_Color", LightColor);
                m_FlameMat.SetColor("_CoreColor", StyleCore(style));
            }
        }

        public void SetLit(bool lit, bool instant = false)
        {
            Lit = lit;
            m_Target = lit ? 1f : 0f;
            if (instant) m_Ignite = m_Target;
        }

        public void Gust(float amount) => m_Gust = Mathf.Max(m_Gust, amount);

        void Update()
        {
            float dt = Application.isPlaying ? Time.deltaTime : 0.02f;
            Tick(Application.isPlaying ? Time.time : (float)Time.realtimeSinceStartupAsDouble, dt);
        }

        /// <summary>Advances flicker. Public so edit-mode tools can drive it deterministically.</summary>
        public void Tick(float time, float dt)
        {
            float rate = m_Target > m_Ignite ? 1.6f : 2.5f;
            m_Ignite = Mathf.MoveTowards(m_Ignite, m_Target, dt * rate);
            m_Gust = Mathf.MoveTowards(m_Gust, 0f, dt * 0.8f);

            float t = time + m_Seed;
            float flicker = 1f
                + 0.10f * MathUtil.ValueNoise(t * 7.3f, 0.5f)
                + 0.05f * MathUtil.ValueNoise(t * 19.1f, 3.5f)
                - 0.35f * m_Gust * (0.5f + 0.5f * MathUtil.ValueNoise(t * 25f, 9f));
            // Ignition: a little burst, then settle.
            float ign = m_Ignite;
            float pop = ign < 1f && m_Target > 0.5f ? Mathf.Sin(ign * Mathf.PI) * 0.6f : 0f;
            Intensity = Mathf.Max(0f, (MathUtil.EaseOutCubic(ign) + pop) * flicker * Brightness);

            bool visible = Intensity > 0.01f;
            if (m_Flame != null)
            {
                m_Flame.enabled = visible;
                m_Halo.enabled = visible;
                m_FlameMat.SetFloat("_Intensity", Intensity);
                m_FlameMat.SetVector("_Wind", new Vector4(m_Gust * 0.6f * Mathf.Sin(t * 3f), 0, m_Gust * 0.4f, 0));
                float flameScale = Mathf.Lerp(0.2f, 1f, MathUtil.EaseOutBack(ign)) * (1f - m_Gust * 0.4f);
                m_FlameRoot.localScale = Vector3.one * Mathf.Max(0.01f, flameScale);
                m_HaloMat.SetColor("_Color", LightColor * (0.55f * Intensity));
                m_WickMat.SetColor("_Emission", LightColor * (0.8f * Intensity));
            }
        }

        void OnDestroy()
        {
            ObjectUtil.SafeDestroy(m_FlameMat);
            ObjectUtil.SafeDestroy(m_HaloMat);
            ObjectUtil.SafeDestroy(m_WaxMat);
            ObjectUtil.SafeDestroy(m_WickMat);
        }
    }
}
