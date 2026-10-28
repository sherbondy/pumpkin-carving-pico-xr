using System;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>
    /// Tunable description of a pumpkin. All lengths are in meters.
    /// </summary>
    [Serializable]
    public struct PumpkinParams
    {
        public float radius;            // equatorial radius at a lobe crest
        public float heightRatio;       // Ry / radius (pumpkins are squat)
        public int ribs;                // number of lobes
        public float ribDepth;          // groove depth as a fraction of the radius
        public float ribRoundness;      // exponent on the lobe bulge (lower = fatter lobes)
        public float lobeJitter;        // per-lobe size variation
        public float topDimple;         // how far the stem cavity sinks (m)
        public float topDimpleWidth;    // angular width of the stem cavity (rad)
        public float bottomDimple;
        public float bottomDimpleWidth;
        public float shoulder;          // widens the upper half
        public float irregularity;      // low-frequency lumpiness
        public float wallThickness;     // flesh wall thickness (m)
        public float stemLength;
        public float stemRadius;
        public int seed;

        public static PumpkinParams Hero(int seed = 7) => new PumpkinParams
        {
            radius = 0.145f,
            heightRatio = 0.80f,
            ribs = 10,
            ribDepth = 0.075f,
            ribRoundness = 0.55f,
            lobeJitter = 0.06f,
            topDimple = 0.034f,
            topDimpleWidth = 0.40f,
            bottomDimple = 0.016f,
            bottomDimpleWidth = 0.42f,
            shoulder = 0.04f,
            irregularity = 0.028f,
            wallThickness = 0.022f,
            stemLength = 0.065f,
            stemRadius = 0.014f,
            seed = seed,
        };

        /// <summary>Random variety for the pumpkin patch and gallery.</summary>
        public static PumpkinParams Variety(int seed, float size)
        {
            var p = Hero(seed);
            p.radius = size;
            p.heightRatio = MathUtil.Range(seed * 3 + 1, 0.68f, 0.95f);
            p.ribs = 8 + Mathf.FloorToInt(MathUtil.Hash01(seed * 5 + 2) * 6f);
            p.ribDepth = MathUtil.Range(seed * 7 + 3, 0.05f, 0.11f);
            p.ribRoundness = MathUtil.Range(seed * 11 + 4, 0.45f, 0.75f);
            p.topDimple = size * MathUtil.Range(seed * 13 + 5, 0.18f, 0.26f);
            p.bottomDimple = size * 0.1f;
            p.shoulder = MathUtil.Range(seed * 17 + 6, 0.0f, 0.07f);
            p.irregularity = MathUtil.Range(seed * 19 + 7, 0.02f, 0.06f);
            p.wallThickness = size * 0.15f;
            p.stemLength = size * MathUtil.Range(seed * 23 + 8, 0.3f, 0.6f);
            p.stemRadius = size * 0.1f;
            return p;
        }
    }

    /// <summary>
    /// Analytic pumpkin surface. The shell is parametrised by (u,v) in [0,1]^2:
    /// u = azimuth / 2π, v = polar angle / π (v = 0 at the stem).
    /// The same parametrisation is used for the mesh UVs, the carve mask, the brush
    /// metric, the chunk builder and the jack-o'-lantern light projection, so all of
    /// those agree with each other exactly.
    /// </summary>
    public sealed class PumpkinShape
    {
        public readonly PumpkinParams Params;
        readonly float[] m_LobeAmp;
        readonly float m_P1, m_P2, m_P3, m_W1, m_W2;

        public float Rxz => Params.radius;
        public float Ry => Params.radius * Params.heightRatio;
        public float Thickness => Params.wallThickness;

        /// <summary>Meridian radius used for the stencil wrap mapping (shared with shaders).</summary>
        public float MeridianRadius => Ry;

        public PumpkinShape(PumpkinParams p)
        {
            Params = p;
            int n = Mathf.Max(3, p.ribs);
            m_LobeAmp = new float[n];
            for (int i = 0; i < n; i++)
                m_LobeAmp[i] = MathUtil.Hash01(p.seed * 131 + i * 17);
            m_P1 = MathUtil.Hash01(p.seed * 7 + 1) * MathUtil.TwoPi;
            m_P2 = MathUtil.Hash01(p.seed * 7 + 2) * MathUtil.TwoPi;
            m_P3 = MathUtil.Hash01(p.seed * 7 + 3) * MathUtil.TwoPi;
            m_W1 = MathUtil.Hash01(p.seed * 7 + 4) * MathUtil.TwoPi;
            m_W2 = MathUtil.Hash01(p.seed * 7 + 5) * MathUtil.TwoPi;
        }

        /// <summary>Lobe coordinate: integer part = lobe index, fraction = position across the lobe.</summary>
        float LobeCoord(float phi)
        {
            int n = m_LobeAmp.Length;
            // Periodic warp so lobes have slightly different widths but still wrap seamlessly.
            return phi / MathUtil.TwoPi * n
                   + 0.18f * Mathf.Sin(phi * 2f + m_W1)
                   + 0.09f * Mathf.Sin(phi * 3f + m_W2);
        }

        /// <summary>0 on a lobe crest, 1 at the bottom of a groove.</summary>
        public float Groove(float u)
        {
            float lc = LobeCoord(u * MathUtil.TwoPi);
            float t = lc - Mathf.Floor(lc);
            float s = 2f * t - 1f;
            float bulge = Mathf.Pow(Mathf.Sqrt(Mathf.Max(0f, 1f - s * s)), Params.ribRoundness);
            return 1f - bulge;
        }

        /// <summary>
        /// How far (local meters) the surface at (u,v) sits below the envelope over the lobe crests:
        /// 0 on a crest, the groove's depth at the bottom of a groove.
        /// </summary>
        public float RibDip(float u, float v)
        {
            float phi = u * MathUtil.TwoPi;
            float theta = Mathf.Clamp01(v) * Mathf.PI;
            float st = Mathf.Sin(theta), ct = Mathf.Cos(theta);
            float m = RadialFactor(phi, st, ct), hull = RadialFactor(phi, st, ct, true);
            var e = new Vector2(Rxz * st, Ry * ct);
            return Mathf.Max(0f, e.magnitude * (hull - m));
        }

        float RadialFactor(float phi, float st, float ct, bool crestEnvelope = false)
        {
            int n = m_LobeAmp.Length;
            float lc = LobeCoord(phi);
            float fl = Mathf.Floor(lc);
            float t = lc - fl;
            int idx = (((int)fl % n) + n) % n;
            float s = crestEnvelope ? 0f : 2f * t - 1f;
            float bulge = Mathf.Pow(Mathf.Sqrt(Mathf.Max(0f, 1f - s * s)), Params.ribRoundness);

            float poleFade = Mathf.Lerp(0.55f, 1f, MathUtil.Smooth01(st / 0.55f));
            float rib = 1f - Params.ribDepth * (1f - bulge) * poleFade;
            float lobeScale = 1f + Params.lobeJitter * (m_LobeAmp[idx] - 0.5f) * bulge;
            float shoulder = 1f + Params.shoulder * ct * st;
            float irr = 1f + Params.irregularity * (0.6f * Mathf.Sin(phi + m_P1) * st
                                                   + 0.4f * Mathf.Sin(2f * phi + m_P2) * st * st
                                                   + 0.35f * Mathf.Sin(3f * phi + m_P3) * st * ct);
            return rib * lobeScale * shoulder * irr;
        }

        float Dimple(float theta)
        {
            float top = Params.topDimple * Mathf.Exp(-Sq(theta / Params.topDimpleWidth));
            float bottom = Params.bottomDimple * Mathf.Exp(-Sq((Mathf.PI - theta) / Params.bottomDimpleWidth));
            return top - bottom;
        }

        static float Sq(float x) => x * x;

        /// <summary>Local-space point on the shell. depth &gt; 0 moves radially inwards (towards the centre).</summary>
        public Vector3 Evaluate(float u, float v, float depth = 0f)
        {
            float phi = u * MathUtil.TwoPi;
            float theta = Mathf.Clamp01(v) * Mathf.PI;
            float st = Mathf.Sin(theta), ct = Mathf.Cos(theta);
            float m = RadialFactor(phi, st, ct);
            var p = new Vector3(Rxz * st * Mathf.Cos(phi) * m,
                                Ry * ct * m - Dimple(theta),
                                Rxz * st * Mathf.Sin(phi) * m);
            if (depth != 0f)
            {
                float len = p.magnitude;
                if (len > 1e-6f)
                    p *= Mathf.Max(0f, len - depth) / len;
            }
            return p;
        }

        /// <summary>Partial derivatives of the outer surface w.r.t. u and v (central differences).</summary>
        public void Derivatives(float u, float v, out Vector3 dPdu, out Vector3 dPdv, float depth = 0f)
        {
            const float e = 1e-3f;
            dPdu = (Evaluate(u + e, v, depth) - Evaluate(u - e, v, depth)) / (2f * e);
            float v0 = Mathf.Max(0f, v - e), v1 = Mathf.Min(1f, v + e);
            dPdv = (Evaluate(u, v1, depth) - Evaluate(u, v0, depth)) / Mathf.Max(1e-6f, v1 - v0);
        }

        /// <summary>Outward unit normal of the outer surface.</summary>
        public Vector3 Normal(float u, float v)
        {
            if (v <= 1e-4f) return Vector3.up;
            if (v >= 1f - 1e-4f) return Vector3.down;
            Derivatives(u, v, out var du, out var dv);
            var n = Vector3.Cross(du, dv);
            float len = n.magnitude;
            if (len < 1e-9f)
                return Evaluate(u, v).normalized;
            return n / len;
        }

        /// <summary>
        /// Meters of surface per unit u and per unit v at (u,v). Used to keep brushes round on the
        /// actual surface even though the UV map stretches towards the poles.
        /// </summary>
        public Vector2 Metric(float u, float v)
        {
            Derivatives(u, Mathf.Clamp(v, 0.01f, 0.99f), out var du, out var dv);
            return new Vector2(Mathf.Max(du.magnitude, 1e-4f), Mathf.Max(dv.magnitude, 1e-4f));
        }

        /// <summary>
        /// Approximate inverse mapping from a local-space direction to (u,v). Exact for the
        /// underlying ellipsoid; ribs and dimples scale radially so the error stays small.
        /// </summary>
        public Vector2 UVFromLocal(Vector3 p)
        {
            Vector2 target = EllipsoidUV(p);
            Vector2 uv = target;
            // Two fixed-point corrections account for the dimples/ribs moving points off the ellipsoid ray.
            for (int i = 0; i < 2; i++)
            {
                Vector2 got = EllipsoidUV(Evaluate(uv.x, uv.y));
                uv.x += MathUtil.WrapDelta(target.x - got.x);
                uv.y = Mathf.Clamp01(uv.y + (target.y - got.y));
            }
            uv.x -= Mathf.Floor(uv.x);
            return uv;
        }

        Vector2 EllipsoidUV(Vector3 p)
        {
            float ex = p.x / Rxz, ey = p.y / Ry, ez = p.z / Rxz;
            float phi = Mathf.Atan2(ez, ex);
            if (phi < 0f) phi += MathUtil.TwoPi;
            float r = Mathf.Sqrt(ex * ex + ez * ez);
            float theta = Mathf.Atan2(r, ey);
            return new Vector2(phi / MathUtil.TwoPi, theta / Mathf.PI);
        }

        /// <summary>
        /// Signed distance-like value: positive outside the outer surface, negative inside.
        /// Measured radially, which is all the direct-touch carving needs.
        /// </summary>
        public float RadialDepth(Vector3 local, out Vector2 uv)
        {
            uv = UVFromLocal(local);
            var surface = Evaluate(uv.x, uv.y);
            return local.magnitude - surface.magnitude;
        }

        /// <summary>Lowest point of the shell (for resting the pumpkin on surfaces).</summary>
        public float BottomY()
        {
            float min = float.MaxValue;
            for (int j = 60; j <= 100; j++)
            for (int i = 0; i < 64; i++)
                min = Mathf.Min(min, Evaluate(i / 64f, j / 100f).y);
            return min;
        }

        public Vector3 StemBase => Evaluate(0f, 0f);

        // ---- Stencil wrap mapping (must match DesignToUV in PumpkinCommon.hlsl) ----

        /// <summary>
        /// Wraps a design-space point (meters on the surface, origin at <paramref name="centerUV"/>,
        /// +y towards the stem) onto the shell like a paper stencil: arc length is preserved
        /// horizontally per latitude and along the meridian.
        /// </summary>
        public Vector2 DesignToUV(Vector2 design, Vector2 centerUV)
        {
            float thetaC = centerUV.y * Mathf.PI;
            float theta = Mathf.Clamp(thetaC - design.y / MeridianRadius, 0.02f, Mathf.PI - 0.02f);
            float st = Mathf.Max(Mathf.Sin(theta), 0.05f);
            float phi = centerUV.x * MathUtil.TwoPi + design.x / (Rxz * st);
            return new Vector2(phi / MathUtil.TwoPi, theta / Mathf.PI);
        }

        public Vector2 UVToDesign(Vector2 uv, Vector2 centerUV)
        {
            float theta = uv.y * Mathf.PI;
            float thetaC = centerUV.y * Mathf.PI;
            float st = Mathf.Max(Mathf.Sin(theta), 0.05f);
            float du = MathUtil.WrapDelta(uv.x - centerUV.x);
            return new Vector2(du * MathUtil.TwoPi * Rxz * st, (thetaC - theta) * MeridianRadius);
        }

        /// <summary>Shader constants describing the analytic shape.</summary>
        public Vector4 ShaderShape => new Vector4(Rxz, Ry, Thickness, MeridianRadius);
    }
}
