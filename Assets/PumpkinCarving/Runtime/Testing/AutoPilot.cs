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
    public sealed class AutoPilot : MonoBehaviour
    {
        public sealed class Spec
        {
            public string Scenario = "tour";
            public string CaptureDir;
            public bool Quit;
            public float Pace = 1f;
        }

        PumpkinApp m_App;
        Spec m_Spec;
        readonly Pointer m_Pointer = new Pointer(PointerKind.Mouse);
        EditorCameraRig m_Rig;
        Vector3 m_Front;   // horizontal direction from the pumpkin towards the viewer

        public static Spec FromLaunchArgs()
        {
            string scenario = null, capture = null;
            bool quit = false;
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-autopilot" && i + 1 < args.Length) scenario = args[i + 1];
                if (args[i] == "-autopilotCapture" && i + 1 < args.Length) capture = args[i + 1];
                if (args[i] == "-autopilotQuit") quit = true;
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
                }
            }
            catch (Exception e) { Debug.LogWarning("[AutoPilot] intent read failed: " + e.Message); }
#endif
            if (string.IsNullOrEmpty(scenario)) return null;
            return new Spec { Scenario = scenario, CaptureDir = capture, Quit = quit };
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
                case "lit": yield return StencilTour(); break;
                case "probe": yield return Probe(); break;
                case "zfight": yield return ZFightCheck(); break;
                case "lathes": yield return LatheCheck(); break;
                case "checks": yield return Checks(); break;
                default:
                    yield return PanelTour();
                    yield return CarveTour();
                    yield return StencilTour();
                    yield return HollowTour();
                    break;
            }
            Step("DONE");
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
            var bench = m_App.Bench;
            bench.SpinTo(0f);
            m_App.Panel.ShowTab(CarvingPanel.Tab.Carve);
            Pose(Wide());
            yield return null;
            m_Recorder.Begin(m_App.Head, Path.Combine(m_Spec.CaptureDir, "frames"), 30);

            // 1. Establishing: glide in to the carving station.
            MoveTo(Overview(), 4f);
            yield return Wait(4.3f);

            // 2. Freehand carving with each tool while the camera drifts around the front.
            Pose(Front(0.62f, 0.2f, -18f));
            var pk = bench.Pumpkin;
            var center = m_App.FrontUV();
            Orbit(0.62f, 0.5f, 0.2f, 0.14f, -18f, 10f, 10.5f);
            m_App.Carving.SelectTool(CarveTool.Knife);
            var circle = new List<Vector2>();
            for (int i = 0; i <= 48; i++)
            {
                float a = i / 48f * MathUtil.TwoPi;
                circle.Add(pk.Shape.DesignToUV(new Vector2(-0.055f + Mathf.Cos(a) * 0.024f, 0.03f + Mathf.Sin(a) * 0.024f), center));
            }
            yield return Stroke(circle, 2.0f);
            yield return Wait(0.9f);
            Still("02_knife_pop");
            yield return Wait(0.4f);
            m_App.Carving.SelectTool(CarveTool.Gouge);
            var zig = new List<Vector2>();
            for (int i = 0; i <= 40; i++)
            {
                float t = i / 40f;
                zig.Add(pk.Shape.DesignToUV(new Vector2(0.02f + t * 0.06f, 0.045f + Mathf.Sin(t * 12f) * 0.012f), center));
            }
            yield return Stroke(zig, 1.4f);
            m_App.Carving.SelectTool(CarveTool.Etcher);
            var spiral = new List<Vector2>();
            for (int i = 0; i <= 80; i++)
            {
                float t = i / 80f;
                float a = t * 4f * Mathf.PI;
                spiral.Add(pk.Shape.DesignToUV(new Vector2(0.05f + Mathf.Cos(a) * 0.028f * t, -0.03f + Mathf.Sin(a) * 0.028f * t), center));
            }
            yield return Stroke(spiral, 1.6f);
            m_App.Carving.SelectTool(CarveTool.Drill);
            for (int i = 0; i < 3; i++)
                yield return Tap(pk.Shape.DesignToUV(new Vector2(-0.07f + i * 0.022f, -0.045f), center));
            m_App.Carving.SelectTool(CarveTool.Stamp);
            m_App.Carving.SelectStamp(StampShape.Star);
            yield return Tap(pk.Shape.DesignToUV(new Vector2(-0.01f, -0.035f), center));
            m_App.Carving.SelectStamp(StampShape.Bat);
            yield return Tap(pk.Shape.DesignToUV(new Vector2(-0.005f, 0.075f), center));
            m_App.Carving.SelectTool(CarveTool.Knife);
            // Put the tool down so it doesn't hover in the pumpkin for the rest of the film.
            m_Pointer.Select = false;
            m_Pointer.Active = false;
            m_App.Input.Scripted = null;
            yield return Wait(0.6f);
            // Give the turntable a flick to show the work off.
            MoveTo(Front(0.78f, 0.28f, 0f), 1.4f);
            bench.Nudge(240f);
            yield return Wait(2.6f);

            // 3. Stencils: a fresh pumpkin, pick a classic pattern on the panel.
            MoveTo(Overview(), 1.2f);
            yield return Wait(0.6f);
            m_App.NewPumpkin();
            bench.SpinTo(0f);
            yield return Wait(1.0f);
            m_App.Panel.ShowTab(CarvingPanel.Tab.Stencils);
            MoveTo(PanelView(0.4f), 1.3f);
            yield return Wait(1.6f);
            m_App.Panel.StencilCards[0].SimulateClick();
            yield return Wait(0.4f);
            Still("05_panel_stencils");
            yield return Wait(0.5f);
            MoveTo(Front(0.55f, 0.17f, -12f), 1.4f);
            yield return Wait(1.6f);

            // 4. Auto-Carve, orbiting slowly as the pieces pop out.
            Orbit(0.55f, 0.6f, 0.17f, 0.2f, -12f, 22f, 8.5f);
            m_App.Panel.AutoButton.SimulateClick();
            yield return Wait(3.4f);
            Still("06_autocarve");
            float guard = 0f;
            while (m_App.Auto.Running && guard < 15f) { guard += Time.deltaTime; yield return null; }
            yield return Wait(1.2f);

            // 5. Light it up: lid, candle, nightfall.
            m_App.Panel.ShowTab(CarvingPanel.Tab.Light);
            MoveTo(Front(0.95f, 0.34f, 18f), 1.2f);
            yield return Wait(1.3f);
            m_App.Panel.LightButton.SimulateClick();
            Orbit(0.95f, 0.62f, 0.34f, 0.14f, 18f, 4f, 6.5f);
            guard = 0f;
            while (bench.Busy && guard < 15f) { guard += Time.deltaTime; yield return null; }
            yield return Wait(1.2f);
            Still("01_hero_lantern");

            // 6. Flame colours while it spins.
            MoveTo(Front(0.5f, 0.1f, 0f), 1.0f);
            yield return Wait(1.1f);
            foreach (var style in new[] { FlameStyle.Ghostly, FlameStyle.Witchy, FlameStyle.Bloodmoon, FlameStyle.Classic })
            {
                m_App.SetFlameStyle(style);
                yield return Wait(1.3f);
                if (style == FlameStyle.Witchy) Still("08_flame_witchy");
            }
            bench.Nudge(150f);
            yield return Wait(1.6f);

            // 7. The relit room: projected face, floating candles, ghosts and bats.
            MoveTo(Wide(), 2.6f);
            yield return Wait(3.2f);
            Still("07_night_room");

            // 8. Step through the portal into Spooky Hollow.
            m_App.Panel.ShowTab(CarvingPanel.Tab.World);
            MoveTo(Front(1.3f, 0.5f, 10f), 1.5f);
            yield return Wait(1.6f);
            m_App.Environment.SetMode(WorldMode.Immersive);
            Orbit(1.3f, 1.65f, 0.5f, 0.62f, 10f, 0f, 4.5f);
            yield return Wait(1.9f);
            Still("09_portal");
            yield return Wait(2.8f);

            m_App.Panel.gameObject.SetActive(false); // it would chase the orbiting camera
            Orbit(1.0f, 0.85f, 0.34f, 0.26f, 0f, 150f, 8f);
            yield return Wait(4.2f);
            Still("10_hollow");
            yield return Wait(4.0f);
            var c = bench.PumpkinCenter;
            var skyPos = c + m_Front * 0.6f + Vector3.up * 0.4f;
            MoveTo(new Pose(skyPos, Quaternion.LookRotation(new Vector3(-0.2f, 0.45f, 0f) + -m_Front)), 2.5f);
            yield return Wait(3.0f);
            Still("11_hollow_sky");

            // 9. Home again.
            m_App.Panel.gameObject.SetActive(true);
            MoveTo(Front(1.2f, 0.45f), 1.5f);
            yield return Wait(1.6f);
            m_App.Environment.SetMode(WorldMode.Passthrough);
            yield return Wait(3.0f);
            m_App.Environment.SetNight(false, 1.5f);
            MoveTo(Overview(), 2.5f);
            yield return Wait(3.0f);
            m_Recorder.End();
            Debug.Log($"[AutoPilot] film frames={m_Recorder.Frames}");
        }

        void Still(string name) =>
            m_Recorder?.Still(Path.Combine(m_Spec.CaptureDir, "stills", name + ".png"), 2560, 1440);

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
            var pos = c + m_Front * 0.95f + right * 0.12f + Vector3.up * 0.42f;
            var target = c - right * 0.2f + Vector3.up * 0.02f;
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

        void Step(string name)
        {
            var b = m_App.Bench;
            Debug.Log($"[AutoPilot] STEP {name} t={Time.time:F1} head={m_App.Head.transform.position}/{m_App.Head.transform.eulerAngles.y:F0} bench={b.transform.position}/{b.transform.eulerAngles.y:F0} front={m_App.FrontUV()}");
            if (string.IsNullOrEmpty(m_Spec.CaptureDir) || name == "DONE") return;
            var cam = m_App.Head;
            const int w = 1600, h = 1200;
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB, 4);
            var prev = cam.targetTexture;
            float fov = cam.fieldOfView;
            cam.fieldOfView = 60f;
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
