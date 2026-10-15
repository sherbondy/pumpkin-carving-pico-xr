using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>Generates the pumpkin's render meshes from its analytic shape.</summary>
    public static class PumpkinMeshBuilder
    {
        /// <summary>
        /// Outer (or inner) shell. UV0 = shell parametrisation, UV1 = surface metric (m per unit u/v),
        /// colour r = groove factor.
        /// </summary>
        public static Mesh BuildShell(PumpkinShape shape, int segU, int segV, bool inner)
        {
            float depth = inner ? shape.Thickness : 0f;
            return ProcMesh.Parametric(inner ? "PumpkinInner" : "PumpkinOuter",
                (u, v) => shape.Evaluate(u, v, depth),
                segU, segV, wrapU: true, flip: inner,
                color: (u, v) => new Color(shape.Groove(u), 0f, 0f, 1f),
                uv2: (u, v) => shape.Metric(u, v));
        }

        /// <summary>
        /// Curved, ridged, slightly twisted stem with a woody flare and a dried cut cap.
        /// Colour: r = cap mask, g = position along stem, b = radial position on the cap.
        /// </summary>
        public static Mesh BuildStem(PumpkinShape shape)
        {
            var p = shape.Params;
            int seed = p.seed;
            Vector3 basePos = shape.StemBase;
            float len = p.stemLength;
            float r0 = p.stemRadius;
            float bendAngle = MathUtil.Hash01(seed * 37 + 1) * MathUtil.TwoPi;
            var bendDir = new Vector3(Mathf.Cos(bendAngle), 0f, Mathf.Sin(bendAngle));
            float bend = len * MathUtil.Range(seed * 37 + 2, 0.2f, 0.5f);
            float twist = MathUtil.Range(seed * 37 + 3, 0.5f, 1.5f);
            int ridges = 5 + Mathf.FloorToInt(MathUtil.Hash01(seed * 37 + 4) * 3f);
            float tilt = MathUtil.Range(seed * 37 + 5, -0.12f, 0.12f);
            const float capStart = 0.88f;

            Vector3 Center(float t) => basePos + new Vector3(0f, -0.012f + len * t, 0f) + bendDir * (bend * t * t) +
                                       new Vector3(tilt, 0, 0) * (len * t * 0.3f);

            float Radius(float t)
            {
                float flare = 1f + 1.25f * Mathf.Exp(-t * 9f);
                return r0 * flare * (1f - 0.22f * t);
            }

            Vector3 Surface(float u, float v)
            {
                float t = Mathf.Min(v / capStart, 1f);
                float capT = v > capStart ? (v - capStart) / (1f - capStart) : 0f;
                Vector3 c = Center(t);
                Vector3 fwd = (Center(Mathf.Min(1f, t + 0.01f)) - Center(Mathf.Max(0f, t - 0.01f))).normalized;
                Vector3 side = Vector3.Cross(fwd, Vector3.forward);
                if (side.sqrMagnitude < 1e-6f) side = Vector3.Cross(fwd, Vector3.right);
                side.Normalize();
                Vector3 side2 = Vector3.Cross(fwd, side);
                float a = u * MathUtil.TwoPi + twist * t;
                float ridge = 1f + 0.15f * Mathf.Cos(ridges * a) - 0.05f * Mathf.Cos(2f * ridges * a + 1f);
                // Ridges splay out into the flare where the stem grips the pumpkin.
                ridge = Mathf.Lerp(ridge, 1f + 0.28f * Mathf.Cos(ridges * a), Mathf.Exp(-t * 7f));
                float r = Radius(t) * ridge * (1f - capT);
                // Slightly domed, fibrous cap.
                Vector3 capLift = fwd * (r0 * 0.12f * (1f - capT * capT));
                return c + (side * Mathf.Cos(a) + side2 * Mathf.Sin(a)) * r + (v > capStart ? capLift * capT : Vector3.zero);
            }

            return ProcMesh.Parametric("PumpkinStem", Surface, 40, 30, wrapU: true, flip: false,
                color: (u, v) =>
                {
                    float cap = v > capStart + 0.005f ? 1f : 0f;
                    float capT = v > capStart ? (v - capStart) / (1f - capStart) : 0f;
                    return new Color(cap, Mathf.Min(v / capStart, 1f), 1f - capT, 1f);
                });
        }
    }
}
