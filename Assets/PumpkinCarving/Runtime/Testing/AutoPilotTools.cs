using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace PumpkinCarving
{
    public sealed partial class AutoPilot
    {
        /// <summary>
        /// The hand tools end to end with a scripted fingertip and a scripted grabbing hand (Editor):
        /// marker regions, the sawing knife following a drawn line at a slant, a gouge kept inside its
        /// region, an angled drill, an upside-down stamp, then the floating tools: picking one off the
        /// rack and placing another by its head (its region glows).
        /// </summary>
        IEnumerator ToolsCheck()
        {
            var pk = m_App.Bench.Pumpkin;
            var center = m_App.FrontUV();
            CarvingController.LogStrokes = true;
            if (m_Spec.CaptureDir != null) PumpkinCarver.DebugDumpDir = m_Spec.CaptureDir;
            m_App.SetFingertipTools(true, false);
            m_App.Panel.ShowTab(CarvingPanel.Tab.Carve);
            m_App.Input.Scripted = m_Pointer;
            m_Pointer.Active = true;
            m_Pointer.HasTip = true;
            m_Pointer.Select = false;
            m_Pointer.Grab = false;
            m_Pointer.Ray = new Ray(m_App.Head.transform.position + Vector3.up * 3f, Vector3.up);

            Vector2 UV(Vector2 design) => pk.Shape.DesignToUV(design, center);
            // A world point at a design position, pushed into the skin by depth (m) along the inward normal.
            Vector3 At(Vector2 design, float depth) { var uv = UV(design); return pk.SurfacePoint(uv) - pk.SurfaceNormal(uv) * depth; }
            Vector3 Inward(Vector2 design) => -pk.SurfaceNormal(UV(design));
            Vector3 UpOn(Vector2 design)
            {
                var n = pk.SurfaceNormal(UV(design));
                return Vector3.ProjectOnPlane(Vector3.up, n).normalized;
            }

            IEnumerator Trace(List<Vector2> path, float seconds, float depth, System.Func<float, Vector3> extra = null, System.Func<Vector2, Vector3> axis = null)
            {
                // Approach from 2 cm out, trace, lift 3 cm out.
                var dir0 = axis != null ? axis(path[0]) : Inward(path[0]);
                for (float t = 0f; t < 0.25f; t += Time.deltaTime)
                {
                    // In along the tool's own axis, as a hand would push it.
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
                    var dir = axis != null ? axis(d) : Inward(d);
                    m_Pointer.Tip = At(d, 0f) + dir * depth + (extra != null ? extra(t) : Vector3.zero);
                    m_Pointer.TipForward = dir;
                    m_Pointer.TipUp = UpOn(d);
                    yield return null;
                }
                var dirN = axis != null ? axis(path[path.Count - 1]) : Inward(path[path.Count - 1]);
                for (float t = 0f; t < 0.2f; t += Time.deltaTime)
                {
                    m_Pointer.Tip = At(path[path.Count - 1], 0f) + dirN * Mathf.Lerp(depth, -0.03f, t / 0.2f);
                    yield return null;
                }
                m_Pointer.Tip = At(path[path.Count - 1], -0.08f);
                yield return Wait(0.3f);
            }

            List<Vector2> Circle(Vector2 c, float r, int n = 64)
            {
                var pts = new List<Vector2>();
                for (int i = 0; i <= n; i++)
                {
                    float a = i / (float)n * MathUtil.TwoPi;
                    pts.Add(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
                }
                return pts;
            }

            var frontPose = Front(0.5f, 0.12f);
            Pose(frontPose);
            yield return Wait(0.5f);

            // 1. Marker: a circle (to saw out) and a star-ish blob (to gouge inside).
            m_App.Carving.SelectTool(CarveTool.Marker);
            var ring = Circle(new Vector2(-0.045f, 0.02f), 0.026f);
            yield return Trace(ring, 1.4f, 0.0006f);
            var blob = new List<Vector2>();
            for (int i = 0; i <= 60; i++)
            {
                float a = i / 60f * MathUtil.TwoPi;
                float r = 0.022f + 0.007f * Mathf.Sin(a * 5f);
                blob.Add(new Vector2(0.048f, 0.0f) + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
            }
            yield return Trace(blob, 1.4f, 0.0006f);
            yield return Wait(1.0f);
            Debug.Log($"[Tools] regions={m_App.Carving.Regions?.Count}");
            yield return Shot("tools_01_marker_regions");

            // 2. Knife: stab 4 mm off the line at a 25° slant, then saw round it (pumping in and out,
            // wobbling 4 mm either side): the cut should follow the drawn line and the disc pop out.
            m_App.Carving.SelectTool(CarveTool.Knife);
            var offRing = Circle(new Vector2(-0.045f, 0.02f), 0.026f + 0.004f, 96);
            // Held at one steady angle (20° off straight in), as a hand would.
            var ringCenter = new Vector2(-0.045f, 0.02f);
            var slantAxis = (Quaternion.AngleAxis(20f, UpOn(ringCenter)) * Inward(ringCenter)).normalized;
            Vector3 Slant(Vector2 d) => slantAxis;
            yield return Trace(offRing, 7.0f, 0.034f,
                t => Slant(new Vector2(-0.045f, 0.02f)) * (Mathf.Sin(t * MathUtil.TwoPi * 3.5f) * 0.007f)
                     + pk.transform.right * (Mathf.Sin(t * 2.3f) * 0.003f),
                Slant);
            yield return Wait(1.8f);
            yield return Shot("tools_02_knife_saw");
            var c2 = At(new Vector2(-0.045f, 0.02f), 0f);
            var n2 = -Inward(new Vector2(-0.045f, 0.02f));
            ShotPose("tools_02b", c2 + n2 * 0.16f + Vector3.Cross(Vector3.up, n2).normalized * 0.12f + Vector3.up * 0.04f, c2, 40f);
            yield return Wait(0.3f);
            yield return Shot("tools_02b_knife_slant");
            Pose(frontPose);

            // 3. Gouge: zig-zag over a box bigger than the blob; only the inside of the blob is scooped.
            m_App.Carving.SelectTool(CarveTool.Gouge);
            m_App.Carving.GougeDepth = 0.6f;
            var zig = new List<Vector2>();
            for (int i = 0; i <= 9; i++)
            {
                float y = -0.03f + i * 0.0066f;
                zig.Add(new Vector2(i % 2 == 0 ? 0.015f : 0.082f, y));
                zig.Add(new Vector2(i % 2 == 0 ? 0.082f : 0.015f, y));
            }
            yield return Trace(zig, 6f, 0.012f);
            yield return Wait(0.5f);
            yield return Shot("tools_03_gouge_region");

            // 4. Drill at 45° below the circle; 5. a heart stamp held upside down.
            m_App.Carving.SelectTool(CarveTool.Drill);
            var drillAt = new Vector2(-0.02f, -0.06f);
            var drillAxis = (Quaternion.AngleAxis(45f, UpOn(drillAt)) * Inward(drillAt)).normalized;
            var hole = new List<Vector2> { drillAt, drillAt };
            yield return Trace(hole, 1.8f, 0.04f, null, d => drillAxis);
            m_App.Carving.SelectTool(CarveTool.Stamp);
            m_App.Carving.SelectStamp(StampShape.Heart);
            var stampAt = new Vector2(0.05f, -0.065f);
            var press = new List<Vector2> { stampAt, stampAt };
            var flipped = Quaternion.AngleAxis(180f, Inward(stampAt)) * UpOn(stampAt);
            for (float t = 0f; t < 0.2f; t += Time.deltaTime)
            {
                m_Pointer.Tip = At(stampAt, Mathf.Lerp(-0.02f, 0f, t / 0.2f));
                m_Pointer.TipForward = Inward(stampAt);
                m_Pointer.TipUp = flipped;
                yield return null;
            }
            for (float t = 0f; t < 1.4f; t += Time.deltaTime)
            {
                m_Pointer.Tip = At(stampAt, Mathf.Lerp(0f, 0.035f, t / 1.0f));
                m_Pointer.TipForward = Inward(stampAt);
                m_Pointer.TipUp = flipped;
                yield return null;
            }
            m_Pointer.Tip = At(stampAt, -0.08f);
            yield return Wait(1.6f);
            yield return Shot("tools_04_drill_stamp");
            var side = At(drillAt, 0f);
            ShotPose("tools_05", side + (-Inward(drillAt)) * 0.12f - drillAxis * 0.0f + Vector3.Cross(Vector3.up, -Inward(drillAt)).normalized * -0.1f, side, 35f);
            yield return Wait(0.3f);
            yield return Shot("tools_05_drill_angle");

            // 6. Floating tools: the rack, then a knife picked up by its handle.
            m_Pointer.HasTip = false;
            m_App.SetFingertipTools(false, false);
            Pose(Overview());
            yield return Wait(0.8f);
            yield return Shot("tools_06_rack");
            var rack = m_App.Rack;
            FloatingTool knife = null, gouge = null;
            foreach (var t in rack.Tools)
            {
                if (t.Tool == CarveTool.Knife) knife = t;
                if (t.Tool == CarveTool.Gouge) gouge = t;
            }
            m_Pointer.HasTip = true;
            m_Pointer.Tip = m_App.Head.transform.position + Vector3.up;
            var grabAt = knife.transform.position - knife.transform.forward * (knife.Length - 0.04f);
            m_Pointer.GrabPoint = grabAt;
            m_Pointer.GrabRotation = knife.transform.rotation;
            m_Pointer.Grab = false;
            yield return null;
            m_Pointer.Grab = true;
            yield return null;
            Debug.Log($"[Tools] knife held={knife.HeldBy != null} hold={knife.Hold}");
            // Bring it to the pumpkin's front.
            var aim = At(new Vector2(0.0f, 0.06f), -0.02f);
            var axis = Inward(new Vector2(0.0f, 0.06f));
            var startPos = m_Pointer.GrabPoint;
            var startRot = m_Pointer.GrabRotation;
            var tipToGrab = Quaternion.Inverse(knife.transform.rotation) * (grabAt - knife.transform.position);
            var endRot = Quaternion.LookRotation(axis, Vector3.up);
            for (float t = 0f; t < 1f; t += Time.deltaTime)
            {
                float e = MathUtil.EaseInOutCubic(t);
                var rot = Quaternion.Slerp(startRot, endRot, e);
                m_Pointer.GrabRotation = rot;
                m_Pointer.GrabPoint = Vector3.Lerp(startPos, aim + endRot * tipToGrab, e);
                yield return null;
            }
            yield return Wait(0.5f);
            yield return Shot("tools_07_held_knife");
            m_Pointer.Grab = false;
            yield return null;
            Debug.Log($"[Tools] knife released: docked={knife.Docked} parked={knife.Parked}");

            // 7. The gouge placed by its head near the blob: the blob's border glows; it parks there.
            grabAt = gouge.transform.position - gouge.transform.forward * 0.01f;
            m_Pointer.GrabPoint = grabAt;
            m_Pointer.GrabRotation = gouge.transform.rotation;
            yield return null;
            m_Pointer.Grab = true;
            yield return null;
            Debug.Log($"[Tools] gouge held={gouge.HeldBy != null} hold={gouge.Hold}");
            var blobCenter = new Vector2(0.048f, 0f);
            var gAxis = Inward(blobCenter);
            var gEnd = Quaternion.LookRotation(gAxis, Vector3.up);
            var gTipToGrab = Quaternion.Inverse(gouge.transform.rotation) * (grabAt - gouge.transform.position);
            startPos = m_Pointer.GrabPoint;
            startRot = m_Pointer.GrabRotation;
            var gAim = At(blobCenter, -0.012f);
            for (float t = 0f; t < 1f; t += Time.deltaTime)
            {
                float e = MathUtil.EaseInOutCubic(t);
                var rot = Quaternion.Slerp(startRot, gEnd, e);
                m_Pointer.GrabRotation = rot;
                m_Pointer.GrabPoint = Vector3.Lerp(startPos, gAim + gEnd * gTipToGrab, e);
                yield return null;
            }
            Pose(frontPose);
            yield return Wait(0.6f);
            Debug.Log($"[Tools] glow region={pk.GlowRegion} amount={pk.GlowAmount:F2} hint={rack.HintRegion}");
            yield return Shot("tools_08_place_glow");
            m_Pointer.Grab = false;
            yield return Wait(0.3f);
            Debug.Log($"[Tools] gouge parked={gouge.Parked} region={gouge.ParkRegion}");
            yield return Shot("tools_09_parked");
            // Undo steps back through the carving (the stamp, then the drill...).
            Pose(frontPose);
            bool undone = m_App.Carving.Undo() && m_App.Carving.Undo();
            yield return Wait(0.6f);
            Debug.Log($"[Tools] undo twice: {undone} canUndo={pk.Canvas.CanUndo}");
            yield return Shot("tools_10_undo");

            // 8. The knife (left floating by the pumpkin) carried over the tray and let go: it snaps
            //    back into its slot.
            grabAt = knife.transform.position - knife.transform.forward * (knife.Length - 0.04f);
            m_Pointer.GrabPoint = grabAt;
            m_Pointer.GrabRotation = knife.transform.rotation;
            yield return null;
            m_Pointer.Grab = true;
            yield return null;
            bool heldAgain = knife.HeldBy != null;
            startPos = m_Pointer.GrabPoint;
            var over = rack.Tray.TransformPoint(new Vector3(0.06f, 0.1f, -0.02f));
            for (float t = 0f; t < 1f; t += Time.deltaTime)
            {
                m_Pointer.GrabPoint = Vector3.Lerp(startPos, over, MathUtil.EaseInOutCubic(t));
                yield return null;
            }
            m_Pointer.Grab = false;
            yield return null;
            bool docked = knife.Docked;
            yield return Wait(1.0f);
            Debug.Log($"[Tools] knife let go over the tray: held={heldAgain} docked={docked} onTray={rack.OverTray(knife.transform.position)}");
            var trayView = rack.Tray.position - (rack.Tray.forward * 0.35f) + Vector3.up * 0.25f;
            ShotPose("tools_11_tray_snap", trayView, rack.Tray.position, 50f);
            yield return Wait(0.2f);
            yield return Shot("tools_11_tray_snap");
            m_ShotFov = 60f;
            m_Pointer.HasTip = false;
            m_App.Input.Scripted = null;
            CarvingController.LogStrokes = false;
        }
    }
}
