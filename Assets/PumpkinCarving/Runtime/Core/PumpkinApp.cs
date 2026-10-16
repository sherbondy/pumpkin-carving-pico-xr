using System.Collections;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Management;

namespace PumpkinCarving
{
    /// <summary>
    /// Composition root. Builds every system at startup and implements the high-level flows the
    /// UI triggers (stencils, auto-carve, light-up ritual, night, placement, undo, new pumpkin).
    /// </summary>
    public sealed class PumpkinApp : MonoBehaviour
    {
        public static PumpkinApp Instance { get; private set; }

        public Camera Head { get; private set; }
        public IXRPlatform Platform { get; private set; }
        public InputHub Input { get; private set; }
        public CarvingController Carving { get; private set; }
        public AutoCarver Auto { get; private set; }
        public Workbench Bench { get; private set; }
        public CarvingPanel Panel { get; private set; }
        public EnvironmentDirector Environment { get; private set; }
        public PlacementController Placement { get; private set; }
        /// <summary>"Place" button riding on the front of the station, so moving it is always one pinch away.</summary>
        public UIButton3D PlaceHandle { get; private set; }
        public LightingRig Rig { get; private set; }
        public bool Ready { get; private set; }
        public bool OnDevice { get; private set; }

        StencilDesign m_PendingDesign;
        bool m_Busy;
        float m_StartTime;

        void Awake()
        {
            Instance = this;
            Application.targetFrameRate = -1;
        }

        IEnumerator Start()
        {
            m_StartTime = Time.time;
            var origin = FindFirstObjectByType<XROrigin>();
            Head = origin != null ? origin.Camera : Camera.main;
            var trackingSpace = origin != null && origin.CameraFloorOffsetObject != null ? origin.CameraFloorOffsetObject.transform : (origin != null ? origin.transform : null);

            OnDevice = !Application.isEditor && XRGeneralSettings.Instance != null && XRGeneralSettings.Instance.Manager != null
                       && XRGeneralSettings.Instance.Manager.activeLoader != null;
#if ENABLE_PICO_XR_SDK
            if (OnDevice) PicoEventGuard.Install();
#endif
            Platform = OnDevice ? new PicoPlatform(trackingSpace, Head) : (IXRPlatform)new EditorPlatform(transform);
            if (!OnDevice) gameObject.AddComponent<EditorCameraRig>().Init(Head);
            Debug.Log($"[PumpkinApp] Platform: {Platform.Name} (device={OnDevice}) Unity {Application.unityVersion}");

            Rig = LightingRig.Create(transform);
            new GameObject("Audio").AddComponent<AudioDirector>().transform.SetParent(transform, false);
            gameObject.AddComponent<CarveFX>();
            Input = gameObject.AddComponent<InputHub>();
            Input.Init(Platform, Head);
            gameObject.AddComponent<SurfaceManager>().Init(Platform);

            Bench = Workbench.Create(transform);
            Carving = gameObject.AddComponent<CarvingController>();
            Carving.Init(Input);
            Auto = new GameObject("AutoCarver").AddComponent<AutoCarver>();
            Auto.transform.SetParent(transform, false);
            Auto.Init(Carving);
            Placement = gameObject.AddComponent<PlacementController>();
            Placement.Init(Bench, Input, Head);
            Placement.ActiveChanged += a => Carving.Active = !a;
            Placement.Placed += () => Panel?.Flash("Placed! It's anchored to your room now.", 4f);

            // Wait for a valid head pose before placing things relative to it. Position can arrive a
            // few frames before orientation (the emulator reports identity rotation at first), and a
            // placement made then ends up behind the user.
            float wait = 0f;
            while (OnDevice && wait < 3f && (Head.transform.localPosition.sqrMagnitude < 1e-6f
                   || Quaternion.Angle(Head.transform.localRotation, Quaternion.identity) < 0.01f))
            { wait += Time.deltaTime; yield return null; }
            yield return null; // one more frame so the pose is the latest, not the first, sample
            yield return PlaceInitially();

            var pumpkin = Bench.SpawnPumpkin(7);
            Carving.SetTarget(pumpkin);
            Bench.PumpkinSpawned += p => Carving.SetTarget(p);
            FaceCarvingSideToUser();

            Environment = gameObject.AddComponent<EnvironmentDirector>();
            Environment.Init(Platform, Head, Rig, Bench);
            Panel = CarvingPanel.Build(transform, this);
            Panel.Recenter(true);
            PlaceHandle = UIButton3D.Create(Bench.transform, "PlaceHandle", new Vector2(0.16f, 0.034f), "Place on a surface", IconFactory.Get("pin"), 0.0115f, true);
            CarvingPanel.StylePrimary(PlaceHandle);
            PlaceHandle.OnClick = TogglePlacement;

            Ready = true;
            Environment.StartAmbience();
            AudioDirector.Instance?.Play(Sfx.Chime, Bench.PumpkinCenter, 1f, 0.6f);
            CarveFX.Instance?.Sparkle(Bench.PumpkinCenter + Vector3.up * 0.15f, 30);
            Panel.Flash(OnDevice ? "Happy Halloween! Touch the pumpkin to carve, or look at it and pinch." : "Happy Halloween! Click and drag on the pumpkin to carve.", 8f);

            var pilot = AutoPilot.FromLaunchArgs();
            if (pilot != null) gameObject.AddComponent<AutoPilot>().Run(this, pilot);
        }

        IEnumerator PlaceInitially()
        {
            var head = Head.transform;
            var fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;

            // Prefer a real table in front of you (plane detection may need a moment).
            DetectedSurface table = null;
            for (float t = 0f; t < 4f && OnDevice && !Platform.SpatialFrameReady; t += Time.deltaTime)
                yield return null;
            for (float t = 0f; t < (OnDevice ? 1.5f : 0f) && table == null; t += Time.deltaTime)
            {
                table = FindTable(head.position, fwd);
                if (table == null) yield return null;
            }
            if (table == null) table = FindTable(head.position, fwd);

            var yaw = Quaternion.LookRotation(fwd, Vector3.up);
            if (table != null)
            {
                var p = table.Center;
                var toward = head.position - p;
                toward.y = 0f;
                // Nudge from the plane centre towards you so it sits near the near edge.
                p += toward.normalized * Mathf.Min(table.Extents.y * 0.4f, Mathf.Max(0f, toward.magnitude - 0.55f));
                Bench.PlaceAt(new Vector3(p.x, table.Center.y, p.z), yaw, 0f, true, false);
            }
            else
            {
                // On the floor in front of you, raised on the stump so the pumpkin sits about
                // half a metre below your eyes: a comfortable carving height and in view.
                var p = head.position + fwd * 0.72f;
                p.y = 0f;
                float eye = Mathf.Max(head.position.y, 1.2f);
                Bench.PlaceAt(p, yaw, Mathf.Clamp(eye - 0.66f, 0.55f, 1.1f), true, false);
            }
            int logged = 0;
            foreach (var s in Platform.Surfaces)
            {
                if (!s.IsHorizontalUp || logged++ > 40) continue;
                var to = s.Center - head.position;
                to.y = 0f;
                Debug.Log($"[PumpkinApp] Surface {s.Kind} h={s.Center.y:F2} d={to.magnitude:F2} dot={Vector3.Dot(to.normalized, fwd):F2} ext={s.Extents.x:F2}x{s.Extents.y:F2}");
            }
            Debug.Log($"[PumpkinApp] Head {head.position} yaw={head.eulerAngles.y:F0} placed bench at {Bench.transform.position} pedestal={Bench.PedestalHeight:F2} surfaces={Platform.Surfaces.Count} table={(table != null)}");
        }

        DetectedSurface FindTable(Vector3 head, Vector3 fwd)
        {
            DetectedSurface best = null;
            float bestScore = float.MaxValue;
            // (score: lower is better)
            foreach (var s in Platform.Surfaces)
            {
                // Tables, desks, counters and islands; unlabelled horizontal surfaces count too.
                if (!s.IsHorizontalUp || (s.Kind != SurfaceKind.Table && s.Kind != SurfaceKind.Other)) continue;
                if (Mathf.Min(s.Extents.x, s.Extents.y) < 0.2f) continue;    // too small to hold the station
                var to = s.Center - head;
                float h = s.Center.y;
                if (h < 0.6f || h > 1.3f) continue;                           // seats are lower than tables
                to.y = 0f;
                float dist = to.magnitude;
                if (dist > 2.2f || Vector3.Dot(to.normalized, fwd) < 0.3f) continue;
                // Prefer close, central, roomy surfaces.
                float score = dist - Vector3.Dot(to.normalized, fwd) * 0.5f - Mathf.Min(s.Extents.x, s.Extents.y) * 0.5f;
                if (score < bestScore) { bestScore = score; best = s; }
            }
            return best;
        }

        void FaceCarvingSideToUser()
        {
            // The turntable is already yawed so the stencil side (u = 0.75) faces the user.
            Bench.SpinTo(0f);
        }

        // ---- Flows --------------------------------------------------------------------------------

        public Vector2 FrontUV()
        {
            var p = Bench.Pumpkin;
            if (p == null) return new Vector2(0.75f, 0.53f);
            // Looking down on a pumpkin (standing at a counter) foreshortens the lower half, so lift
            // the face towards the stem (v = 0 is the top) the steeper the view gets.
            var to = Head.transform.position - Bench.PumpkinCenter;
            float elevation = Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg;
            float v = 0.53f - 0.08f * Mathf.Clamp01((elevation - 10f) / 30f);
            return p.FacingUV(Head.transform.position, v);
        }

        public void TransferStencil(StencilDesign d)
        {
            if (Bench.Pumpkin == null || Auto.Running) return;
            m_PendingDesign = d;
            StartCoroutine(Auto.Transfer(Bench.Pumpkin, d, FrontUV()));
            Panel.Flash($"\"{d.Name}\" transferred. Auto-Carve it, or trace the dots with the Knife!", 6f);
        }

        public void AutoCarveCurrent()
        {
            if (Auto.Running)
            {
                // Pressed while the dots are still printing: finish them and carve straight after.
                // Pressed while carving: finish the carve instantly.
                if (Auto.Transferring)
                {
                    if (!m_CarveQueued) StartCoroutine(CarveAfterTransfer());
                    m_CarveQueued = true;
                }
                Auto.Skip();
                return;
            }
            var d = Auto.Transferred ?? m_PendingDesign;
            if (d == null || Bench.Pumpkin == null) return;
            StartCoroutine(Auto.Carve(Bench.Pumpkin, d, Auto.Transferred != null ? Auto.TransferCenter : FrontUV()));
        }

        bool m_CarveQueued;

        IEnumerator CarveAfterTransfer()
        {
            while (Auto.Running) yield return null;
            m_CarveQueued = false;
            AutoCarveCurrent();
        }

        public void ClearPattern()
        {
            if (Bench.Pumpkin == null || Auto.Running) return;
            Bench.Pumpkin.Canvas.ClearChannels(UnityEngine.Rendering.ColorWriteMask.Blue);
            m_PendingDesign = null;
            Auto.ForgetTransfer();
        }

        public void ToggleCandle()
        {
            if (m_Busy || Bench.Pumpkin == null) return;
            if (Bench.Pumpkin.Candle.Lit)
            {
                Bench.BlowOut();
                return;
            }
            StartCoroutine(LightSequence());
        }

        IEnumerator LightSequence()
        {
            m_Busy = true;
            Panel.Flash("Cutting a lid and lighting the candle...", 5f);
            if (!Environment.Night) Environment.SetNight(true, 3.5f);
            yield return Bench.LightUp(Carving, Auto);
            Panel.Flash("Happy Halloween! Spin the pumpkin and watch the shadows dance.", 6f);
            m_Busy = false;
        }

        public void SetFlameStyle(FlameStyle s)
        {
            if (Bench.Pumpkin == null) return;
            Bench.Pumpkin.Candle.SetStyle(s);
            Bench.Pumpkin.Candle.Gust(0.6f);
            AudioDirector.Instance?.Play(Sfx.Sparkle, Bench.Pumpkin.Candle.FlamePosition, 1.1f, 0.6f);
            CarveFX.Instance?.Sparkle(Bench.Pumpkin.Candle.FlamePosition, 10);
        }

        public void ToggleNight() => Environment.SetNight(!Environment.Night);

        public void TogglePlacement()
        {
            if (Placement.Active) Placement.Cancel();
            else
            {
                Placement.Begin();
                Panel.Flash(OnDevice ? "Look at a table or the floor, then pinch to set your pumpkin down." : "Point at the table or floor and click to place.", 5f);
            }
        }

        public void Undo()
        {
            if (Carving.Undo()) AudioDirector.Instance?.Play(Sfx.Undo, Bench.PumpkinCenter);
        }

        public void NewPumpkin()
        {
            if (Auto.Running || m_Busy) return;
            bool wasLit = Bench.Pumpkin != null && Bench.Pumpkin.Candle.Lit;
            PumpkinChunk.ClearAll();
            var p = Bench.SpawnPumpkin();
            Carving.SetTarget(p);
            if (wasLit) AudioDirector.Instance?.SetLoop(Loop.Crackle, 0f);
            AudioDirector.Instance?.Play(Sfx.Pop, p.transform.position, 0.7f);
            CarveFX.Instance?.Sparkle(p.transform.position + Vector3.up * 0.1f, 24);
            StartCoroutine(PopIn(p.transform));
        }

        IEnumerator PopIn(Transform t)
        {
            var s = t.localScale;
            for (float a = 0f; a < 1f; a += Time.deltaTime / 0.6f)
            {
                t.localScale = s * MathUtil.EaseOutBack(a, 2.2f);
                yield return null;
            }
            t.localScale = s;
        }

        public void OnTabChanged(CarvingPanel.Tab t) { }

        void UpdatePlaceHandle()
        {
            // Hidden while placing (the station itself follows your aim then), in Spooky Hollow (real
            // surfaces are out of sight) and while the lantern is lit, so nothing glows under it.
            // World → Place on a real surface stays available throughout.
            bool lit = Bench.Pumpkin != null && Bench.Pumpkin.Candle.Lit;
            bool show = !Placement.Active && !Bench.Busy && !lit && Environment.Mode == WorldMode.Passthrough && !Environment.Transitioning;
            if (PlaceHandle.gameObject.activeSelf != show) PlaceHandle.gameObject.SetActive(show);
            if (!show) return;
            var pose = Bench.FrontHandlePose;
            PlaceHandle.transform.SetLocalPositionAndRotation(pose.position, pose.rotation);
            PlaceHandle.Pulse = Bench.PlacedByUser ? 0.15f : 0.6f;
        }

        public string ContextHint()
        {
            if (!Ready) return "";
            if (Placement.Active) return OnDevice ? "Look at a table or the floor, then pinch to set it down." : "Point at the table or floor and click to place.";
            if (Auto.Running) return "Carving your pattern...";
            if (Environment.Transitioning) return "";
            var tab = Panel.CurrentTab;
            if (tab == CarvingPanel.Tab.Carve)
            {
                if (Carving.StrokeCount == 0)
                    return OnDevice ? "Touch the pumpkin with your fingertip, or look at it and pinch to carve." : "Click and drag on the pumpkin to carve.";
                return CarveTools.Get(Carving.Tool).Hint;
            }
            if (tab == CarvingPanel.Tab.Light) return Bench.Pumpkin != null && Bench.Pumpkin.Candle.Lit ? "Try a spooky flame colour!" : "Light it up for the full jack-o'-lantern.";
            if (tab == CarvingPanel.Tab.World) return Environment.Mode == WorldMode.Immersive ? "Welcome to Spooky Hollow." : "Your pumpkin lives in your room.";
            return "Classic patterns, ready to carve.";
        }

        // ---- Desktop / editor shortcuts ------------------------------------------------------------------

        void Update()
        {
            if (!Ready) return;
            UpdatePlaceHandle();
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.digit1Key.wasPressedThisFrame) Carving.SelectTool(CarveTool.Knife);
            if (kb.digit2Key.wasPressedThisFrame) Carving.SelectTool(CarveTool.Gouge);
            if (kb.digit3Key.wasPressedThisFrame) Carving.SelectTool(CarveTool.Etcher);
            if (kb.digit4Key.wasPressedThisFrame) Carving.SelectTool(CarveTool.Drill);
            if (kb.digit5Key.wasPressedThisFrame) Carving.SelectTool(CarveTool.Stamp);
            if (kb.digit6Key.wasPressedThisFrame) Carving.SelectTool(CarveTool.Regrow);
            if (kb.zKey.wasPressedThisFrame) Undo();
            if (kb.lKey.wasPressedThisFrame) ToggleCandle();
            if (kb.nKey.wasPressedThisFrame) ToggleNight();
            if (kb.iKey.wasPressedThisFrame) Environment.SetMode(Environment.Mode == WorldMode.Immersive ? WorldMode.Passthrough : WorldMode.Immersive);
            if (kb.pKey.wasPressedThisFrame) TogglePlacement();
            if (kb.tKey.wasPressedThisFrame)
            {
                var all = StencilLibrary.All;
                int idx = m_PendingDesign == null ? 0 : (IndexOf(m_PendingDesign) + 1) % all.Count;
                TransferStencil(all[idx]);
            }
            if (kb.cKey.wasPressedThisFrame) AutoCarveCurrent();
            if (kb.qKey.wasPressedThisFrame) Bench.Nudge(-150f);
            if (kb.eKey.wasPressedThisFrame) Bench.Nudge(150f);
        }

        static int IndexOf(StencilDesign d)
        {
            var all = StencilLibrary.All;
            for (int i = 0; i < all.Count; i++) if (all[i] == d) return i;
            return 0;
        }

        void OnApplicationPause(bool paused)
        {
            if (!paused && Platform != null && Environment != null && Environment.Mode == WorldMode.Passthrough)
                Platform.SetPassthrough(true);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
