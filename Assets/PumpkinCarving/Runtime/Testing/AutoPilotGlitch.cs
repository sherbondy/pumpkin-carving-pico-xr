using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace PumpkinCarving
{
    public sealed partial class AutoPilot
    {
        /// <summary>
        /// A finished hole looked at from several angles without further cutting (the review's
        /// "patches pop in and out" check): a photo on the skin, a marker outline, the inside gouged
        /// with the tool pushed well past its depth (as a hand does), a sawn-through circle beside it,
        /// then an orbit of close-ups. Compare the shots: nothing inside the openings should appear or
        /// vanish from one angle to the next beyond the walls' normal parallax.
        /// </summary>
        IEnumerator GlitchCheck()
        {
            var pk = m_App.Bench.Pumpkin;
            var center = m_App.FrontUV();
            CarvingController.LogStrokes = true;
            // The photo first (as in the recording), from the Stencils tab.
            var panel = m_App.Panel;
            panel.ShowTab(CarvingPanel.Tab.Stencils);
            yield return Wait(0.3f);
            panel.PastePhotoButton?.SimulateClick();
            for (float t = 0f; t < 10f && !panel.PhotoStripOpen; t += Time.unscaledDeltaTime) yield return null;
            yield return Wait(0.5f);
            center = m_App.FrontUV();

            m_App.SetFingertipTools(true, false);
            m_App.Panel.ShowTab(CarvingPanel.Tab.Carve);
            m_App.Input.Scripted = m_Pointer;
            m_Pointer.Active = true;
            m_Pointer.HasTip = true;
            m_Pointer.Select = false;
            m_Pointer.Grab = false;
            m_Pointer.Ray = new Ray(m_App.Head.transform.position + Vector3.up * 3f, Vector3.up);

            Vector2 UV(Vector2 design) => pk.Shape.DesignToUV(design, center);
            Vector3 At(Vector2 design, float depth) { var uv = UV(design); return pk.SurfacePoint(uv) - pk.SurfaceNormal(uv) * depth; }
            Vector3 Inward(Vector2 design) => -pk.SurfaceNormal(UV(design));
            Vector3 UpOn(Vector2 design) => Vector3.ProjectOnPlane(Vector3.up, pk.SurfaceNormal(UV(design))).normalized;

            IEnumerator Trace(List<Vector2> path, float seconds, float depth, float slant = 0f)
            {
                Vector3 Axis(Vector2 d) => slant == 0f ? Inward(d) : (Quaternion.AngleAxis(slant, UpOn(d)) * Inward(d)).normalized;
                var dir0 = Axis(path[0]);
                for (float t = 0f; t < 0.25f; t += Time.deltaTime)
                {
                    m_Pointer.Tip = At(path[0], 0f) + dir0 * Mathf.Lerp(-0.02f, depth, t / 0.25f);
                    m_Pointer.TipForward = dir0;
                    m_Pointer.TipUp = UpOn(path[0]);
                    yield return null;
                }
                for (float t = 0f; t < seconds; t += Time.deltaTime)
                {
                    float k = Mathf.Clamp01(t / seconds) * (path.Count - 1);
                    int i = Mathf.Min((int)k, path.Count - 2);
                    var d = Vector2.Lerp(path[i], path[i + 1], k - i);
                    var dir = Axis(d);
                    // A hand isn't steady: the depth wanders by a few millimetres.
                    float wander = Mathf.Sin(t * 5.3f) * 0.004f;
                    m_Pointer.Tip = At(d, 0f) + dir * (depth + wander);
                    m_Pointer.TipForward = dir;
                    m_Pointer.TipUp = UpOn(d);
                    yield return null;
                }
                var dirN = Axis(path[path.Count - 1]);
                for (float t = 0f; t < 0.2f; t += Time.deltaTime)
                {
                    m_Pointer.Tip = At(path[path.Count - 1], 0f) + dirN * Mathf.Lerp(depth, -0.04f, t / 0.2f);
                    yield return null;
                }
                m_Pointer.Tip = At(path[path.Count - 1], -0.08f);
                yield return Wait(0.3f);
            }

            var frontPose = Front(0.5f, 0.12f);
            Pose(frontPose);
            yield return Wait(0.4f);

            // A turtle-ish outline: an oval body with a head.
            var outline = new List<Vector2>();
            for (int i = 0; i <= 72; i++)
            {
                float a = i / 72f * MathUtil.TwoPi;
                var p = new Vector2(Mathf.Cos(a) * 0.034f, Mathf.Sin(a) * 0.02f);
                if (Mathf.Cos(a) > 0.85f) p.x += 0.012f * (Mathf.Cos(a) - 0.85f) / 0.15f;
                outline.Add(p + new Vector2(0.01f, 0.0f));
            }
            m_App.Carving.SelectTool(CarveTool.Marker);
            yield return Trace(outline, 1.6f, 0.0006f);
            yield return Wait(1.0f);

            // The gouge, pushed 2 cm in (well past Deep), raster over the inside, slanted 25°.
            m_App.Carving.SelectTool(CarveTool.Gouge);
            m_App.Carving.GougeDepth = 0.82f;
            var zig = new List<Vector2>();
            for (int i = 0; i <= 8; i++)
            {
                float y = -0.016f + i * 0.004f;
                zig.Add(new Vector2(i % 2 == 0 ? -0.025f : 0.05f, y));
                zig.Add(new Vector2(i % 2 == 0 ? 0.05f : -0.025f, y));
            }
            yield return Trace(zig, 6f, 0.02f, 25f);

            // A knife circle beside it, sawn right through and popped out.
            m_App.Carving.SelectTool(CarveTool.Knife);
            var ring = new List<Vector2>();
            for (int i = 0; i <= 80; i++)
            {
                float a = i / 80f * MathUtil.TwoPi;
                ring.Add(new Vector2(-0.05f, 0.045f) + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 0.016f);
            }
            yield return Trace(ring, 5f, 0.034f);
            yield return Wait(2.0f);

            // The orbit: same openings, no more cutting.
            m_Pointer.HasTip = false;
            m_App.Input.Scripted = null;
            var focus = At(new Vector2(0f, 0.015f), 0f);
            var n = -Inward(new Vector2(0f, 0.015f));
            var side = Vector3.Cross(Vector3.up, n).normalized;
            float[] yaws = { -50f, -30f, -12f, 0f, 12f, 30f, 50f };
            for (int i = 0; i < yaws.Length; i++)
            {
                var dir = Quaternion.AngleAxis(yaws[i], Vector3.up) * n;
                ShotPose($"glitch_{i:00}", focus + dir * 0.2f + Vector3.up * 0.05f, focus, 38f);
                yield return Wait(0.2f);
                yield return Shot($"glitch_{i:00}_yaw{yaws[i]:+0;-0;0}");
            }
            for (int i = 0; i < 3; i++)
            {
                float el = new[] { -25f, 20f, 45f }[i];
                var dir = Quaternion.AngleAxis(el, side) * n;
                ShotPose($"glitch_el{i}", focus + dir * 0.2f, focus, 38f);
                yield return Wait(0.2f);
                yield return Shot($"glitch_el{el:+0;-0;0}");
            }
            m_ShotFov = 60f;
            CarvingController.LogStrokes = false;
        }
    }
}
