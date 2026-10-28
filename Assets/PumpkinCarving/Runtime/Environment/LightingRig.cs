using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PumpkinCarving
{
    /// <summary>One complete lighting mood. The rig blends between moods over time.</summary>
    [System.Serializable]
    public struct LightingMood
    {
        public Color sky, equator, ground;     // hemispheric ambient (linear)
        public Color sunColor;                 // main directional light
        public float sunIntensity;
        public Vector3 sunEuler;
        public float exposure;
        public float saturation;
        public Color fogColor;
        public float fogDensity;
        public float fogHeightFalloff;
        public float night;                    // 0 = day, 1 = full night (for effects)

        public static LightingMood Lerp(in LightingMood a, in LightingMood b, float t)
        {
            return new LightingMood
            {
                sky = Color.Lerp(a.sky, b.sky, t),
                equator = Color.Lerp(a.equator, b.equator, t),
                ground = Color.Lerp(a.ground, b.ground, t),
                sunColor = Color.Lerp(a.sunColor, b.sunColor, t),
                sunIntensity = Mathf.Lerp(a.sunIntensity, b.sunIntensity, t),
                sunEuler = Quaternion.Slerp(Quaternion.Euler(a.sunEuler), Quaternion.Euler(b.sunEuler), t).eulerAngles,
                exposure = Mathf.Lerp(a.exposure, b.exposure, t),
                saturation = Mathf.Lerp(a.saturation, b.saturation, t),
                fogColor = Color.Lerp(a.fogColor, b.fogColor, t),
                fogDensity = Mathf.Lerp(a.fogDensity, b.fogDensity, t),
                fogHeightFalloff = Mathf.Lerp(a.fogHeightFalloff, b.fogHeightFalloff, t),
                night = Mathf.Lerp(a.night, b.night, t),
            };
        }

        /// <summary>Neutral indoor light that matches typical passthrough brightness.</summary>
        public static LightingMood Room => new LightingMood
        {
            sky = new Color(0.62f, 0.64f, 0.68f),
            equator = new Color(0.46f, 0.44f, 0.42f),
            ground = new Color(0.24f, 0.21f, 0.18f),
            sunColor = new Color(1f, 0.95f, 0.88f),
            sunIntensity = 1.35f,
            sunEuler = new Vector3(58f, -35f, 0f),
            exposure = 0.95f,
            saturation = 1.0f,
            fogColor = new Color(0.5f, 0.5f, 0.5f),
            fogDensity = 0f,
            fogHeightFalloff = 1f,
            night = 0f,
        };

        /// <summary>Passthrough relit for Halloween night: cool, dim, candle-led.</summary>
        public static LightingMood RoomNight => new LightingMood
        {
            sky = new Color(0.07f, 0.08f, 0.16f),
            equator = new Color(0.05f, 0.045f, 0.09f),
            ground = new Color(0.03f, 0.022f, 0.03f),
            sunColor = new Color(0.55f, 0.65f, 1f),
            sunIntensity = 0.22f,
            sunEuler = new Vector3(52f, -40f, 0f),
            exposure = 1.05f,
            saturation = 1.0f,
            fogColor = new Color(0.04f, 0.045f, 0.08f),
            fogDensity = 0f,
            fogHeightFalloff = 1f,
            night = 1f,
        };

        /// <summary>Immersive moonlit pumpkin patch.</summary>
        public static LightingMood Hollow => new LightingMood
        {
            sky = new Color(0.10f, 0.12f, 0.24f),
            equator = new Color(0.07f, 0.065f, 0.13f),
            ground = new Color(0.025f, 0.025f, 0.03f),
            sunColor = new Color(0.62f, 0.72f, 1f),
            sunIntensity = 0.55f,
            // Moonlight comes from the moon you can see in the sky.
            sunEuler = Quaternion.LookRotation(-SpookyHollow.MoonDirection).eulerAngles,
            exposure = 1.1f,
            saturation = 1.0f,
            fogColor = new Color(0.075f, 0.075f, 0.14f),
            fogDensity = 0.045f,
            fogHeightFalloff = 0.35f,
            night = 1f,
        };
    }

    /// <summary>
    /// Owns the main light and all shader globals shared by the custom shaders.
    /// Also collects lit pumpkins for the jack-o'-lantern projection and point glows.
    /// </summary>
    [ExecuteAlways]
    public sealed class LightingRig : MonoBehaviour
    {
        public static LightingRig Instance { get; private set; }

        public Light Sun { get; private set; }
        public LightingMood Current { get; private set; }
        public float RevealRadius { get; set; } = -1f;
        public Vector3 RevealCenter { get; set; }
        public Color RevealColor { get; set; } = new Color(1f, 0.45f, 0.08f);
        public float JackRange { get; set; } = 3.5f;
        public float JackBoost { get; set; } = 1f;

        LightingMood m_From, m_To;
        float m_T = 1f, m_Duration = 1f;

        /// <summary>Extra point glows registered this frame (floating candles etc.).</summary>
        readonly List<(Vector3 pos, float range, Color color)> m_Points = new List<(Vector3, float, Color)>();
        readonly Vector4[] m_PointPos = new Vector4[8];
        readonly Vector4[] m_PointCol = new Vector4[8];
        readonly Vector4[] m_JackCandle = new Vector4[4];
        readonly Vector4[] m_JackColor = new Vector4[4];
        readonly Vector4[] m_JackShape = new Vector4[4];
        readonly Matrix4x4[] m_JackW2L = new Matrix4x4[4];

        static readonly int k_AmbSky = Shader.PropertyToID("_PC_AmbientSky");
        static readonly int k_AmbEq = Shader.PropertyToID("_PC_AmbientEquator");
        static readonly int k_AmbGround = Shader.PropertyToID("_PC_AmbientGround");
        static readonly int k_Tone = Shader.PropertyToID("_PC_ToneParams");
        static readonly int k_FogColor = Shader.PropertyToID("_PC_FogColor");
        static readonly int k_FogParams = Shader.PropertyToID("_PC_FogParams");
        static readonly int k_Reveal = Shader.PropertyToID("_PC_Reveal");
        static readonly int k_RevealColor = Shader.PropertyToID("_PC_RevealColor");
        static readonly int k_PointPos = Shader.PropertyToID("_PC_PointPos");
        static readonly int k_PointColor = Shader.PropertyToID("_PC_PointColor");
        static readonly int k_PointCount = Shader.PropertyToID("_PC_PointCount");
        static readonly int k_JackCount = Shader.PropertyToID("_PC_JackCount");
        static readonly int k_JackCandle = Shader.PropertyToID("_PC_JackCandle");
        static readonly int k_JackColor = Shader.PropertyToID("_PC_JackColor");
        static readonly int k_JackShape = Shader.PropertyToID("_PC_JackShape");
        static readonly int k_JackW2L = Shader.PropertyToID("_PC_JackWorldToLocal");
        static readonly int[] k_JackMask =
        {
            Shader.PropertyToID("_PC_JackMask0"), Shader.PropertyToID("_PC_JackMask1"),
            Shader.PropertyToID("_PC_JackMask2"), Shader.PropertyToID("_PC_JackMask3"),
        };

        /// <summary>Optional override: which pumpkins project light (defaults to all lit pumpkins, nearest first).</summary>
        public Transform JackFocus { get; set; }

        public static LightingRig Create(Transform parent)
        {
            var go = new GameObject("LightingRig");
            go.transform.SetParent(parent, false);
            return go.AddComponent<LightingRig>();
        }

        void OnEnable()
        {
            Instance = this;
            EnsureSun();
            if (m_T >= 1f) SetMood(LightingMood.Room, 0f);
            ApplyGlobals(0f);
        }

        void EnsureSun()
        {
            if (Sun != null) return;
            var go = new GameObject("MainLight");
            go.transform.SetParent(transform, false);
            Sun = go.AddComponent<Light>();
            Sun.type = LightType.Directional;
            Sun.shadows = LightShadows.Soft;
            Sun.shadowStrength = 0.85f;
            Sun.shadowBias = 0.02f;
            Sun.shadowNormalBias = 0.25f;
            RenderSettings.sun = Sun;
        }

        public void SetMood(in LightingMood mood, float duration)
        {
            if (duration <= 0f)
            {
                m_From = mood;
                m_To = mood;
                m_T = 1f;
                Current = mood;
            }
            else
            {
                m_From = Current;
                m_To = mood;
                m_T = 0f;
                m_Duration = duration;
            }
            ApplyMood();
        }

        public void AddPointGlow(Vector3 pos, float range, Color color)
        {
            if (m_Points.Count < 8) m_Points.Add((pos, range, color));
        }

        void LateUpdate()
        {
            float dt = Application.isPlaying ? Time.deltaTime : 0.016f;
            if (m_T < 1f)
            {
                m_T = Mathf.Min(1f, m_T + dt / Mathf.Max(0.01f, m_Duration));
                Current = LightingMood.Lerp(m_From, m_To, MathUtil.EaseInOutCubic(m_T));
                ApplyMood();
            }
            ApplyGlobals(Application.isPlaying ? Time.time : (float)Time.realtimeSinceStartupAsDouble);
            m_Points.Clear();
        }

        void ApplyMood()
        {
            EnsureSun();
            var m = Current;
            Sun.color = m.sunColor;
            Sun.intensity = m.sunIntensity;
            Sun.transform.rotation = Quaternion.Euler(m.sunEuler);
        }

        /// <summary>Uploads every global. Public so edit-mode tools can call it before rendering.</summary>
        public void ApplyGlobals(float time)
        {
            var m = Current;
            Shader.SetGlobalColor(k_AmbSky, m.sky);
            Shader.SetGlobalColor(k_AmbEq, m.equator);
            Shader.SetGlobalColor(k_AmbGround, m.ground);
            Shader.SetGlobalVector(k_Tone, new Vector4(m.exposure, m.saturation, m.night, time));
            Shader.SetGlobalVector(k_FogColor, new Vector4(m.fogColor.r, m.fogColor.g, m.fogColor.b, m.fogDensity));
            Shader.SetGlobalVector(k_FogParams, new Vector4(m.fogHeightFalloff, 0f, 1.5f, m.fogDensity > 0.0001f ? 1f : 0f));
            Shader.SetGlobalVector(k_Reveal, new Vector4(RevealCenter.x, RevealCenter.y, RevealCenter.z, RevealRadius));
            Shader.SetGlobalColor(k_RevealColor, RevealColor);

            int pc = Mathf.Min(m_Points.Count, 8);
            for (int i = 0; i < 8; i++)
            {
                if (i < pc)
                {
                    var p = m_Points[i];
                    m_PointPos[i] = new Vector4(p.pos.x, p.pos.y, p.pos.z, p.range);
                    m_PointCol[i] = p.color;
                }
                else
                {
                    m_PointPos[i] = Vector4.zero;
                    m_PointCol[i] = Vector4.zero;
                }
            }
            Shader.SetGlobalVectorArray(k_PointPos, m_PointPos);
            Shader.SetGlobalVectorArray(k_PointColor, m_PointCol);
            Shader.SetGlobalFloat(k_PointCount, pc);

            UploadJacks();
        }

        static readonly List<Pumpkin> s_Lit = new List<Pumpkin>();

        void UploadJacks()
        {
            s_Lit.Clear();
            foreach (var p in Pumpkin.All)
                if (p != null && p.isActiveAndEnabled && p.Candle != null && p.Candle.Intensity > 0.01f && p.IsCarvable)
                    s_Lit.Add(p);
            Vector3 focus = JackFocus != null ? JackFocus.position : (Camera.main != null ? Camera.main.transform.position : Vector3.zero);
            s_Lit.Sort((a, b) => (a.transform.position - focus).sqrMagnitude.CompareTo((b.transform.position - focus).sqrMagnitude));

            int n = Mathf.Min(4, s_Lit.Count);
            for (int i = 0; i < 4; i++)
            {
                if (i < n)
                {
                    var p = s_Lit[i];
                    var f = p.FlameWorldPosition;
                    m_JackCandle[i] = new Vector4(f.x, f.y, f.z, p.Candle.Intensity * JackBoost);
                    var c = p.Candle.LightColor;
                    m_JackColor[i] = new Vector4(c.r, c.g, c.b, JackRange);
                    m_JackShape[i] = p.Shape.ShaderShape;
                    m_JackW2L[i] = p.transform.worldToLocalMatrix;
                    Shader.SetGlobalTexture(k_JackMask[i], p.CurrentMask);
                }
                else
                {
                    m_JackCandle[i] = Vector4.zero;
                    m_JackColor[i] = Vector4.zero;
                    m_JackShape[i] = Vector4.one;
                    m_JackW2L[i] = Matrix4x4.identity;
                    Shader.SetGlobalTexture(k_JackMask[i], Texture2D.blackTexture);
                }
            }
            Shader.SetGlobalFloat(k_JackCount, n);
            Shader.SetGlobalVectorArray(k_JackCandle, m_JackCandle);
            Shader.SetGlobalVectorArray(k_JackColor, m_JackColor);
            Shader.SetGlobalVectorArray(k_JackShape, m_JackShape);
            Shader.SetGlobalMatrixArray(k_JackW2L, m_JackW2L);
        }

        void OnDisable()
        {
            if (Instance == this) Instance = null;
        }
    }
}
