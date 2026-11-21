using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace PumpkinCarving
{
    public sealed partial class AutoPilot
    {
        /// <summary>Clean close-ups of the panel's icons (the tray hidden for the shots) and the turn buttons.</summary>
        IEnumerator IconsCheck()
        {
            var panelT = m_App.Panel.transform;
            m_App.Rack.gameObject.SetActive(false);
            m_App.PickTool(CarveTool.Marker);
            m_App.Panel.ShowTab(CarvingPanel.Tab.Carve);
            yield return Wait(0.6f);
            ShotPose("ic_carve", panelT.position - panelT.forward * 0.42f, panelT.position, 50f);
            yield return Wait(0.3f);
            yield return Shot("ic_carve");
            m_App.Panel.ShowTab(CarvingPanel.Tab.Stencils);
            yield return Wait(0.5f);
            m_App.Panel.StencilCards[3].SimulateClick();
            yield return Wait(1.2f);
            yield return Shot("ic_stencils");
            // The Library's pager (straight arrows) needs more than a row of saved pumpkins.
            for (int i = 0; PumpkinLibrary.Instance.Entries.Count < 6 && i < 6; i++)
            {
                m_App.SaveCurrent(true);
                yield return Wait(0.6f);
                m_App.NewPumpkin((PumpkinKind)(i % 7));
                yield return Wait(0.8f);
            }
            m_App.Panel.ShowTab(CarvingPanel.Tab.Library);
            for (float t = 0f; t < 8f && !KindThumbnails.Ready; t += Time.deltaTime) yield return null;
            yield return Wait(0.6f);
            yield return Shot("ic_library");
            m_App.Panel.transform.Find("Page_Library/Button_NextSaved")?.GetComponent<UIButton3D>()?.SimulateClick();
            yield return Wait(0.5f);
            yield return Shot("ic_library_page2");
            m_App.Rack.gameObject.SetActive(true);
            m_App.Panel.ShowTab(CarvingPanel.Tab.Carve);
            // The hold-to-turn buttons, close.
            var c = m_App.Bench.Turntable.position;
            var front = c + m_Front * (Workbench.TurntableRadius + 0.03f);
            ShotPose("ic_turn", front + m_Front * 0.28f + Vector3.up * 0.16f, front, 45f);
            yield return Wait(0.5f);
            yield return Shot("ic_turn");
            m_ShotFov = 60f;
        }

        /// <summary>
        /// The November review's fixes, one after another, with a still for each (Editor):
        ///  01 tools at their working depth (a pencil through lifts and pushes, the gouge pushed far
        ///     past Deep, the knife through on contact and pulled out without a mark);
        ///  02 the knife kept to its region, the ink eraser;
        ///  04 the panel beside the tools; 05 the new icons; 06 the pointer dot;
        ///  07 the height handle; 09 the Spiders switch; 10 letter stamps (ink and cut);
        ///  11 kind thumbnails and deleting a saved pumpkin (with undo).
        /// (03 is the glitch scenario, 08 the photo scenario.)
        /// </summary>
        IEnumerator ReviewCheck()
        {
            var pk = m_App.Bench.Pumpkin;
            var center = m_App.FrontUV();
            CarvingController.LogStrokes = true;
            m_App.SetFingertipTools(true, false);
            m_App.Panel.ShowTab(CarvingPanel.Tab.Carve);

            // 04: the panel beside the tools.
            m_App.SetFingertipTools(false, false);
            Pose(Overview());
            yield return Wait(1.2f);
            yield return Shot("rv_04_panel_right");
            Pose(Wide());
            yield return Wait(0.4f);
            yield return Shot("rv_04_panel_right_wide");
            m_App.SetFingertipTools(true, false);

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

            // A hand following a path: depth(t) metres in along the tool (negative: lifted off).
            IEnumerator Path(List<Vector2> path, float seconds, System.Func<float, float> depth, float slant = 0f, float approach = 0.25f)
            {
                Vector3 Axis(Vector2 d) => slant == 0f ? Inward(d) : (Quaternion.AngleAxis(slant, UpOn(d)) * Inward(d)).normalized;
                var dir0 = Axis(path[0]);
                // Settle out in front first (a hand arrives from outside; the fingertip filter
                // shouldn't drag the tool across the skin from the last spot).
                for (float t = 0f; t < 0.25f; t += Time.deltaTime)
                {
                    m_Pointer.Tip = At(path[0], 0f) - dir0 * 0.04f;
                    m_Pointer.TipForward = dir0;
                    m_Pointer.TipUp = UpOn(path[0]);
                    yield return null;
                }
                for (float t = 0f; t < approach; t += Time.deltaTime)
                {
                    m_Pointer.Tip = At(path[0], 0f) + dir0 * Mathf.Lerp(-0.025f, depth(0f), t / approach);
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
                    m_Pointer.Tip = At(d, 0f) + dir * depth(t / seconds);
                    m_Pointer.TipForward = dir;
                    m_Pointer.TipUp = UpOn(d);
                    yield return null;
                }
                m_Pointer.Tip = At(path[path.Count - 1], -0.08f);
                yield return Wait(0.35f);
            }

            List<Vector2> Line(Vector2 a, Vector2 b, int n = 12)
            {
                var pts = new List<Vector2>();
                for (int i = 0; i <= n; i++) pts.Add(Vector2.Lerp(a, b, i / (float)n));
                return pts;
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
            yield return Wait(0.4f);

            // 01 A: the etcher (a pencil) across the front while the hand wanders 4 mm off the
            // skin and 15 mm into it; halfway, a 15 mm lift (it waits), then back on: one line.
            m_App.Carving.SelectTool(CarveTool.Etcher);
            int strokes = m_App.Carving.StrokeCount;
            yield return Path(Line(new Vector2(-0.07f, 0.075f), new Vector2(0.07f, 0.075f), 20), 3.2f,
                t => t > 0.47f && t < 0.53f ? -0.015f : Mathf.Lerp(-0.004f, 0.015f, 0.5f + 0.5f * Mathf.Sin(t * 30f)));
            Debug.Log($"[Review] etcher strokes: {m_App.Carving.StrokeCount - strokes} (want 1)");
            // ...and the marker the same way, a little lower.
            m_App.Carving.SelectTool(CarveTool.Marker);
            strokes = m_App.Carving.StrokeCount;
            yield return Path(Line(new Vector2(-0.07f, 0.055f), new Vector2(0.07f, 0.055f), 20), 3.2f,
                t => t > 0.47f && t < 0.53f ? -0.015f : Mathf.Lerp(-0.004f, 0.012f, 0.5f + 0.5f * Mathf.Sin(t * 27f)));
            Debug.Log($"[Review] marker strokes: {m_App.Carving.StrokeCount - strokes} (want 1)");
            yield return Shot("rv_01a_pencils_lift_push");

            // 02 setup: two regions side by side (a circle and a square-ish blob, 6 mm apart).
            var regionA = Circle(new Vector2(-0.035f, -0.005f), 0.026f);
            var regionB = Circle(new Vector2(0.026f, -0.005f), 0.02f);
            yield return Path(regionA, 1.6f, t => 0.0006f);
            yield return Path(regionB, 1.4f, t => 0.0006f);
            yield return Wait(1.0f);
            Debug.Log($"[Review] regions={m_App.Carving.Regions?.Count}");

            // 02: the knife stabbed inside A near its right edge, then the hand sweeps right into B:
            // the cut runs along A's line and never crosses into B. Then pulled out at a slant.
            m_App.Carving.SelectTool(CarveTool.Knife);
            var sweep = new List<Vector2> { new Vector2(-0.02f, 0.012f), new Vector2(0.0f, 0.004f), new Vector2(0.03f, -0.005f), new Vector2(0.03f, -0.02f) };
            yield return Path(sweep, 3.0f, t => 0.012f + 0.006f * Mathf.Sin(t * 40f), 15f);
            yield return Wait(1.5f);
            yield return Shot("rv_02a_knife_region");

            // 01 C: the knife at another spot: touched in (5 mm), it goes right through; pulled
            // straight back and away at an angle, it adds no mark.
            var spot = new Vector2(0.065f, -0.045f);
            var kAxis = Inward(spot);
            for (float t = 0f; t < 0.5f; t += Time.deltaTime)
            {
                m_Pointer.Tip = At(spot, 0f) + kAxis * Mathf.Lerp(-0.01f, 0.005f, t / 0.15f);
                m_Pointer.TipForward = kAxis;
                m_Pointer.TipUp = UpOn(spot);
                yield return null;
            }
            for (float t = 0f; t < 0.4f; t += Time.deltaTime)
            {
                // Out and sideways together, as a hand pulls away.
                m_Pointer.Tip = At(spot, 0f) + kAxis * Mathf.Lerp(0.005f, -0.04f, t / 0.4f) + pk.transform.right * (0.03f * t / 0.4f);
                yield return null;
            }
            m_Pointer.Tip = At(spot, -0.1f);
            yield return Wait(1.2f);

            // 01 B: the gouge on Deep, pushed 2 cm in at 25°, zig-zag: open channels, no roof.
            m_App.Carving.SelectTool(CarveTool.Gouge);
            m_App.Carving.GougeFree = false;
            m_App.Carving.GougeDepth = CarvingController.DeepGouge;
            var zig = new List<Vector2>();
            for (int i = 0; i <= 4; i++)
            {
                float y = -0.075f + i * 0.0055f;
                zig.Add(new Vector2(i % 2 == 0 ? -0.06f : -0.005f, y));
                zig.Add(new Vector2(i % 2 == 0 ? -0.005f : -0.06f, y));
            }
            yield return Path(zig, 4f, t => 0.02f + 0.004f * Mathf.Sin(t * 33f), 25f);
            // Free: deeper the harder you push, never past Deep.
            m_App.Carving.GougeFree = true;
            yield return Path(Line(new Vector2(-0.06f, -0.095f), new Vector2(0.0f, -0.095f), 12), 2.5f, t => Mathf.Lerp(0.002f, 0.03f, t));
            m_App.Carving.GougeFree = false;
            yield return Wait(0.8f);
            yield return Shot("rv_01b_tools_front");
            var gFocus = At(new Vector2(-0.03f, -0.07f), 0f);
            var gN = -Inward(new Vector2(-0.03f, -0.07f));
            ShotPose("rv_01b", gFocus + (Quaternion.AngleAxis(-35f, Vector3.up) * gN) * 0.16f + Vector3.up * 0.06f, gFocus, 36f);
            yield return Wait(0.3f);
            yield return Shot("rv_01b_gouge_oblique");
            ShotPose("rv_01b2", gFocus + (Quaternion.AngleAxis(35f, Vector3.up) * gN) * 0.16f - Vector3.up * 0.03f, gFocus, 36f);
            yield return Wait(0.3f);
            yield return Shot("rv_01b_gouge_oblique2");
            Pose(frontPose);

            // 02 B: a stray marker scribble, then the eraser takes off just that.
            m_App.Carving.SelectTool(CarveTool.Marker);
            yield return Path(Line(new Vector2(-0.075f, 0.03f), new Vector2(-0.06f, 0.045f), 6), 0.4f, t => 0.0006f);
            yield return Shot("rv_02b_stray_ink");
            m_App.Carving.SelectTool(CarveTool.Eraser);
            m_App.Carving.SizeScale = CarveTools.Sizes[2];
            yield return Path(Line(new Vector2(-0.077f, 0.028f), new Vector2(-0.058f, 0.047f), 10), 0.9f, t => 0.001f);
            m_App.Carving.SizeScale = 1f;
            yield return Wait(0.6f);
            yield return Shot("rv_02b_erased");

            // 10: letters. The keypad, then BOO stamped as ink (above) and cut (on the other side).
            m_Pointer.HasTip = false;
            m_App.Input.Scripted = null;
            m_App.PickTool(CarveTool.Stamp);
            m_App.Panel.ShowTab(CarvingPanel.Tab.Carve);
            yield return Wait(0.3f);
            var lettersButton = m_App.Panel.transform.Find("Page_Carve/CarveMain/StampRow/Button_Letters")?.GetComponent<UIButton3D>();
            lettersButton?.SimulateClick();
            yield return Wait(0.4f);
            foreach (var ch in new[] { "ClearWord", "KeyB", "KeyO", "KeyO" })
            {
                m_App.Panel.transform.Find("Page_Carve/Keypad/Button_" + ch)?.GetComponent<UIButton3D>()?.SimulateClick();
                yield return Wait(0.3f);
            }
            var panelT = m_App.Panel.transform;
            ShotPose("rv_10_keypad", panelT.position - panelT.forward * 0.42f, panelT.position, 50f);
            yield return Wait(0.3f);
            yield return Shot("rv_10_keypad");
            m_App.Panel.transform.Find("Page_Carve/Keypad/Button_UseWord")?.GetComponent<UIButton3D>()?.SimulateClick();
            yield return Wait(0.3f);
            Debug.Log($"[Review] stamp text='{m_App.Carving.StampText}'");
            Pose(frontPose);
            m_App.Input.Scripted = m_Pointer;
            m_Pointer.HasTip = true;
            IEnumerator PressStamp(Vector2 at)
            {
                var axis = Inward(at);
                for (float t = 0f; t < 0.8f; t += Time.deltaTime)
                {
                    m_Pointer.Tip = At(at, 0f) + axis * Mathf.Lerp(-0.02f, 0.012f, t / 0.4f);
                    m_Pointer.TipForward = axis;
                    m_Pointer.TipUp = UpOn(at);
                    yield return null;
                }
                // Well away, so the fingertip's tool isn't in the shot.
                m_Pointer.Tip = At(at, -0.6f);
                yield return Wait(0.6f);
            }
            // Ink on one side of the pumpkin, a cut on the other (a quarter turn each way).
            m_App.Bench.SpinTo(-90f);
            yield return Wait(0.8f);
            center = m_App.FrontUV();
            m_App.Carving.StampMode = StampMode.Ink;
            yield return PressStamp(new Vector2(0f, 0.02f));
            yield return Wait(1.0f);
            yield return Shot("rv_10_boo_ink");
            m_App.Bench.SpinTo(90f);
            yield return Wait(0.8f);
            center = m_App.FrontUV();
            m_App.Carving.StampMode = StampMode.Cut;
            yield return PressStamp(new Vector2(0f, 0.02f));
            yield return Wait(2.5f);
            yield return Shot("rv_10_boo_cut");
            // ...and lit from inside, so the bridges show.
            m_App.ToggleCandle();
            yield return Wait(7f);
            Pose(frontPose);
            m_App.Bench.SpinTo(90f);
            yield return Wait(0.8f);
            yield return Shot("rv_10_boo_cut_lit");
            m_App.ToggleCandle();
            m_App.ToggleNight();
            yield return Wait(2.5f);
            m_App.Bench.SpinTo(0f);
            yield return Wait(0.6f);
            m_Pointer.HasTip = false;
            m_App.Input.Scripted = null;

            // 05: the icons, close up: Carve (Clear ink, Tidy up, Undo), Stencils (turn left/right,
            // remove), the tray's turn buttons.
            m_App.PickTool(CarveTool.Marker);
            m_App.SetFingertipTools(false, false);
            m_App.Panel.ShowTab(CarvingPanel.Tab.Carve);
            yield return Wait(0.5f);
            ShotPose("rv_05", panelT.position - panelT.forward * 0.42f, panelT.position, 50f);
            yield return Wait(0.3f);
            yield return Shot("rv_05_icons_carve");
            m_App.Panel.ShowTab(CarvingPanel.Tab.Stencils);
            yield return Wait(0.6f);
            m_App.Panel.StencilCards[0].SimulateClick();
            yield return Wait(1.0f);
            ShotPose("rv_05s", panelT.position - panelT.forward * 0.5f, panelT.position, 50f);
            yield return Wait(0.3f);
            yield return Shot("rv_05_icons_stencils");
            // The tray's hold-to-turn buttons, from where you stand.
            Pose(Front(0.62f, 0.3f));
            yield return Wait(0.4f);
            yield return Shot("rv_05_turn_buttons");
            ShotPose("rv_05", panelT.position - panelT.forward * 0.42f, panelT.position, 50f);
            // Gouge depth row with Free.
            m_App.Panel.ShowTab(CarvingPanel.Tab.Carve);
            m_App.PickTool(CarveTool.Gouge);
            yield return Wait(0.4f);
            yield return Shot("rv_01_gouge_free_button");
            m_App.PickTool(CarveTool.Stamp);
            yield return Wait(0.4f);
            yield return Shot("rv_10_stamp_row");
            m_App.PickTool(CarveTool.Marker);

            // 06: the pointer dot on a button (the scripted pointer stands in for a controller).
            PointerCursors.IncludeMouse = true;
            m_App.Input.Scripted = m_Pointer;
            m_Pointer.Active = true;
            m_Pointer.HasTip = false;
            m_Pointer.Select = false;
            var target = m_App.Panel.TabButton(CarvingPanel.Tab.Stencils).transform.position;
            var from = panelT.position - panelT.forward * 0.5f + Vector3.right * 0.25f - Vector3.up * 0.25f;
            m_Pointer.Ray = new Ray(from, (target - from).normalized);
            ShotPose("rv_06", panelT.position - panelT.forward * 0.45f + Vector3.right * 0.1f, panelT.position, 50f);
            yield return Wait(0.6f);
            yield return Shot("rv_06_pointer_dot");
            PointerCursors.IncludeMouse = false;
            m_App.Input.Scripted = null;

            // 07: the height arrow above Move, dragged up 15 cm.
            m_App.Panel.ShowTab(CarvingPanel.Tab.Carve);
            Pose(Front(0.95f, 0.35f));
            yield return Wait(0.8f);
            float before = m_App.Bench.PedestalHeight;
            yield return Shot("rv_07_height_before");
            var hh = m_App.HeightHandle;
            m_App.Input.Scripted = m_Pointer;
            m_Pointer.Active = true;
            var eye = m_App.Head.transform.position;
            m_Pointer.Ray = new Ray(eye, (hh.transform.position - eye).normalized);
            m_Pointer.Select = false;
            yield return null;
            yield return null;
            m_Pointer.Select = true;
            yield return null;
            var start = hh.transform.position;
            for (float t = 0f; t < 1f; t += Time.deltaTime)
            {
                var aim = start + Vector3.up * (0.15f * MathUtil.EaseInOutCubic(t));
                m_Pointer.Ray = new Ray(eye, (aim - eye).normalized);
                yield return null;
            }
            m_Pointer.Select = false;
            yield return Wait(0.6f);
            Debug.Log($"[Review] height {before:F2} -> {m_App.Bench.PedestalHeight:F2}");
            m_App.Input.Scripted = null;
            yield return Shot("rv_07_height_after");
            m_App.Bench.SetPedestal(before, m_App.Bench.OnRealSurface);

            // 09: the World tab's Spiders switch.
            m_App.Panel.ShowTab(CarvingPanel.Tab.World);
            yield return Wait(0.5f);
            ShotPose("rv_09", panelT.position - panelT.forward * 0.42f, panelT.position, 50f);
            yield return Wait(0.3f);
            yield return Shot("rv_09_spiders");

            // 11: the kinds as real pumpkins; a saved pumpkin deleted, then brought back.
            m_App.SaveCurrent(true);
            yield return Wait(1.0f);
            m_App.NewPumpkin(PumpkinKind.Tall);
            yield return Wait(1.5f);
            m_App.SaveCurrent(true);
            yield return Wait(1.0f);
            m_App.NewPumpkin(PumpkinKind.Warty);
            yield return Wait(1.5f);
            m_App.Panel.ShowTab(CarvingPanel.Tab.Library);
            ShotPose("rv_11", panelT.position - panelT.forward * 0.42f, panelT.position, 50f);
            for (float t = 0f; t < 8f && !KindThumbnails.Ready; t += Time.deltaTime) yield return null;
            yield return Wait(0.8f);
            yield return Shot("rv_11_library");
            var lib = PumpkinLibrary.Instance;
            int count = lib.Entries.Count;
            var del = m_App.Panel.transform.Find("Page_Library/Button_Saved0/Button_Delete0")?.GetComponent<UIButton3D>();
            del?.SimulateClick();
            yield return Wait(0.6f);
            Debug.Log($"[Review] deleted: {count} -> {lib.Entries.Count}, removed={lib.Removed?.Id}");
            yield return Shot("rv_11_deleted_undo");
            m_App.Panel.transform.Find("Page_Library/Button_RestoreSaved")?.GetComponent<UIButton3D>()?.SimulateClick();
            yield return Wait(0.6f);
            Debug.Log($"[Review] restored: {lib.Entries.Count}");
            yield return Shot("rv_11_restored");
            m_ShotFov = 60f;
            CarvingController.LogStrokes = false;
        }
    }
}
