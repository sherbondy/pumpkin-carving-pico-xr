using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>
    /// Scripted end-to-end run of the experience through the real input pipeline (a scripted
    /// pointer), used for visual regression in the Editor (frames written to disk) and on the PICO
    /// Emulator / device (logs "[AutoPilot] STEP name" so screenshots can be taken in sync).
    ///   Editor:  -autopilot tour -autopilotCapture &lt;dir&gt; -autopilotQuit
    ///   Android: adb shell am start -n &lt;pkg&gt;/com.unity3d.player.UnityPlayerActivity -e autopilot tour
    /// </summary>
    public sealed partial class AutoPilot : MonoBehaviour
    {
        public sealed class Spec
        {
            public string Scenario = "tour";
            public string CaptureDir;
            public bool Quit;
            public float Pace = 1f;
            /// <summary>Film stills' size (-autopilotStillSize WxH); twice the default for store screenshots.</summary>
            public int StillWidth = 2560, StillHeight = 1440;
            /// <summary>Film without writing its frames (-autopilotNoFrames): just the stills, much faster.</summary>
            public bool NoFrames;
        }

        PumpkinApp m_App;
        Spec m_Spec;
        readonly Pointer m_Pointer = new Pointer(PointerKind.Mouse);
        EditorCameraRig m_Rig;
        Vector3 m_Front;   // horizontal direction from the pumpkin towards the viewer

        public static Spec FromLaunchArgs()
        {
            string scenario = null, capture = null;
            bool quit = false, noFrames = false;
            int stillW = 2560, stillH = 1440;
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-autopilot" && i + 1 < args.Length) scenario = args[i + 1];
                if (args[i] == "-autopilotCapture" && i + 1 < args.Length) capture = args[i + 1];
                if (args[i] == "-autopilotQuit") quit = true;
                if (args[i] == "-autopilotNoFrames") noFrames = true;
                if (args[i] == "-autopilotStillSize" && i + 1 < args.Length)
                {
                    var wh = args[i + 1].Split('x');
                    if (wh.Length == 2 && int.TryParse(wh[0], out int w) && int.TryParse(wh[1], out int h)) { stillW = w; stillH = h; }
                }
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var intent = activity.Call<AndroidJavaObject>("getIntent"))
                {
                    var extra = intent.Call<string>("getStringExtra", "autopilot");
                    if (!string.IsNullOrEmpty(extra)) scenario = extra;
                    // -e capture 1: save STEP frames in the app's files dir (adb pull them).
                    if (intent.Call<string>("getStringExtra", "capture") == "1")
                        capture = Path.Combine(Application.persistentDataPath, "captures");
                }
            }
            catch (Exception e) { Debug.LogWarning("[AutoPilot] intent read failed: " + e.Message); }
#endif
            if (string.IsNullOrEmpty(scenario)) return null;
            return new Spec { Scenario = scenario, CaptureDir = capture, Quit = quit, StillWidth = stillW, StillHeight = stillH, NoFrames = noFrames };
        }

        public void Run(PumpkinApp app, Spec spec)
        {
            m_App = app;
            m_Spec = spec;
            m_Rig = app.GetComponent<EditorCameraRig>();
            if (m_Rig != null) m_Rig.Scripted = true;
            if (!string.IsNullOrEmpty(spec.CaptureDir)) Directory.CreateDirectory(spec.CaptureDir);
            Debug.Log($"[AutoPilot] START scenario={spec.Scenario} capture={spec.CaptureDir}");
            StartCoroutine(Main());
        }

        IEnumerator Main()
        {
            // On the headset/emulator the compositor shows black for several seconds while the app
            // enters Full Space, so give it time before the first capture.
            yield return Wait(m_App.Platform.IsDevice ? 10f : 2f);
            var c = m_App.Bench.PumpkinCenter;
            var head = m_App.Head.transform.position;
            m_Front = head - c;
            m_Front.y = 0f;
            m_Front = m_Front.sqrMagnitude > 1e-4f ? m_Front.normalized : Vector3.back;

            switch (m_Spec.Scenario)
            {
                case "ui": yield return PanelTour(); break;
                case "planes": yield return PlaneDebug(); break;
                case "carve": yield return CarveTour(); break;
                case "hollow": yield return HollowTour(); break;
                case "stencils": yield return StencilGallery(); break;
                case "film": yield return Film(); break;
                case "poster": yield return Poster(); break;
                case "lit": yield return StencilTour(); break;
                case "probe": yield return Probe(); break;
                case "zfight": yield return ZFightCheck(); break;
                case "lathes": yield return LatheCheck(); break;
                case "checks": yield return Checks(); break;
                case "castle": yield return CastleCheck(); break;
                case "perf": yield return PerfCheck(); break;
                case "share": yield return ShareCheck(); break;
                case "exportperf": yield return ExportPerf(); break;
                case "touch": yield return TouchCheck(); break;
                case "tools": yield return ToolsCheck(); break;
                case "library": yield return LibraryCheck(); break;
                case "photo": yield return PhotoCheck(); break;
                case "hands": yield return HandsCheck(); break;
                case "glitch": yield return GlitchCheck(); break;
                case "review": yield return ReviewCheck(); break;
                case "icons": yield return IconsCheck(); break;
                default:
                    yield return PanelTour();
                    yield return CarveTour();
                    yield return StencilTour();
                    yield return HollowTour();
                    break;
            }
            Step("DONE");
            PipelineWarmup.SaveTrace();
            m_App.Input.Scripted = null;
            if (m_Rig != null) m_Rig.Scripted = false;
            if (m_Spec.Quit)
            {
                yield return Wait(0.5f);
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
                UnityEditor.EditorApplication.Exit(0);
#else
                Application.Quit();
#endif
            }
        }

        // ---- Scenarios ---------------------------------------------------------------------------------

        IEnumerator CarveTour()
        {
            Pose(Overview());
            yield return Wait(1.0f);
            yield return Shot("01_welcome");
            Pose(Front(0.62f, 0.22f));
            yield return Wait(0.6f);

            var pk = m_App.Bench.Pumpkin;
            var center = m_App.FrontUV();
            // Knife: cut a closed circle (it pops out) and a wavy line.
            m_App.Carving.SelectTool(CarveTool.Knife);
            var circle = new List<Vector2>();
            for (int i = 0; i <= 48; i++)
            {
                float a = i / 48f * MathUtil.TwoPi;
                circle.Add(pk.Shape.DesignToUV(new Vector2(-0.055f + Mathf.Cos(a) * 0.024f, 0.03f + Mathf.Sin(a) * 0.024f), center));
            }
            yield return Stroke(circle, 1.6f);
            yield return Wait(1.2f);
            yield return Shot("02_knife_circle_popped");

            m_App.Carving.SelectTool(CarveTool.Gouge);
            var zig = new List<Vector2>();
            for (int i = 0; i <= 40; i++)
            {
                float t = i / 40f;
                zig.Add(pk.Shape.DesignToUV(new Vector2(0.02f + t * 0.06f, 0.045f + Mathf.Sin(t * 12f) * 0.012f), center));
            }
            yield return Stroke(zig, 1.2f);
            m_App.Carving.SelectTool(CarveTool.Etcher);
            var spiral = new List<Vector2>();
            for (int i = 0; i <= 80; i++)
            {
                float t = i / 80f;
                float a = t * 4f * Mathf.PI;
                spiral.Add(pk.Shape.DesignToUV(new Vector2(0.05f + Mathf.Cos(a) * 0.028f * t, -0.03f + Mathf.Sin(a) * 0.028f * t), center));
            }
            yield return Stroke(spiral, 1.4f);
            m_App.Carving.SelectTool(CarveTool.Drill);
            for (int i = 0; i < 3; i++)
                yield return Tap(pk.Shape.DesignToUV(new Vector2(-0.07f + i * 0.022f, -0.045f), center));
            m_App.Carving.SelectTool(CarveTool.Stamp);
            m_App.Carving.SelectStamp(StampShape.Star);
            yield return Tap(pk.Shape.DesignToUV(new Vector2(-0.01f, -0.035f), center));
            m_App.Carving.SelectStamp(StampShape.Bat);
            yield return Tap(pk.Shape.DesignToUV(new Vector2(-0.005f, 0.075f), center));
            yield return Wait(1.4f);
            yield return Shot("03_freeform_tools");
            Angle(0.5f, 0.1f, 35f);
            yield return Wait(0.6f);
            yield return Shot("04_freeform_angle");
            m_App.Bench.SpinTo(0f);
            m_App.Carving.SelectTool(CarveTool.Knife);
        }

        IEnumerator StencilTour()
        {
            m_App.NewPumpkin();
            yield return Wait(1.0f);
            Pose(Front(0.62f, 0.2f));
            m_App.Panel.ShowTab(CarvingPanel.Tab.Stencils);
            yield return Wait(0.8f);
            m_App.Panel.StencilCards[0].SimulateClick();
            yield return Wait(2.0f);
            yield return Shot("05_stencil_transferred");
            Pose(Overview());
            yield return Wait(0.3f);
            yield return Shot("06_panel_stencils");
            Pose(Front(0.62f, 0.2f));
            m_App.Panel.AutoButton.SimulateClick();
            yield return Wait(3.0f);
            yield return Shot("07_autocarve_progress");
            float guard = 0f;
            while (m_App.Auto.Running && guard < 40f) { guard += Time.deltaTime; yield return null; }
            yield return Wait(1.5f);
            yield return Shot("08_autocarved_day");
            Angle(0.55f, 0.15f, -40f);
            yield return Wait(0.6f);
            yield return Shot("09_autocarved_angle");
            m_App.Bench.SpinTo(0f);

            m_App.Panel.ShowTab(CarvingPanel.Tab.Light);
            Pose(Front(0.9f, 0.3f));
            yield return Wait(0.3f);
            m_App.Panel.LightButton.SimulateClick();
            yield return Wait(4.5f);
            yield return Shot("10_lighting_ritual");
            guard = 0f;
            while (m_App.Bench.Busy && guard < 20f) { guard += Time.deltaTime; yield return null; }
            yield return Wait(2.5f);
            yield return Shot("11_lit_night_room");
            Pose(Front(0.6f, 0.12f));
            yield return Wait(0.4f);
            yield return Shot("12_lit_closeup");
            Pose(Wide());
            yield return Wait(0.4f);
            yield return Shot("13_lit_room_wide");
            m_App.Bench.Nudge(160f);
            yield return Wait(0.8f);
            yield return Shot("14_lit_spinning");
        }

        IEnumerator HollowTour()
        {
            m_App.Panel.ShowTab(CarvingPanel.Tab.World);
            Pose(Front(1.2f, 0.45f));
            yield return Wait(0.3f);
            m_App.Environment.SetMode(WorldMode.Immersive);
            yield return Wait(1.6f);
            yield return Shot("15_portal_reveal");
            yield return Wait(3.0f);
            yield return Shot("16_hollow_front");
            Pose(Wide());
            yield return Wait(0.5f);
            yield return Shot("17_hollow_wide");
            var c = m_App.Bench.PumpkinCenter;
            var back = c + m_Front * 0.9f + Vector3.up * 0.55f;
            Pose(new Pose(back, Quaternion.LookRotation(-m_Front * 1f + Vector3.up * 0.25f)));
            yield return Wait(0.5f);
            yield return Shot("18_hollow_lookout");
            Pose(new Pose(c + m_Front * 0.8f + Vector3.up * 0.5f, Quaternion.LookRotation(Quaternion.Euler(0, 140f, 0) * -m_Front + Vector3.up * 0.15f)));
            yield return Wait(0.5f);
            yield return Shot("19_hollow_side");
            Pose(new Pose(c + m_Front * 0.6f + Vector3.up * 0.4f, Quaternion.LookRotation(new Vector3(-0.2f, 0.45f, 0f) + -m_Front)));
            yield return Wait(0.5f);
            yield return Shot("20_hollow_sky");
            Pose(Front(1.2f, 0.45f));
            RestoreRig();
            m_App.Environment.SetMode(WorldMode.Passthrough);
            yield return Wait(3.2f);
            m_App.Environment.SetNight(false, 1f);
            yield return Wait(1.6f);
            Pose(Overview());
            yield return Wait(0.4f);
            yield return Shot("21_back_to_day");
        }

        IEnumerator PanelTour()
        {
            foreach (CarvingPanel.Tab tab in Enum.GetValues(typeof(CarvingPanel.Tab)))
            {
                m_App.Panel.ShowTab(tab);
                yield return Wait(0.6f);
                var pt = m_App.Panel.transform;
                var pos = pt.position - pt.forward * 0.42f;
                Pose(new Pose(pos, Quaternion.LookRotation(pt.position - pos, Vector3.up)));
                yield return Wait(0.2f);
                yield return Shot("ui_" + tab.ToString().ToLowerInvariant());
            }
            // The World tab's Night toggle must reflect the state after each full transition.
            m_App.Panel.ShowTab(CarvingPanel.Tab.World);
            yield return Wait(0.3f);
            m_App.Panel.WorldNightButton.SimulateClick();
            yield return Wait(3.2f);
            Debug.Log($"[AutoPilot] night after toggle on: {m_App.Environment.Night} button={m_App.Panel.WorldNightButton.Toggled}");
            yield return Shot("ui_world_night_on");
            m_App.Panel.WorldNightButton.SimulateClick();
            yield return Wait(3.2f);
            Debug.Log($"[AutoPilot] night after toggle off: {m_App.Environment.Night} button={m_App.Panel.WorldNightButton.Toggled}");
            yield return Shot("ui_world_night_off");
            m_App.Panel.ShowTab(CarvingPanel.Tab.Carve);
        }

        /// <summary>
        /// Regressions for: tools only on the Carve tab, the Place handle above and behind the pumpkin,
        /// out-of-reach drop points refused, and the Simplified Chinese UI.
        /// </summary>
        IEnumerator Checks()
        {
            var pk = m_App.Bench.Pumpkin;
            var uv = m_App.FrontUV();
            var tools = FindFirstObjectByType<ToolVisualizer>();
            int ToolRenderers() => tools.GetComponentsInChildren<Renderer>(false).Length;

            Pose(Overview());
            yield return Wait(1.0f);
            var handle = m_App.PlaceHandle.transform.position;
            var c = m_App.Bench.PumpkinCenter;
            Debug.Log($"[Checks] handle active={m_App.PlaceHandle.gameObject.activeInHierarchy} aboveCentre={handle.y - c.y:F2} behind={Vector3.Dot(handle - c, -m_Front):F2}");
            yield return Shot("chk_handle");

            // Tools only on the Carve tab.
            int before = m_App.Carving.StrokeCount;
            yield return Stroke(new List<Vector2> { uv + new Vector2(-0.03f, 0.05f), uv + new Vector2(0.03f, 0.05f) }, 0.5f);
            Debug.Log($"[Checks] carve tab: strokes {before}->{m_App.Carving.StrokeCount}");
            m_App.Panel.ShowTab(CarvingPanel.Tab.Light);
            yield return null;
            before = m_App.Carving.StrokeCount;
            bool couldUndo = pk.Canvas.CanUndo;
            m_App.Carving.Undo();
            yield return Stroke(new List<Vector2> { uv + new Vector2(-0.03f, -0.05f), uv + new Vector2(0.03f, -0.05f) }, 0.5f);
            m_Pointer.Active = true;
            AimAt(pk.SurfacePoint(uv));
            yield return Wait(0.3f);
            Debug.Log($"[Checks] light tab: active={m_App.Carving.Active} strokes {before}->{m_App.Carving.StrokeCount} canUndoAfter={pk.Canvas.CanUndo} (had {couldUndo}) toolRenderers={ToolRenderers()}");
            Pose(Overview());
            yield return Wait(0.2f);
            yield return Shot("chk_light_tab_hover");
            m_App.Panel.ShowTab(CarvingPanel.Tab.Carve);
            yield return Wait(0.3f);
            Debug.Log($"[Checks] carve tab hover: active={m_App.Carving.Active} toolRenderers={ToolRenderers()}");
            yield return Shot("chk_carve_tab_hover");
            m_Pointer.Active = false;

            // Placement: out of reach is refused, within reach drops.
            var benchBefore = m_App.Bench.transform.position;
            Pose(Wide());
            m_App.TogglePlacement();
            yield return Wait(0.6f);
            var head = m_App.Head.transform.position;
            var far = head + Quaternion.Euler(0f, 30f, 0f) * -m_Front * 3.3f;
            far.y = 0f;
            m_App.Input.Scripted = m_Pointer;
            m_Pointer.Active = true;
            AimAt(far);
            yield return Wait(0.6f);
            Debug.Log($"[Checks] far aim: invalid='{m_App.Placement.Invalid}' target={m_App.Placement.HasTarget} benchMoved={(m_App.Bench.transform.position - benchBefore).magnitude:F2}");
            yield return Shot("chk_place_far");
            m_Pointer.Select = true;
            yield return null;
            yield return null;
            m_Pointer.Select = false;
            yield return Wait(0.4f);
            Debug.Log($"[Checks] far pinch: stillPlacing={m_App.Placement.Active} benchMoved={(m_App.Bench.transform.position - benchBefore).magnitude:F2}");
            yield return Shot("chk_place_far_refused");
            AimAt(benchBefore);
            yield return Wait(0.8f);
            m_Pointer.Select = true;
            yield return null;
            yield return null;
            m_Pointer.Select = false;
            yield return Wait(1.4f);
            var flat = m_App.Bench.transform.position - head;
            flat.y = 0f;
            Debug.Log($"[Checks] near pinch: placing={m_App.Placement.Active} bench={m_App.Bench.transform.position} fromHead={flat.magnitude:F2}");
            m_Pointer.Active = false;
            m_App.Input.Scripted = null;

            // Simplified Chinese.
            Loc.Set(Language.ChineseSimplified, false);
            foreach (CarvingPanel.Tab tab in Enum.GetValues(typeof(CarvingPanel.Tab)))
            {
                m_App.Panel.ShowTab(tab);
                yield return Wait(0.6f);
                var pt = m_App.Panel.transform;
                var pos = pt.position - pt.forward * 0.42f;
                Pose(new Pose(pos, Quaternion.LookRotation(pt.position - pos, Vector3.up)));
                yield return Wait(0.2f);
                yield return Shot("chk_zh_" + tab.ToString().ToLowerInvariant());
            }
            m_App.Panel.ShowTab(CarvingPanel.Tab.Carve);
            {
                var pt = m_App.Panel.transform;
                var pos = pt.position - pt.forward * 0.42f;
                Pose(new Pose(pos, Quaternion.LookRotation(pt.position - pos, Vector3.up)));
            }
            yield return Wait(0.6f);
            DumpSubMeshes();
            yield return Shot("chk_zh_carve_again");
            Pose(Overview());
            yield return Wait(0.5f);
            yield return Shot("chk_zh_overview");
            var card = LoadingCard.Show(m_App.transform, m_App.Head);
            yield return Wait(1.0f);
            yield return Shot("chk_zh_loading");
            card.Dismiss();
            Loc.Set(Language.English, false);
            yield return Wait(0.6f);
            yield return Shot("chk_en_again");
        }

        /// <summary>The haunted house on the hill from the hollow and up close (Editor), and its window easter egg.</summary>
        IEnumerator CastleCheck()
        {
            m_App.Environment.SetMode(WorldMode.Immersive);
            yield return Wait(4.5f);
            var hollow = FindFirstObjectByType<SpookyHollow>();
            // Editor only: the first render with the hollow's lighting compiles shader variants and
            // draws placeholders, so take a throwaway frame first.
            Pose(Wide());
            yield return Wait(1.0f);
            var house = hollow != null ? hollow.HouseCenter : new Vector3(-34f, 9f, 40f);
            var front = hollow != null ? hollow.HouseFront : new Vector3(34f, 0f, -40f).normalized;
            var side = Vector3.Cross(Vector3.up, front);
            var head = m_App.Bench.PumpkinCenter + m_Front * 0.6f + Vector3.up * 0.45f;
            ShotPose("castle_from_hollow", head, house + Vector3.up * 4f, 14f);
            yield return Wait(0.5f);
            yield return Shot("castle_from_hollow");
            var views = new (string name, Vector3 pos, float fov)[]
            {
                ("castle_front", house + front * 30f - Vector3.up * 2f, 50f),
                ("castle_corner", house + (front + side).normalized * 24f - Vector3.up * 3f, 55f),
                ("castle_side", house + side * 26f - Vector3.up * 3f, 55f),
                ("castle_back", house - front * 24f - side * 8f - Vector3.up * 3f, 55f),
                ("castle_low", house + front * 13f + side * 6f - Vector3.up * 6f, 65f),
            };
            foreach (var v in views)
            {
                var pos = v.pos;
                pos.y = Mathf.Max(pos.y, SpookyHollow.GroundHeight(pos.x, pos.z) + 1.6f);
                ShotPose(v.name, pos, house - Vector3.up * 1.5f, v.fov);
                yield return Wait(0.3f);
                yield return Shot(v.name);
            }
            if (hollow != null)
            {
                hollow.TriggerWindowApparition();
                ShotPose("castle_window", house + front * 16f + Vector3.up * 4f, hollow.ApparitionWindow, 22f);
                yield return Wait(2.2f);
                yield return Shot("castle_window");
                ShotPose("castle_window_hollow", head, hollow.ApparitionWindow, 9f);
                yield return Wait(0.6f);
                yield return Shot("castle_window_hollow");
                // The owl on its branch, from the front, the side and below.
                var owl = hollow.OwlPosition;
                var of = hollow.OwlForward;
                var os = Vector3.Cross(Vector3.up, of);
                ShotPose("owl_front", owl + of * 0.9f + Vector3.up * 0.05f, owl - Vector3.up * 0.12f, 40f);
                yield return Wait(0.4f);
                yield return Shot("owl_front");
                ShotPose("owl_side", owl + os * 0.8f + of * 0.25f, owl - Vector3.up * 0.14f, 40f);
                yield return Wait(0.4f);
                yield return Shot("owl_side");
                ShotPose("owl_below", owl + of * 0.55f - Vector3.up * 0.55f, owl - Vector3.up * 0.15f, 45f);
                yield return Wait(0.4f);
                yield return Shot("owl_below");
                ShotPose("owl_from_bench", head, owl, 22f);
                yield return Wait(0.4f);
                yield return Shot("owl_from_bench");
            }
            m_ShotFov = 60f;
            Pose(Front(1.2f, 0.45f));
        }

        float m_ShotFov = 60f;

        /// <summary>
        /// Direct-touch carving with a simulated fingertip: a jittery knife stroke straight across
        /// several lobes (the finger presses on the crests and floats over the grooves), then a lift
        /// that slides sideways, then a quick bounce back onto the skin. Expect one unbroken cut, no
        /// tail from the lift and no second stroke from the bounce.
        /// </summary>
        IEnumerator TouchCheck()
        {
            var pk = m_App.Bench.Pumpkin;
            var shape = pk.Shape;
            float scale = pk.transform.lossyScale.x;
            var center = m_App.FrontUV();
            var rng = new System.Random(7);
            float J() => (float)(rng.NextDouble() - 0.5) * 0.003f; // ±1.5 mm tracking jitter
            // A point 3 mm inside the envelope over the lobe crests (so above the skin in a groove),
            // measured radially like the contact test, as a finger sliding over the ribs would be.
            Vector3 Tip(Vector2 uv, float extraOut = 0f)
            {
                var local = shape.Evaluate(uv.x, uv.y);
                float radius = local.magnitude + shape.RibDip(uv.x, uv.y) + (extraOut - 0.003f) / scale;
                return pk.transform.TransformPoint(local.normalized * radius);
            }
            m_App.Input.Scripted = m_Pointer;
            m_Pointer.Active = true;
            m_Pointer.HasTip = true;
            m_Pointer.Select = false;
            m_Pointer.Ray = new Ray(m_App.Head.transform.position, m_App.Head.transform.forward);
            int before = m_App.Carving.StrokeCount;
            CarvingController.LogStrokes = true;
            // Approach from outside.
            var a = new Vector2(center.x - 0.06f, center.y + 0.02f);
            var b = new Vector2(center.x + 0.06f, center.y + 0.02f);
            for (float t = 0f; t < 0.3f; t += Time.deltaTime)
            {
                m_Pointer.Tip = Tip(a, Mathf.Lerp(0.03f, 0f, t / 0.3f));
                yield return null;
            }
            // Across the lobes, about 12 cm in 1.6 s, with jitter.
            for (float t = 0f; t < 1.6f; t += Time.deltaTime)
            {
                var uv = Vector2.Lerp(a, b, t / 1.6f);
                m_Pointer.Tip = Tip(uv) + new Vector3(J(), J(), J());
                yield return null;
            }
            // Lift off while still sliding sideways (the classic over-carve), only 6 mm out...
            var liftStart = b;
            var liftEnd = b + new Vector2(0.012f, 0f);
            for (float t = 0f; t < 0.08f; t += Time.deltaTime)
            {
                m_Pointer.Tip = Tip(Vector2.Lerp(liftStart, liftEnd, t / 0.08f), 0.009f * t / 0.08f);
                yield return null;
            }
            yield return null;
            int afterStroke = m_App.Carving.StrokeCount;
            // ...and bounce straight back in (an accidental re-touch: should not cut).
            for (float t = 0f; t < 0.2f; t += Time.deltaTime)
            {
                m_Pointer.Tip = Tip(liftEnd, t < 0.06f ? 0.006f : -0.002f);
                yield return null;
            }
            int afterBounce = m_App.Carving.StrokeCount;
            // A deliberate new touch: pull right back, pause, press somewhere else (should cut).
            var again = new Vector2(center.x, center.y - 0.06f);
            for (float t = 0f; t < 0.15f; t += Time.deltaTime)
            {
                m_Pointer.Tip = Tip(liftEnd, 0.04f * t / 0.15f);
                yield return null;
            }
            for (float t = 0f; t < 0.4f; t += Time.deltaTime)
            {
                var uv = Vector2.Lerp(liftEnd, again, t / 0.4f);
                m_Pointer.Tip = Tip(uv, 0.04f);
                yield return null;
            }
            for (float t = 0f; t < 0.3f; t += Time.deltaTime)
            {
                m_Pointer.Tip = Tip(again + new Vector2(0.02f * t / 0.3f, 0f), t < 0.05f ? 0.01f : -0.002f);
                yield return null;
            }
            m_Pointer.Tip = Tip(again, 0.05f);
            yield return Wait(0.4f);
            int afterRetouch = m_App.Carving.StrokeCount;
            Debug.Log($"[Touch] strokes: before={before} afterStroke={afterStroke} afterBounce={afterBounce} afterRetouch={afterRetouch} (expect +1, no change, +1)");
            yield return Wait(0.8f);
            var mid = pk.SurfacePoint(Vector2.Lerp(a, b, 0.5f));
            var n0 = pk.SurfaceNormal(Vector2.Lerp(a, b, 0.5f));
            ShotPose("touch_cut", mid + n0 * 0.22f + Vector3.up * 0.02f, mid, 40f);
            yield return Wait(0.3f);
            yield return Shot("touch_cut");
            m_ShotFov = 60f;
        }

        /// <summary>Carves a stencil, then exports a photo, a 360° GIF and a GLB (day, then lit at night).</summary>
        IEnumerator ShareCheck()
        {
            m_App.TransferStencil(StencilLibrary.Get("classic"));
            while (m_App.Auto.Running) yield return null;
            m_App.AutoCarveCurrent();
            yield return Wait(0.5f);
            while (m_App.Auto.Running) yield return null;
            yield return Wait(1.5f);
            m_App.Panel.ShowTab(CarvingPanel.Tab.Share);
            var pt = m_App.Panel.transform;
            var panelView = pt.position - pt.forward * 0.42f;
            Pose(new Pose(panelView, Quaternion.LookRotation(pt.position - panelView, Vector3.up)));
            yield return Wait(0.5f);
            yield return Shot("share_idle");
            var share = m_App.Share;
            foreach (var (name, start) in new (string, Action)[] { ("photo", share.TakePhoto), ("gif", share.MakeGif), ("model", share.ExportModel) })
            {
                float t0 = Time.realtimeSinceStartup;
                start();
                yield return null;
                while (share.Busy) yield return null;
                Debug.Log($"[Share] {name}: {Time.realtimeSinceStartup - t0:F1}s status='{share.Status}' arg='{share.StatusArg}' failed={share.LastFailed}");
                yield return Wait(1.2f);
                yield return Shot("share_" + name);
            }
            // Lit, at night.
            m_App.ToggleCandle();
            yield return Wait(7f);
            share.TakePhoto();
            yield return null;
            while (share.Busy) yield return null;
            Debug.Log($"[Share] night photo status='{share.Status}' arg='{share.StatusArg}'");
            yield return Wait(1f);
            yield return Shot("share_photo_night");
            Pose(Front(1.2f, 0.45f));
        }

        /// <summary>
        /// Frame pacing during exports (run on the headset): after carving a stencil, runs each
        /// export a few times, day and then lit at night, with no screenshots in between. Logs
        /// "[Perf] BEGIN/END export name" with in-app frame times: the worst frames (index from the
        /// export's start: ms) and how many display intervals were missed.
        /// </summary>
        IEnumerator ExportPerf()
        {
            m_App.TransferStencil(StencilLibrary.Get("classic"));
            while (m_App.Auto.Running) yield return null;
            m_App.AutoCarveCurrent();
            yield return Wait(0.5f);
            while (m_App.Auto.Running) yield return null;
            m_App.Panel.ShowTab(CarvingPanel.Tab.Share);
            var pt = m_App.Panel.transform;
            var panelView = pt.position - pt.forward * 0.42f;
            Pose(new Pose(panelView, Quaternion.LookRotation(pt.position - panelView, Vector3.up)));
            var share = m_App.Share;
            var day = new (string, Action)[]
            {
                ("photo1", share.TakePhoto), ("photo2", share.TakePhoto), ("photo3", share.TakePhoto),
                ("gif", share.MakeGif), ("model1", share.ExportModel), ("model2", share.ExportModel),
            };
            foreach (var (name, start) in day) yield return TimeExport(name, start);
            m_App.ToggleCandle();
            yield return Wait(7f);
            var night = new (string, Action)[]
            {
                ("photoNight1", share.TakePhoto), ("photoNight2", share.TakePhoto),
                ("gifNight", share.MakeGif), ("modelLit", share.ExportModel),
            };
            foreach (var (name, start) in night) yield return TimeExport(name, start);
            // And in Spooky Hollow (also completes a pipeline trace's tour of the app).
            m_App.Environment.SetMode(WorldMode.Immersive);
            yield return Wait(8f);
            foreach (var (name, start) in new (string, Action)[] { ("photoHollow", share.TakePhoto), ("gifHollow", share.MakeGif) })
                yield return TimeExport(name, start);
            m_App.Environment.SetMode(WorldMode.Passthrough);
            yield return Wait(5f);
        }

        IEnumerator TimeExport(string name, Action start)
        {
            var share = m_App.Share;
            yield return new WaitForSecondsRealtime(1.5f);
            // The display interval, from a second of idle frames.
            var idle = new List<float>();
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime)
            {
                yield return null;
                idle.Add(Time.unscaledDeltaTime);
            }
            idle.Sort();
            float interval = idle[idle.Count / 2];
            Debug.Log($"[Perf] BEGIN export {name} t={Time.realtimeSinceStartup:F2}");
            float t0 = Time.realtimeSinceStartup;
            var dts = new List<float>();
            start();
            do
            {
                yield return null;
                dts.Add(Time.unscaledDeltaTime);
            } while (share.Busy);
            float busy = Time.realtimeSinceStartup - t0;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime)
            {
                yield return null;
                dts.Add(Time.unscaledDeltaTime);
            }
            int missed = 0;
            foreach (var dt in dts) missed += Mathf.Max(0, Mathf.RoundToInt(dt / interval) - 1);
            var worst = new List<int>();
            for (int i = 0; i < dts.Count; i++) worst.Add(i);
            worst.Sort((a, b) => dts[b].CompareTo(dts[a]));
            var top = string.Join(" ", worst.GetRange(0, Mathf.Min(4, worst.Count)).ConvertAll(i => $"{i}:{dts[i] * 1000f:F0}"));
            Debug.Log($"[Perf] END export {name} busy={busy:F2}s frames={dts.Count} interval={interval * 1000f:F1}ms missed={missed} worst=[{top}] status='{share.Status}' arg='{share.StatusArg}'");
        }

        /// <summary>
        /// GPU cost in Spooky Hollow (run on the headset): from fixed views, measures a baseline and
        /// then switches suspects off one at a time. Logs "[Perf] BEGIN/END view variant" around each
        /// measurement (pair with the runtime's PxrMetric lines) and an in-app frame-time summary.
        /// </summary>
        IEnumerator PerfCheck()
        {
            var env = m_App.Environment;
            var only = PerfFilter();
            // Passthrough first, from wherever the headset is looking.
            void Policy() => m_App.Platform.SetFoveation(m_App.Environment.Mode == WorldMode.Immersive);
            foreach (var v in new (string name, Action on, Action off)[]
            {
                ("base", null, null),
                ("noFov", () => PicoPlatform.SetFoveation(-1, false), Policy),
            })
                yield return Measure("room", v, only);
            env.SetMode(WorldMode.Immersive);
            yield return Wait(6f);
            var bench = m_App.Bench;
            var c = bench.PumpkinCenter;
            var standBase = bench.transform.position;
            var hollow = FindFirstObjectByType<SpookyHollow>();
            var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            var views = new (string name, Vector3 eye, Vector3 target)[]
            {
                ("pumpkin", c + m_Front * 0.33f, c),
                ("stump", standBase + m_Front * 0.6f + Vector3.up * Mathf.Max(0.25f, bench.PedestalHeight * 0.5f), standBase + Vector3.up * bench.PedestalHeight * 0.5f),
                ("standing", c + m_Front * 0.6f + Vector3.up * 0.45f, c),
                ("away", c + m_Front * 0.6f + Vector3.up * 0.45f, c + m_Front * 6f + Vector3.up * 0.45f),
            };
            List<Renderer> Under(Transform root, Transform except = null)
            {
                var list = new List<Renderer>();
                foreach (var r in root.GetComponentsInChildren<Renderer>())
                    if (r.enabled && (except == null || !r.transform.IsChildOf(except))) list.Add(r);
                return list;
            }
            void Show(List<Renderer> rs, bool on) { foreach (var r in rs) if (r != null) r.enabled = on; }
            var pumpkin = bench.Pumpkin != null ? Under(bench.Pumpkin.transform) : new List<Renderer>();
            var stand = Under(bench.transform, bench.Pumpkin != null ? bench.Pumpkin.transform : null);
            var world = hollow != null ? Under(hollow.transform, hollow.SkyDome) : new List<Renderer>();
            // Parts of the hollow, by the name of their top-level object.
            List<Renderer> Part(params string[] prefixes)
            {
                var list = new List<Renderer>();
                if (hollow == null) return list;
                foreach (Transform child in hollow.transform)
                    foreach (var pre in prefixes)
                        if (child.name.StartsWith(pre)) { list.AddRange(Under(child)); break; }
                return list;
            }
            var mist = Part("GroundMist");
            var flies = Part("Fireflies");
            var ground = Part("Ground");
            var trees = Part("DeadTrees", "HouseTrees", "Owl");
            var patch = Part("PatchPumpkin", "Vines", "Leaves");
            var house = Part("HauntedHouse", "Window");
            var props = Part("Graveyard", "Fence", "LanternPost", "Lantern");
            var sky = Part("SkyDome");
            var sun = m_App.Rig.Sun;
            var variants = new (string name, Action on, Action off)[]
            {
                ("base", null, null),
                ("noPumpkin", () => Show(pumpkin, false), () => Show(pumpkin, true)),
                ("noStand", () => Show(stand, false), () => Show(stand, true)),
                ("noWorld", () => Show(world, false), () => Show(world, true)),
                ("noMist", () => Show(mist, false), () => Show(mist, true)),
                ("noFlies", () => Show(flies, false), () => Show(flies, true)),
                ("noGround", () => Show(ground, false), () => Show(ground, true)),
                ("noTrees", () => Show(trees, false), () => Show(trees, true)),
                ("noPatch", () => Show(patch, false), () => Show(patch, true)),
                ("noHouse", () => Show(house, false), () => Show(house, true)),
                ("noProps", () => Show(props, false), () => Show(props, true)),
                ("noSky", () => Show(sky, false), () => Show(sky, true)),
                ("noShadows", () => sun.shadows = LightShadows.None, () => sun.shadows = LightShadows.Soft),
                ("noMSAA", () => { if (urp != null) urp.msaaSampleCount = 1; }, () => { if (urp != null) urp.msaaSampleCount = 4; }),
                ("res80", () => UnityEngine.XR.XRSettings.eyeTextureResolutionScale = 0.8f, () => UnityEngine.XR.XRSettings.eyeTextureResolutionScale = 1f),
                ("noFov", () => PicoPlatform.SetFoveation(-1, false), Policy),
                ("ffrMed", () => PicoPlatform.SetFoveation(1, false), Policy),
                ("ffrHigh", () => PicoPlatform.SetFoveation(2, false), Policy),
                ("etfrMed", () => PicoPlatform.SetFoveation(1, true), Policy),
                ("etfrHigh", () => PicoPlatform.SetFoveation(2, true), Policy),
            };
            foreach (var view in views)
            {
                PlaceView(view.eye, view.target);
                yield return new WaitForSecondsRealtime(2f);
                foreach (var v in variants) yield return Measure(view.name, v, only);
            }
            RestoreView();
            env.SetMode(WorldMode.Passthrough);
            yield return Wait(3f);
        }

        IEnumerator Measure(string view, (string name, Action on, Action off) v, HashSet<string> only)
        {
            if (only != null && v.name != "base" && !only.Contains(v.name)) yield break;
            v.on?.Invoke();
            yield return new WaitForSecondsRealtime(1.2f);
            Debug.Log($"[Perf] BEGIN {view} {v.name} t={Time.realtimeSinceStartup:F2}");
            float t0 = Time.realtimeSinceStartup;
            int frames = 0;
            while (Time.realtimeSinceStartup - t0 < 5f)
            {
                yield return null;
                frames++;
            }
            float secs = Time.realtimeSinceStartup - t0;
            Debug.Log($"[Perf] END {view} {v.name} fps={frames / secs:F1}");
            v.off?.Invoke();
            yield return new WaitForSecondsRealtime(0.8f);
        }

        /// <summary>Optional "-perfOnly a,b" / intent extra perfOnly to measure a subset.</summary>
        static HashSet<string> PerfFilter()
        {
            string arg = null;
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-perfOnly") arg = args[i + 1];
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var intent = activity.Call<AndroidJavaObject>("getIntent"))
                {
                    var extra = intent.Call<string>("getStringExtra", "perfOnly");
                    if (!string.IsNullOrEmpty(extra)) arg = extra;
                }
            }
            catch (Exception) { }
#endif
            return string.IsNullOrEmpty(arg) ? null : new HashSet<string>(arg.Split(','));
        }

        Pose? m_OriginalOrigin;

        /// <summary>
        /// Puts the eyes at <paramref name="eye"/> facing <paramref name="target"/>. In the Editor the
        /// camera moves; on a headset (immersive only) the XR origin moves and turns around the head,
        /// so only the yaw can be aimed.
        /// </summary>
        void PlaceView(Vector3 eye, Vector3 target)
        {
            if (m_Rig != null)
            {
                Pose(new Pose(eye, Quaternion.LookRotation(target - eye, Vector3.up)));
                return;
            }
            var origin = FindFirstObjectByType<Unity.XR.CoreUtils.XROrigin>();
            if (origin == null) return;
            if (!m_OriginalOrigin.HasValue) m_OriginalOrigin = new Pose(origin.transform.position, origin.transform.rotation);
            var head = m_App.Head.transform;
            var want = Vector3.ProjectOnPlane(target - eye, Vector3.up);
            var have = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (want.sqrMagnitude > 1e-4f && have.sqrMagnitude > 1e-4f)
                origin.transform.RotateAround(head.position, Vector3.up, Vector3.SignedAngle(have, want, Vector3.up));
            origin.transform.position += eye - head.position;
        }

        void RestoreView()
        {
            if (!m_OriginalOrigin.HasValue) return;
            var origin = FindFirstObjectByType<Unity.XR.CoreUtils.XROrigin>();
            if (origin != null) origin.transform.SetPositionAndRotation(m_OriginalOrigin.Value.position, m_OriginalOrigin.Value.rotation);
            m_OriginalOrigin = null;
        }

        void ShotPose(string name, Vector3 pos, Vector3 target, float fov)
        {
            m_ShotFov = fov;
            Pose(new Pose(pos, Quaternion.LookRotation(target - pos, Vector3.up)));
        }

        /// <summary>Fallback-font (Chinese) glyph meshes switched off on visible text: should be none.</summary>
        static void DumpSubMeshes()
        {
            int texts = 0, hidden = 0;
            foreach (var t in FindObjectsByType<TMPro.TextMeshPro>(FindObjectsSortMode.None))
            {
                if (!t.renderer.enabled) continue;
                foreach (var sm in t.GetComponentsInChildren<TMPro.TMP_SubMesh>(false))
                {
                    texts++;
                    if (!sm.renderer.enabled) { hidden++; Debug.Log($"[Checks] hidden glyphs in '{t.text}'"); }
                }
            }
            Debug.Log($"[Checks] fallback glyph meshes: {texts} visible-text sub-meshes, {hidden} hidden");
        }

        /// <summary>Close-ups of where the turntable meets its support, toggling one suspect per shot.</summary>
        IEnumerator ZFightCheck()
        {
            var bench = m_App.Bench;
            var disc = bench.Turntable.Find("Disc").GetComponent<MeshRenderer>();
            var room = GameObject.Find("SimulatedPassthroughRoom");
            MeshRenderer tableTop = null;
            if (room != null)
                foreach (var r in room.GetComponentsInChildren<MeshRenderer>())
                    if (r.name == "TableTop") tableTop = r;
            var sun = RenderSettings.sun;
            var catcher = bench.transform.Find("ShadowCatcher");
            Debug.Log($"[ZFight] disc queue={disc.sharedMaterial.renderQueue} table queue={(tableTop != null ? tableTop.sharedMaterial.renderQueue : -1)} sunShadows={sun?.shadows} camDepthMode={m_App.Head.depthTextureMode}");
            Pose(Front(0.42f, 0.16f, 20f));
            yield return Wait(1.0f);
            yield return Shot("zf_0_base");
            float pattern = disc.sharedMaterial.GetFloat("_Pattern");
            disc.sharedMaterial.SetFloat("_Pattern", 0f);
            yield return Wait(0.2f);
            yield return Shot("zf_1_no_pattern");
            disc.sharedMaterial.SetFloat("_Pattern", pattern);
            var shadows = sun != null ? sun.shadows : LightShadows.None;
            if (sun != null) sun.shadows = LightShadows.None;
            yield return Wait(0.2f);
            yield return Shot("zf_2_no_sun_shadow");
            if (sun != null) sun.shadows = shadows;
            if (tableTop != null) tableTop.enabled = false;
            yield return Wait(0.2f);
            yield return Shot("zf_3_no_tabletop");
            if (tableTop != null) tableTop.enabled = true;
            if (catcher != null) catcher.gameObject.SetActive(false);
            yield return Wait(0.2f);
            yield return Shot("zf_4_no_catcher");
            if (catcher != null) catcher.gameObject.SetActive(true);
            bench.transform.position += Vector3.up * 0.01f;
            yield return Wait(0.2f);
            yield return Shot("zf_5_lift_1cm");
        }

        /// <summary>Close-ups of the other lathe-built props (ghost sheets, floating candles) at night.</summary>
        IEnumerator LatheCheck()
        {
            m_App.Environment.SetNight(true, 0.1f);
            yield return Wait(2.5f);
            foreach (var name in new[] { "Ghost", "FloatingCandle" })
            {
                var t = GameObject.Find(name)?.transform;
                if (t == null) { Debug.LogWarning("[LatheCheck] missing " + name); continue; }
                // Ghost faces are on -Z; candles are round, any side will do.
                var pos = t.position - t.forward * (name == "Ghost" ? 0.75f : 0.35f) + Vector3.up * 0.05f;
                Pose(new Pose(pos, Quaternion.LookRotation(t.position - pos)));
                yield return null;
                yield return Shot("lathe_" + name.ToLowerInvariant());
            }
        }

        /// <summary>Logs every input channel twice a second (drive the emulator's eye/hand input meanwhile).</summary>
        IEnumerator Probe()
        {
            var devices = new List<string>();
            foreach (var d in UnityEngine.InputSystem.InputSystem.devices) devices.Add($"{d.layout}:{d.name}[{string.Join("/", d.usages)}]");
            Debug.Log("[Probe] InputSystem devices: " + string.Join(", ", devices));
            var xr = new List<UnityEngine.XR.InputDevice>();
            UnityEngine.XR.InputDevices.GetDevices(xr);
            var xrNames = new List<string>();
            foreach (var d in xr) xrNames.Add($"{d.name}({d.characteristics})");
            Debug.Log("[Probe] XR devices: " + string.Join(", ", xrNames));
            foreach (var d in xr)
            {
                var usages = new List<UnityEngine.XR.InputFeatureUsage>();
                if (d.TryGetFeatureUsages(usages))
                {
                    var names = new List<string>();
                    foreach (var u in usages) names.Add(u.name);
                    Debug.Log($"[Probe] {d.name} usages: {string.Join(", ", names)}");
                }
            }
            var pico = m_App.Platform as PicoPlatform;
            for (float t = 0f; t < 900f; t += 0.5f)
            {
                var hub = m_App.Input;
                string P(Pointer p) => $"{p.Kind}:{(p.Active ? "on" : "off")}{(p.Select ? "+sel" : "")}{(p.Hover != null ? ">" + ((MonoBehaviour)p.Hover).name : "")}";
                Debug.Log($"[Probe] {pico?.DebugInputReport()} || {P(hub.LeftHand)} {P(hub.RightHand)} {P(hub.LeftController)} {P(hub.RightController)}");
                yield return new WaitForSecondsRealtime(0.5f);
            }
        }

        // ---- Film: the README walkthrough video (editor only) -----------------------------------------
        //   -autopilot film -autopilotCapture <dir>  →  <dir>/frames/frame_#####.jpg (30 fps) + <dir>/stills/*.png

        FrameRecorder m_Recorder;
        Coroutine m_CamMove;

        IEnumerator Film()
        {
            if (m_Rig == null || string.IsNullOrEmpty(m_Spec.CaptureDir))
            {
                Debug.LogWarning("[AutoPilot] film needs the editor and -autopilotCapture");
                yield break;
            }
            m_Recorder = gameObject.AddComponent<FrameRecorder>();
            m_Recorder.WriteFrames = !m_Spec.NoFrames;
            var bench = m_App.Bench;
            // A clean library (the Editor's), spooks and spiders on.
            foreach (var e in new List<LibraryEntry>(m_App.Library.Entries)) m_App.Library.Delete(e);
            m_App.Environment.SetDecorations(true);
            m_App.Environment.SetSpiders(true);
            bench.SpinTo(0f);
            m_App.Panel.ShowTab(CarvingPanel.Tab.Carve);
            Pose(Wide());
            yield return null;
            m_Recorder.Begin(m_App.Head, Path.Combine(m_Spec.CaptureDir, "frames"), 30);
            File.Delete(Path.Combine(m_Spec.CaptureDir, "marks.tsv"));

            // 1. Establishing: glide in to the carving station.
            Mark("intro", "");
            MoveTo(Overview(), 4f);
            yield return Wait(4.3f);

            // 2. The 1.1 hand tools: marker regions, the sawing knife, a region-bound gouge, an
            //    angled drill, and the tray the tools snap back into.
            yield return FilmTools();
            yield return Wait(0.4f);
            // Give the turntable a flick to show the work off.
            Mark("spin", "");
            MoveTo(Front(0.78f, 0.28f, 0f), 1.4f);
            bench.Nudge(240f);
            yield return Wait(2.6f);

            // 3. Seven kinds of pumpkin, then a photo design carved into one.
            yield return FilmKinds();
            yield return FilmPhoto();

            // 4. Stencils: a fresh pumpkin, pick a classic pattern on the panel.
            MoveTo(Overview(), 1.2f);
            yield return Wait(0.6f);
            m_App.NewPumpkin();
            bench.SpinTo(0f);
            yield return Wait(1.0f);
            m_App.Panel.ShowTab(CarvingPanel.Tab.Stencils);
            Mark("stencils", "Or pick one of eight classic stencils");
            MoveTo(PanelView(0.4f), 1.3f);
            yield return Wait(1.6f);
            m_App.Panel.StencilCards[0].SimulateClick();
            yield return Wait(0.4f);
            Still("05_panel_stencils");
            yield return Wait(0.5f);
            MoveTo(Front(0.55f, 0.17f, -12f), 1.4f);
            yield return Wait(1.6f);

            // 4. Auto-Carve, orbiting slowly as the pieces pop out.
            Mark("autocarve", "...and let Auto-Carve follow the pattern");
            Orbit(0.55f, 0.6f, 0.17f, 0.2f, -12f, 22f, 8.5f);
            m_App.Panel.AutoButton.SimulateClick();
            yield return Wait(3.4f);
            Still("06_autocarve");
            float guard = 0f;
            while (m_App.Auto.Running && guard < 15f) { guard += Time.deltaTime; yield return null; }
            yield return Wait(1.2f);

            // 5. The Library: save it, and show saved pumpkins beside the station.
            yield return FilmLibrary();

            // 6. Light it up: lid, candle, nightfall.
            Mark("lightup", "Light it up: a lid, a candle, and the room turns to night");
            m_App.Panel.ShowTab(CarvingPanel.Tab.Light);
            MoveTo(Front(0.95f, 0.34f, 18f), 1.2f);
            yield return Wait(1.3f);
            m_App.Panel.LightButton.SimulateClick();
            Orbit(0.95f, 0.62f, 0.34f, 0.14f, 18f, 4f, 6.5f);
            guard = 0f;
            while (bench.Busy && guard < 15f) { guard += Time.deltaTime; yield return null; }
            yield return Wait(1.2f);
            Still("01_hero_lantern");

            // 6. Flame colours, picked on the panel: each button glows in its own colour as you
            //    look at it.
            MoveTo(PanelAndPumpkin(0.62f), 1.3f);
            yield return Wait(1.5f);
            Mark("flames", "Five flame colours, each glowing as you look at it");
            var flames = m_App.Panel.FlameButtons;
            foreach (var i in new[] { 1, 3, 4, 2 })
            {
                yield return Press(flames[i], 0.75f, i == 2 ? "08b_flame_hover" : null);
                yield return Wait(0.75f);
            }
            ReleasePointer();
            MoveTo(Front(0.5f, 0.1f, 0f), 1.0f);
            yield return Wait(1.3f);
            Still("08_flame_witchy");
            bench.Nudge(150f);
            yield return Wait(1.6f);

            // 7. Share: a photo, a 360° GIF, then the 3D model turning in the preview.
            m_App.SetFlameStyle(FlameStyle.Classic);
            m_App.Panel.ShowTab(CarvingPanel.Tab.Share);
            MoveTo(PanelAndPumpkin(0.5f, 0.62f), 1.4f);
            yield return Wait(1.6f);
            Mark("share", "Share a photo, a smooth 360° GIF or a 3D model");
            var share = m_App.Share;
            yield return Press(m_App.Panel.PhotoButton, 0.6f);
            guard = 0f;
            while (share.Busy && guard < 10f) { guard += Time.deltaTime; yield return null; }
            yield return Wait(1.4f);
            Still("12_share_photo");
            CopyLatestExport(".jpg");
            yield return Press(m_App.Panel.GifButton, 0.6f);
            yield return Wait(1.2f);
            Still("12b_share_filming");
            guard = 0f;
            while (share.Busy && guard < 15f) { guard += Time.deltaTime; yield return null; }
            yield return Wait(1.0f);
            CopyLatestExport(".gif");
            yield return Press(m_App.Panel.ModelButton, 0.6f);
            ReleasePointer();
            guard = 0f;
            while (share.Busy && guard < 15f) { guard += Time.deltaTime; yield return null; }
            CopyLatestExport(".glb");
            var pv = m_App.Panel.SharePreview;
            var close = pv.position - pv.forward * 0.24f + pv.right * 0.05f;
            MoveTo(new Pose(close, Quaternion.LookRotation(pv.position - close, Vector3.up)), 1.4f);
            yield return Wait(1.6f);
            // The still as the carving swings round towards you.
            guard = 0f;
            while (guard < 10f && (m_App.Panel.ModelPreviewTurn < 335f || m_App.Panel.ModelPreviewTurn > 345f)) { guard += Time.deltaTime; yield return null; }
            Still("13_share_model");
            yield return Wait(1.6f);

            // 9. The relit room: projected face, floating candles, ghosts and bats.
            Mark("night", "");
            MoveTo(Wide(), 2.6f);
            yield return Wait(3.2f);
            Still("07_night_room");

            // 9. Step through the portal into Spooky Hollow.
            m_App.Panel.ShowTab(CarvingPanel.Tab.World);
            MoveTo(Front(1.3f, 0.5f, 10f), 1.5f);
            yield return Wait(1.6f);
            Mark("portal", "Step through the portal into Spooky Hollow");
            m_App.Environment.SetMode(WorldMode.Immersive);
            Orbit(1.3f, 1.65f, 0.5f, 0.62f, 10f, 0f, 4.5f);
            yield return Wait(1.9f);
            Still("09_portal");
            yield return Wait(2.8f);

            m_App.Panel.gameObject.SetActive(false); // it would chase the orbiting camera
            Mark("hollow", "Spooky Hollow");
            Orbit(1.0f, 0.85f, 0.34f, 0.26f, 0f, 150f, 8f);
            yield return Wait(4.2f);
            Still("10_hollow");
            yield return Wait(4.0f);
            yield return FilmHollowNew();

            // 10. The haunted manor on the hill: a light sputters on in a window, and a figure
            //     slides into view. Then the owl on its branch.
            var hollow = FindFirstObjectByType<SpookyHollow>();
            if (hollow != null)
            {
                var eye = bench.PumpkinCenter + m_Front * 0.6f + Vector3.up * 0.45f;
                var house = hollow.HouseCenter + Vector3.up * 4f;
                Mark("manor", "A haunted manor on the hill. Watch the window...");
                m_Recorder.FieldOfView = 18f;
                Pose(new Pose(eye, Quaternion.LookRotation(house - eye)));
                Glide(new Pose(eye, Quaternion.LookRotation(house + Vector3.up * 0.5f - eye)), 15f, 2.2f);
                yield return Wait(2.0f);
                Still("14_manor");
                // Closer, in front of the house, as a light sputters on and a figure slides in.
                hollow.TriggerWindowApparition();
                var w0 = hollow.HouseCenter + hollow.HouseFront * 17f + Vector3.up * 4f;
                m_Recorder.FieldOfView = 26f;
                Pose(new Pose(w0, Quaternion.LookRotation(hollow.ApparitionWindow - w0)));
                Glide(new Pose(w0, Quaternion.LookRotation(hollow.ApparitionWindow - w0)), 17f, 3.6f);
                yield return Wait(3.1f);
                Still("15_apparition");
                yield return Wait(2.0f);

                // The owl on its branch, talons round the bark.
                var owl = hollow.OwlPosition;
                var of = hollow.OwlForward;
                Mark("owl", "The owl, perched on its branch");
                m_Recorder.FieldOfView = 42f;
                var o0 = owl + of * 0.9f + Vector3.up * 0.05f;
                var look = owl - Vector3.up * 0.12f;
                Pose(new Pose(o0, Quaternion.LookRotation(look - o0)));
                Glide(new Pose(o0, Quaternion.LookRotation(look - o0)), 34f, 3.6f);
                yield return Wait(2.2f);
                Still("16_owl");
                yield return Wait(1.6f);
                m_Recorder.FieldOfView = 50f;
            }

            var c = bench.PumpkinCenter;
            var skyPos = c + m_Front * 0.6f + Vector3.up * 0.4f;
            Mark("sky", "");
            Pose(Front(1.0f, 0.3f, 150f));
            MoveTo(new Pose(skyPos, Quaternion.LookRotation(new Vector3(-0.2f, 0.45f, 0f) + -m_Front)), 2.5f);
            yield return Wait(3.0f);
            Still("11_hollow_sky");

            // 11. Home again, and the whole kit in Simplified Chinese.
            m_App.Panel.gameObject.SetActive(true);
            Mark("home", "");
            MoveTo(Front(1.2f, 0.45f), 1.5f);
            yield return Wait(1.6f);
            m_App.Environment.SetMode(WorldMode.Passthrough);
            yield return Wait(3.0f);
            m_App.Environment.SetNight(false, 1.5f);
            MoveTo(PanelView(0.42f), 1.6f);
            yield return Wait(2.0f);
            Mark("lang", "English or Simplified Chinese");
            yield return Press(m_App.Panel.LanguageButton, 0.7f);
            ReleasePointer();
            yield return Wait(1.8f);
            Still("17_panel_zh");
            yield return Wait(0.6f);
            MoveTo(Overview(), 2.5f);
            yield return Wait(3.0f);
            m_Recorder.End();
            Loc.Set(Language.English);
            Debug.Log($"[AutoPilot] film frames={m_Recorder.Frames}");
        }

        /// <summary>Notes where a segment starts (frame number and on-screen caption) for make-media.sh.</summary>
        void Mark(string name, string caption)
        {
            if (m_Recorder == null) return;
            File.AppendAllText(Path.Combine(m_Spec.CaptureDir, "marks.tsv"), $"{m_Recorder.Frames}\t{name}\t{caption}\n");
        }

        /// <summary>Looks at a panel button for a moment (so it lights up), then pinches it.</summary>
        IEnumerator Press(UIButton3D button, float hover, string stillBeforeClick = null)
        {
            m_App.Input.Scripted = m_Pointer;
            m_Pointer.Active = true;
            m_Pointer.Select = false;
            for (float t = 0f; t < hover; t += Time.deltaTime)
            {
                AimAt(button.transform.position);
                yield return null;
            }
            if (stillBeforeClick != null) Still(stillBeforeClick);
            m_Pointer.Select = true;
            yield return null;
            yield return null;
            m_Pointer.Select = false;
            yield return null;
        }

        void ReleasePointer()
        {
            m_Pointer.Select = false;
            m_Pointer.Active = false;
            m_App.Input.Scripted = null;
        }

        /// <summary>The panel and the pumpkin together, from the viewer's side.</summary>
        Pose PanelAndPumpkin(float dist, float towardsPanel = 0.45f)
        {
            var p = m_App.Panel.transform;
            var mid = Vector3.Lerp(m_App.Bench.PumpkinCenter, p.position, towardsPanel);
            var back = -p.forward + m_Front;
            back.y = 0f;
            var pos = mid + back.normalized * dist + Vector3.up * 0.06f;
            return new Pose(pos, Quaternion.LookRotation(mid - pos, Vector3.up));
        }

        /// <summary>Like MoveTo, easing the film camera's field of view along the way.</summary>
        void Glide(Pose to, float fov, float seconds)
        {
            var head = m_App.Head.transform;
            var from = new Pose(head.position, head.rotation);
            float fov0 = m_Recorder != null ? m_Recorder.FieldOfView : fov;
            CamPath(t =>
            {
                float e = MathUtil.EaseInOutCubic(t);
                if (m_Recorder != null) m_Recorder.FieldOfView = Mathf.Lerp(fov0, fov, e);
                return new Pose(Vector3.Lerp(from.position, to.position, e), Quaternion.Slerp(from.rotation, to.rotation, e));
            }, seconds);
        }

        /// <summary>Copies the newest export of a kind from the Editor's Exports folder into the capture.</summary>
        void CopyLatestExport(string ext)
        {
            var dir = Path.Combine(Application.dataPath, "..", "Exports");
            if (!Directory.Exists(dir)) return;
            string latest = null;
            var when = DateTime.MinValue;
            foreach (var f in Directory.GetFiles(dir, "*" + ext))
            {
                var t = File.GetLastWriteTimeUtc(f);
                if (t > when) { when = t; latest = f; }
            }
            if (latest == null) return;
            var outDir = Path.Combine(m_Spec.CaptureDir, "exports");
            Directory.CreateDirectory(outDir);
            File.Copy(latest, Path.Combine(outDir, "share" + ext), true);
        }

        void Still(string name) =>
            m_Recorder?.Still(Path.Combine(m_Spec.CaptureDir, "stills", name + ".png"), m_Spec.StillWidth, m_Spec.StillHeight);

        Pose PanelView(float dist)
        {
            var pt = m_App.Panel.transform;
            var pos = pt.position - pt.forward * dist;
            return new Pose(pos, Quaternion.LookRotation(pt.position - pos, Vector3.up));
        }

        void CamPath(Func<float, Pose> path, float seconds)
        {
            if (m_CamMove != null) StopCoroutine(m_CamMove);
            m_CamMove = StartCoroutine(RunCamPath(path, seconds));
        }

        IEnumerator RunCamPath(Func<float, Pose> path, float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                Pose(path(t / seconds));
                yield return null;
            }
            Pose(path(1f));
            m_CamMove = null;
        }

        void MoveTo(Pose to, float seconds)
        {
            var head = m_App.Head.transform;
            var from = new Pose(head.position, head.rotation);
            CamPath(t =>
            {
                float e = MathUtil.EaseInOutCubic(t);
                return new Pose(Vector3.Lerp(from.position, to.position, e), Quaternion.Slerp(from.rotation, to.rotation, e));
            }, seconds);
        }

        /// <summary>Drift around the pumpkin, always looking at it (yaw in degrees from the front).</summary>
        void Orbit(float dist0, float dist1, float h0, float h1, float yaw0, float yaw1, float seconds)
        {
            CamPath(t =>
            {
                float e = Mathf.SmoothStep(0f, 1f, t);
                return Front(Mathf.Lerp(dist0, dist1, e), Mathf.Lerp(h0, h1, e), Mathf.Lerp(yaw0, yaw1, e));
            }, seconds);
        }

        /// <summary>Draws every detected plane outline over the passthrough to validate MR frames.</summary>
        IEnumerator PlaneDebug()
        {
            var root = new GameObject("PlaneDebug").transform;
            var mat = PumpkinAssets.NewMaterial("PumpkinCarving/Unlit", "PlaneDebug");
            mat.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
            foreach (var s in m_App.Platform.Surfaces)
            {
                if (s.Vertices == null || s.Vertices.Length < 2) continue;
                var c = s.Kind == SurfaceKind.Table ? Color.yellow : s.Kind == SurfaceKind.Floor ? Color.green : s.Kind == SurfaceKind.Wall ? Color.cyan : Color.magenta;
                var go = new GameObject("Outline");
                go.transform.SetParent(root, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = false;
                lr.loop = true;
                lr.widthMultiplier = 0.012f;
                lr.positionCount = s.Vertices.Length;
                lr.SetPositions(s.Vertices);
                lr.sharedMaterial = mat;
                lr.startColor = lr.endColor = c;
            }
            yield return Wait(1f);
            yield return Shot("planes_with_bench");
            m_App.Bench.gameObject.SetActive(false);
            m_App.Panel.gameObject.SetActive(false);
            yield return Wait(1f);
            yield return Shot("planes_only");
            m_App.Bench.gameObject.SetActive(true);
            m_App.Panel.gameObject.SetActive(true);
            Destroy(root.gameObject);
        }

        IEnumerator StencilGallery()
        {
            Pose(Front(0.62f, 0.2f));
            foreach (var d in StencilLibrary.All)
            {
                m_App.NewPumpkin();
                yield return Wait(0.8f);
                m_App.TransferStencil(d);
                yield return Wait(1.2f);
                m_App.AutoCarveCurrent();
                yield return Wait(0.5f);
                m_App.Auto.Skip();
                float guard = 0f;
                while (m_App.Auto.Running && guard < 20f) { guard += Time.deltaTime; yield return null; }
                yield return Wait(1.0f);
                yield return Shot("gallery_" + d.Id);
            }
        }

        // ---- Scripted input --------------------------------------------------------------------------------

        IEnumerator Stroke(List<Vector2> uvs, float seconds)
        {
            var pk = m_App.Bench.Pumpkin;
            m_App.Input.Scripted = m_Pointer;
            m_Pointer.Active = true;
            m_Pointer.Select = false;
            AimAt(pk.SurfacePoint(uvs[0]));
            yield return null;
            yield return null;
            float t = 0f;
            while (t < seconds)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / seconds) * (uvs.Count - 1);
                int i = Mathf.Min((int)k, uvs.Count - 2);
                var uv = Vector2.Lerp(uvs[i], new Vector2(uvs[i].x + MathUtil.WrapDelta(uvs[i + 1].x - uvs[i].x), uvs[i + 1].y), k - i);
                AimAt(pk.SurfacePoint(uv));
                m_Pointer.Select = true;
                yield return null;
            }
            m_Pointer.Select = false;
            yield return null;
            yield return null;
        }

        IEnumerator Tap(Vector2 uv)
        {
            var pk = m_App.Bench.Pumpkin;
            m_App.Input.Scripted = m_Pointer;
            m_Pointer.Active = true;
            AimAt(pk.SurfacePoint(uv));
            m_Pointer.Select = false;
            yield return null;
            m_Pointer.Select = true;
            yield return null;
            yield return null;
            m_Pointer.Select = false;
            yield return Wait(0.35f);
        }

        void AimAt(Vector3 world)
        {
            var o = m_App.Head.transform.position;
            m_Pointer.Ray = new Ray(o, (world - o).normalized);
            m_Pointer.DragAnchor = o + m_Pointer.Ray.direction * 0.5f;
        }

        // ---- Camera poses (editor) ---------------------------------------------------------------------

        Pose Front(float dist, float height, float yawDeg = 0f)
        {
            var c = m_App.Bench.PumpkinCenter;
            var dir = Quaternion.Euler(0f, yawDeg, 0f) * m_Front;
            var pos = c + dir * dist + Vector3.up * height;
            return new Pose(pos, Quaternion.LookRotation(c + Vector3.up * 0.01f - pos));
        }

        Pose Overview()
        {
            var c = m_App.Bench.PumpkinCenter;
            var right = Vector3.Cross(Vector3.up, -m_Front);
            // The pumpkin and, on its right, the panel above the tool tray.
            var pos = c + m_Front * 0.95f + right * 0.05f + Vector3.up * 0.42f;
            var target = c + right * 0.17f + Vector3.up * 0.04f;
            return new Pose(pos, Quaternion.LookRotation(target - pos));
        }

        Pose Wide()
        {
            var c = m_App.Bench.PumpkinCenter;
            var right = Vector3.Cross(Vector3.up, -m_Front);
            var pos = c + m_Front * 1.7f + right * 0.6f + Vector3.up * 0.75f;
            return new Pose(pos, Quaternion.LookRotation(c - right * 0.15f - pos));
        }

        Quaternion? m_OriginalRigRotation;

        void Pose(Pose p)
        {
            if (m_Rig != null)
            {
                m_App.Head.transform.SetPositionAndRotation(p.position, p.rotation);
                return;
            }
            // On a device the user's head is the camera. In the immersive world we can turn the
            // rig around the head instead, so captures still look around the hollow.
            if (m_App.Environment == null || m_App.Environment.Mode != WorldMode.Immersive) return;
            var origin = FindFirstObjectByType<Unity.XR.CoreUtils.XROrigin>();
            if (origin == null) return;
            if (!m_OriginalRigRotation.HasValue) m_OriginalRigRotation = origin.transform.rotation;
            var head = m_App.Head.transform;
            var want = Vector3.ProjectOnPlane(p.rotation * Vector3.forward, Vector3.up);
            var have = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (want.sqrMagnitude < 1e-4f || have.sqrMagnitude < 1e-4f) return;
            origin.transform.RotateAround(head.position, Vector3.up, Vector3.SignedAngle(have, want, Vector3.up));
        }

        void RestoreRig()
        {
            if (!m_OriginalRigRotation.HasValue) return;
            var origin = FindFirstObjectByType<Unity.XR.CoreUtils.XROrigin>();
            if (origin != null)
            {
                var head = m_App.Head.transform.position;
                var delta = m_OriginalRigRotation.Value * Quaternion.Inverse(origin.transform.rotation);
                delta.ToAngleAxis(out float ang, out var axis);
                if (axis.y < 0f) ang = -ang;
                origin.transform.RotateAround(head, Vector3.up, ang);
            }
            m_OriginalRigRotation = null;
        }

        /// <summary>Angle shot: move the camera in the editor; spin the turntable on a device.</summary>
        void Angle(float dist, float height, float yaw)
        {
            if (m_Rig != null) Pose(Front(dist, height, yaw));
            else m_App.Bench.SpinTo(-yaw);
        }

        IEnumerator Wait(float s)
        {
            float t = 0f;
            while (t < s * m_Spec.Pace) { t += Time.deltaTime; yield return null; }
        }

        /// <summary>Capture point. On a device the screenshot is taken externally (adb), so hold still briefly.</summary>
        IEnumerator Shot(string name)
        {
            Step(name);
            // The emulator's screen capture trails the app by a couple of seconds.
            if (m_Rig == null) yield return new WaitForSecondsRealtime(3.0f);
        }

        static Camera s_MonoCam;

        /// <summary>
        /// On a headset the XR camera can't be pointed at a texture, so a mono camera copies its pose
        /// and settings for the shot (passthrough isn't in it: the room comes out black).
        /// </summary>
        static void CaptureMono(Camera head, string path, float fov)
        {
            if (s_MonoCam == null)
            {
                var go = new GameObject("CaptureCamera");
                s_MonoCam = go.AddComponent<Camera>();
                s_MonoCam.enabled = false;
                s_MonoCam.stereoTargetEye = StereoTargetEyeMask.None;
                var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
                data.renderPostProcessing = false;
                data.renderShadows = true;
                // As the export camera: the depth/colour copy passes came out solid magenta on the
                // emulator's Vulkan for this non-XR camera.
                data.requiresDepthOption = UnityEngine.Rendering.Universal.CameraOverrideOption.Off;
                data.requiresColorOption = UnityEngine.Rendering.Universal.CameraOverrideOption.Off;
                data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.None;
            }
            // Only what the shot needs from the head camera, as the export camera does: a full
            // CopyFrom (HDR and all) came out solid magenta on the emulator's Vulkan.
            s_MonoCam.cullingMask = head.cullingMask;
            s_MonoCam.clearFlags = head.clearFlags;
            s_MonoCam.backgroundColor = head.backgroundColor;
            s_MonoCam.nearClipPlane = head.nearClipPlane;
            s_MonoCam.farClipPlane = head.farClipPlane;
            s_MonoCam.allowHDR = false;
            s_MonoCam.allowMSAA = true;
            s_MonoCam.stereoTargetEye = StereoTargetEyeMask.None;
            s_MonoCam.enabled = false;
            s_MonoCam.transform.SetPositionAndRotation(head.transform.position, head.transform.rotation);
            s_MonoCam.fieldOfView = fov;
            const int w = 1280, h = 960;
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB, 4);
            s_MonoCam.aspect = w / (float)h;
            s_MonoCam.targetTexture = rt;
            var request = new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            if (UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(s_MonoCam, request)) UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(s_MonoCam, request);
            else s_MonoCam.Render();
            s_MonoCam.targetTexture = null;
            // Resolve the MSAA target first (as the exports do): reading it directly gave solid
            // magenta on the emulator's Vulkan.
            var flat = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB, 1);
            Graphics.Blit(rt, flat);
            var active = RenderTexture.active;
            RenderTexture.active = flat;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(flat);
            RenderTexture.ReleaseTemporary(rt);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Destroy(tex);
        }

        /// <summary>Saves what <paramref name="cam"/> sees into the launch's capture folder (used before the autopilot starts).</summary>
        /// <param name="subject">For the film, what to centre the still on (the camera turns to it for the shot).</param>
        public static void Capture(Camera cam, string name, Transform subject = null)
        {
            var spec = FromLaunchArgs();
            if (spec?.CaptureDir == null || cam == null) return;
            Directory.CreateDirectory(spec.CaptureDir);
            if (!Application.isEditor)
            {
                CaptureMono(cam, Path.Combine(spec.CaptureDir, name + ".png"), 60f);
                return;
            }
            // For the film, a 16:9 still that matches its frames.
            bool film = spec.Scenario == "film";
            int w = film ? 2560 : 1600, h = film ? 1440 : 1200;
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB, 4);
            var prev = cam.targetTexture;
            float fov = cam.fieldOfView;
            var rot = cam.transform.rotation;
            if (film && subject != null) cam.transform.rotation = Quaternion.LookRotation(subject.position - cam.transform.position, Vector3.up);
            cam.fieldOfView = film ? 34f : 60f;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = prev;
            cam.fieldOfView = fov;
            cam.transform.rotation = rot;
            var active = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(rt);
            var path = film ? Path.Combine(spec.CaptureDir, "stills", "00_" + name + ".png") : Path.Combine(spec.CaptureDir, name + ".png");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Destroy(tex);
        }

        void Step(string name)
        {
            var b = m_App.Bench;
            Debug.Log($"[AutoPilot] STEP {name} t={Time.time:F1} head={m_App.Head.transform.position}/{m_App.Head.transform.eulerAngles.y:F0} bench={b.transform.position}/{b.transform.eulerAngles.y:F0} front={m_App.FrontUV()}");
            if (string.IsNullOrEmpty(m_Spec.CaptureDir) || name == "DONE") return;
            if (m_Rig == null)
            {
                CaptureMono(m_App.Head, Path.Combine(m_Spec.CaptureDir, name + ".png"), m_ShotFov);
                return;
            }
            var cam = m_App.Head;
            const int w = 1600, h = 1200;
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB, 4);
            var prev = cam.targetTexture;
            float fov = cam.fieldOfView;
            cam.fieldOfView = m_ShotFov;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = prev;
            cam.fieldOfView = fov;
            var active = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(m_Spec.CaptureDir, name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
        }
    }
}
