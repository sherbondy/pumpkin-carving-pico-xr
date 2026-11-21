using System.Collections;
using System.Collections.Generic;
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
        /// <summary>"Place" button floating above and behind the pumpkin, so moving it is always one pinch away.</summary>
        public UIButton3D PlaceHandle { get; private set; }
        /// <summary>The small up/down arrow above Move: drag it to raise or lower the platform.</summary>
        public HeightHandle HeightHandle { get; private set; }
        public LightingRig Rig { get; private set; }
        /// <summary>Photo, 360° GIF and 3D model exports (Share tab).</summary>
        public ShareController Share { get; private set; }
        /// <summary>The floating tools and their rack.</summary>
        public ToolRack Rack { get; private set; }
        /// <summary>Your hands drawn over virtual things (see-through to passthrough, or glowing in the Hollow).</summary>
        public HandVisuals Hands { get; private set; }
        public PumpkinLibrary Library { get; private set; }
        public DisplayShelf Shelf { get; private set; }
        /// <summary>The library entry the pumpkin on the turntable is saved as (null: not yet saved).</summary>
        public string CurrentEntryId { get; private set; }
        int m_SavedVersion;
        const string k_FingertipPref = "PumpkinCarving.FingertipTools";
        public bool Ready { get; private set; }
        /// <summary>Sensor permissions the user declined (features fall back without them).</summary>
        public List<string> DeniedPermissions { get; private set; } = new List<string>();
        public bool OnDevice { get; private set; }

        StencilDesign m_PendingDesign;
        bool m_Busy;
        float m_StartTime;

        void Awake()
        {
            Instance = this;
            Application.targetFrameRate = -1;
            // Your room straight away: passthrough on from the first frame, not once the station is
            // set up (finding a table can take a few seconds).
            if (!Application.isEditor && XRGeneralSettings.Instance != null && XRGeneralSettings.Instance.Manager != null
                && XRGeneralSettings.Instance.Manager.activeLoader != null)
                PicoPlatform.EnablePassthroughEarly();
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
            // Present a first frame (passthrough and a title card) before the setup below, which
            // blocks for a while (starting plane detection alone can take most of a second).
            var loading = LoadingCard.Show(transform, Head);
            yield return null;
            PipelineWarmup.Begin();
            Platform = OnDevice ? new PicoPlatform(trackingSpace, Head) : (IXRPlatform)new EditorPlatform(transform);
            if (!OnDevice) gameObject.AddComponent<EditorCameraRig>().Init(Head);
            Debug.Log($"[PumpkinApp] Platform: {Platform.Name} (device={OnDevice}) Unity {Application.unityVersion}");

            Rig = LightingRig.Create(transform);
            new GameObject("Audio").AddComponent<AudioDirector>().transform.SetParent(transform, false);
            gameObject.AddComponent<CarveFX>();
            Input = gameObject.AddComponent<InputHub>();
            Input.Init(Platform, Head);
            gameObject.AddComponent<SurfaceManager>().Init(Platform);

            // The headset asks for the sensor permissions itself as the session starts; wait for the
            // answers before starting the features that need them.
            var missing = PermissionGate.Missing();
            if (missing.Count > 0)
            {
                var gate = PermissionGate.Await(transform, missing);
                while (!gate.Done) yield return null;
                DeniedPermissions = new List<string>(gate.Denied);
                Destroy(gate.gameObject);
            }
            Platform.StartFeatures();

            Bench = Workbench.Create(transform);
            Carving = gameObject.AddComponent<CarvingController>();
            Carving.Init(Input);
            Carving.Bench = Bench;
            Rack = ToolRack.Create(this);
            Input.GrabClaim = Rack.Claim;
            Hands = HandVisuals.Create(this);
            SetFingertipTools(PlayerPrefs.GetInt(k_FingertipPref, 0) == 1, false);
            Auto = new GameObject("AutoCarver").AddComponent<AutoCarver>();
            Auto.transform.SetParent(transform, false);
            Auto.Init(Carving);
            Placement = gameObject.AddComponent<PlacementController>();
            Placement.Init(Bench, Input, Head);
            Placement.ActiveChanged += a => UpdateCarvingActive();
            Placement.Rejected += msg => Panel?.Flash(msg, 3f);
            Carving.BlockedAttempt += OnBlockedCarve;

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
            m_SavedVersion = pumpkin.Canvas.Version;
            Bench.PumpkinSpawned += p => Carving.SetTarget(p);
            FaceCarvingSideToUser();

            Environment = gameObject.AddComponent<EnvironmentDirector>();
            Environment.Init(Platform, Head, Rig, Bench);
            Share = gameObject.AddComponent<ShareController>();
            Share.Init(this);
            UnityMain.Ensure(transform);
            Library = PumpkinLibrary.Create(transform);
            Shelf = DisplayShelf.Create(this);
            Library.Changed += () => { Shelf.Refresh(); Panel?.RefreshLibrary(); Environment.RefreshHollowLibrary(); };
            Shelf.Refresh();
            Panel = CarvingPanel.Build(transform, this);
            Panel.Recenter(true);
            PlaceHandle = UIButton3D.Create(Bench.transform, "PlaceHandle", new Vector2(0.09f, 0.032f), "Move", IconFactory.Get("pin"), 0.0115f, true);
            CarvingPanel.StylePrimary(PlaceHandle);
            PlaceHandle.OnClick = TogglePlacement;
            HeightHandle = HeightHandle.Create(Bench.transform, Bench);
            PointerCursors.Create(transform, Input);

            Ready = true;
            UpdateCarvingActive();
            loading.Dismiss();
            Environment.StartAmbience();
            AudioDirector.Instance?.Play(Sfx.Chime, Bench.PumpkinCenter, 1f, 0.6f);
            CarveFX.Instance?.Sparkle(Bench.PumpkinCenter + Vector3.up * 0.15f, 30);

            if (DeniedPermissions.Count > 0)
                Panel.Flash("Some sensors are off. Allow them in Settings.", 8f);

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
            bool spatial = !DeniedPermissions.Contains(PermissionGate.Spatial);
            for (float t = 0f; t < 4f && OnDevice && spatial && !Platform.SpatialFrameReady; t += Time.deltaTime)
                yield return null;
            for (float t = 0f; t < (OnDevice && spatial ? 1.5f : 0f) && table == null; t += Time.deltaTime)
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

        /// <summary>How far the stencil is turned (degrees); the Stencils tab's rotate button steps it.</summary>
        public float StencilAngle { get; private set; }

        /// <summary>A photo design laid on the pumpkin (instead of a stencil), and where.</summary>
        public PhotoDesign Photo { get; private set; }
        Vector2 m_PhotoCenter;

        /// <summary>Lays a photo (or a design made from one) on the side of the pumpkin facing you.</summary>
        public void PastePhoto(PhotoDesign d)
        {
            if (Bench.Pumpkin == null || Auto.Running || d == null) return;
            Bench.Pumpkin.Canvas.ClearChannels(UnityEngine.Rendering.ColorWriteMask.Blue);
            m_PendingDesign = null;
            Auto.ForgetTransfer();
            Photo = d;
            m_PhotoCenter = FrontUV();
            Bench.Pumpkin.SetPrint(d.Print, m_PhotoCenter, StencilAngle * Mathf.Deg2Rad, d.Size, d.PrintOpacity);
            AudioDirector.Instance?.Play(Sfx.Sparkle, Bench.Pumpkin.SurfacePoint(m_PhotoCenter));
            CarveFX.Instance?.Sparkle(Bench.Pumpkin.SurfacePoint(m_PhotoCenter), 10);
        }

        public void TransferStencil(StencilDesign d)
        {
            if (Bench.Pumpkin == null || Auto.Running) return;
            if (Photo != null) { Photo = null; Bench.Pumpkin.SetPrint(null, Vector2.zero, 0f, Vector2.zero, 0f); }
            m_PendingDesign = d.Source ?? d;
            StartCoroutine(Auto.Transfer(Bench.Pumpkin, m_PendingDesign.Rotated(StencilAngle), FrontUV()));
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
            if (Photo != null)
            {
                if (Photo.Carves && Bench.Pumpkin != null) StartCoroutine(CarvePhoto());
                return;
            }
            var d = Auto.Transferred ?? m_PendingDesign?.Rotated(StencilAngle);
            if (d == null || Bench.Pumpkin == null) return;
            StartCoroutine(Auto.Carve(Bench.Pumpkin, d, Auto.Transferred != null ? Auto.TransferCenter : FrontUV()));
        }

        bool m_CarveQueued;

        IEnumerator CarvePhoto()
        {
            var pk = Bench.Pumpkin;
            var design = Photo;
            yield return Auto.CarveImage(pk, design, m_PhotoCenter, StencilAngle * Mathf.Deg2Rad);
            if (pk != null && Photo == design) { pk.SetPrint(null, Vector2.zero, 0f, Vector2.zero, 0f); Photo = null; }
        }

        IEnumerator CarveAfterTransfer()
        {
            while (Auto.Running) yield return null;
            m_CarveQueued = false;
            AutoCarveCurrent();
        }

        /// <summary>Turns the stencil a step, anticlockwise for a positive <paramref name="degrees"/> (re-pouncing it if one is on the pumpkin).</summary>
        public void RotateStencil(float degrees = 45f)
        {
            StencilAngle = Mathf.Repeat(StencilAngle + degrees, 360f);
            if (Photo != null && Bench.Pumpkin != null && !Auto.Running)
                Bench.Pumpkin.SetPrint(Photo.Print, m_PhotoCenter, StencilAngle * Mathf.Deg2Rad, Photo.Size, Photo.PrintOpacity);
            else if (m_PendingDesign != null && !Auto.Running) TransferStencil(m_PendingDesign);
        }

        public void ClearPattern()
        {
            if (Bench.Pumpkin == null || Auto.Running) return;
            Bench.Pumpkin.Canvas.ClearChannels(UnityEngine.Rendering.ColorWriteMask.Blue);
            m_PendingDesign = null;
            Auto.ForgetTransfer();
            Photo = null;
            Bench.Pumpkin.SetPrint(null, Vector2.zero, 0f, Vector2.zero, 0f);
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
            if (!Environment.Night) Environment.SetNight(true, 3.5f);
            yield return Bench.LightUp(Carving, Auto);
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
            }
        }

        public void Undo()
        {
            if (Carving.Undo()) AudioDirector.Instance?.Play(Sfx.Undo, Bench.PumpkinCenter);
        }

        bool Dirty => Bench != null && Bench.Pumpkin != null && Bench.Pumpkin.Canvas != null && Bench.Pumpkin.Canvas.Version != m_SavedVersion;

        /// <summary>Saves the pumpkin on the turntable to the library (only if it changed, unless forced).</summary>
        public void SaveCurrent(bool force = false)
        {
            if (Library == null || Bench == null || Bench.Pumpkin == null || Share == null) return;
            if (!force && !Dirty) return;
            CurrentEntryId = Library.Save(Bench.Pumpkin, CurrentEntryId, Bench.Seed, Share.Photographer);
            m_SavedVersion = Bench.Pumpkin.Canvas.Version;
        }

        public void NewPumpkin() => NewPumpkin(PumpkinKind.Classic);

        public void NewPumpkin(PumpkinKind kind)
        {
            if (Auto.Running || m_Busy) return;
            SaveCurrent();
            bool wasLit = Bench.Pumpkin != null && Bench.Pumpkin.Candle.Lit;
            PumpkinChunk.ClearAll();
            var p = Bench.SpawnPumpkin(null, kind);
            Carving.SetTarget(p);
            CurrentEntryId = null;
            m_SavedVersion = p.Canvas.Version;
            Shelf?.Refresh();
            if (wasLit) AudioDirector.Instance?.SetLoop(Loop.Crackle, 0f);
            AudioDirector.Instance?.Play(Sfx.Pop, p.transform.position, 0.7f);
            CarveFX.Instance?.Sparkle(p.transform.position + Vector3.up * 0.1f, 24);
            StartCoroutine(PopIn(p.transform));
            ForgetDesign();
        }

        /// <summary>Raised after New / a kind / a saved pumpkin replaces the one on the turntable.</summary>
        public event System.Action PumpkinSwitched;

        /// <summary>
        /// The stencil or photo design picked for the old pumpkin isn't on the new one: forget it,
        /// so Auto-Carve doesn't carve it there unseen. (A photo's designs stay on offer.)
        /// </summary>
        void ForgetDesign()
        {
            m_PendingDesign = null;
            Auto.ForgetTransfer();
            Photo = null;
            PumpkinSwitched?.Invoke();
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

        public void OnTabChanged(CarvingPanel.Tab t) => UpdateCarvingActive(t);

        /// <summary>Tools on your fingertip (picked on the Carve tab) instead of floating on the rack.</summary>
        public void SetFingertipTools(bool on, bool remember = true)
        {
            Carving.FingertipTools = on;
            if (Rack != null)
            {
                Rack.Shown = !on;
                if (on) foreach (var t in Rack.Tools) if (t.HeldBy != null) t.Release();
            }
            if (remember)
            {
                PlayerPrefs.SetInt(k_FingertipPref, on ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        /// <summary>A tool button on the panel: floating tools come to you; otherwise it's the tool your finger (or cursor) carves with.</summary>
        public void PickTool(CarveTool t)
        {
            Carving.SelectTool(t);
            if (!Carving.FingertipTools && Rack != null && OnDevice) Rack.Summon(t);
        }

        /// <summary>The tools are only in your hands on the Carve tab (and never while placing), so
        /// reaching past the pumpkin for another tab's buttons can't nick it.</summary>
        void UpdateCarvingActive(CarvingPanel.Tab? tab = null)
        {
            if (Carving == null) return;
            var t = tab ?? (Panel != null ? Panel.CurrentTab : CarvingPanel.Tab.Carve);
            Carving.Active = t == CarvingPanel.Tab.Carve && (Placement == null || !Placement.Active);
        }

        void OnBlockedCarve()
        {
            if (Ready && !Placement.Active && Panel.CurrentTab != CarvingPanel.Tab.Carve)
                Panel.Flash("Open Carve to use tools", 3f);
        }

        bool m_HandlePlaced;

        void UpdatePlaceHandle()
        {
            // Hidden while placing (the station itself follows your aim then), in Spooky Hollow (real
            // surfaces are out of sight) and while the lantern is lit, so nothing glows under it.
            // World → Place on a real surface stays available throughout.
            bool lit = Bench.Pumpkin != null && Bench.Pumpkin.Candle.Lit;
            bool show = !Placement.Active && !Bench.Busy && !lit && Environment.Mode == WorldMode.Passthrough && !Environment.Transitioning;
            if (PlaceHandle.gameObject.activeSelf != show) PlaceHandle.gameObject.SetActive(show);
            // The height arrow comes with Move (and stays while it's being dragged).
            bool showHeight = show || HeightHandle.Dragging;
            if (HeightHandle.gameObject.activeSelf != showHeight) HeightHandle.gameObject.SetActive(showHeight);
            if (!show) { m_HandlePlaced = false; return; }
            // Above and behind the pumpkin as you see it: in view, but clear of your hands while you
            // carve or spin the turntable (a gaze past the pumpkin's top drops below it, too).
            var head = Head.transform.position;
            var center = Bench.PumpkinCenter;
            var away = center - head;
            away.y = 0f;
            away = away.sqrMagnitude > 1e-4f ? away.normalized : Bench.transform.forward;
            var pos = center + away * 0.1f;
            pos.y = PumpkinTop() + 0.1f;
            var rot = Quaternion.LookRotation(pos - head, Vector3.up);
            var t = PlaceHandle.transform;
            if (!m_HandlePlaced) { t.SetPositionAndRotation(pos, rot); m_HandlePlaced = true; }
            else
            {
                float k = MathUtil.Damp(6f, Time.deltaTime);
                // While the platform is being raised or lowered, Move rides with it exactly.
                if (HeightHandle.Dragging) k = 1f;
                t.SetPositionAndRotation(Vector3.Lerp(t.position, pos, k), Quaternion.Slerp(t.rotation, rot, k));
            }
            // Just above Move, visibly smaller than it.
            HeightHandle.transform.SetPositionAndRotation(t.position + t.up * (0.016f + 0.01f + HeightHandle.Tall / 2f), t.rotation);
            PlaceHandle.Pulse = Bench.PlacedByUser ? 0.15f : 0.6f;
        }

        /// <summary>World height of the stem tip (or the turntable when there's no pumpkin).</summary>
        float PumpkinTop()
        {
            var p = Bench.Pumpkin;
            if (p == null) return Bench.PumpkinCenter.y + 0.2f;
            return p.StemPivot.position.y + p.Shape.Params.stemLength * p.transform.lossyScale.y;
        }

        /// <summary>The panel's hint line: only what the controls can't say themselves.</summary>
        public string ContextHint()
        {
            if (!Ready) return "";
            if (Placement.Active) return OnDevice ? "Pinch a table or the floor" : "Click a table or the floor";
            return "";
        }

        // ---- Desktop / editor shortcuts ------------------------------------------------------------------

        // Hands or controllers: a short hint when you switch, so the change of input is clear.
        int m_InputMode = -1, m_PendingMode = -1;
        float m_PendingSince;

        void UpdateInputModeHint()
        {
            if (!OnDevice || Input == null) return;
            bool controllers = Input.LeftController.Active || Input.RightController.Active;
            bool hands = Input.LeftHand.Active || Input.RightHand.Active;
            int mode = controllers ? 1 : hands ? 0 : -1;
            if (mode < 0 || mode == m_InputMode) { m_PendingMode = -1; return; }
            // Settled for a moment (tracking flickers while you put controllers down).
            if (mode != m_PendingMode) { m_PendingMode = mode; m_PendingSince = Time.time; return; }
            if (Time.time - m_PendingSince < 0.8f) return;
            bool first = m_InputMode < 0;
            m_InputMode = mode;
            m_PendingMode = -1;
            if (first) return;
            Panel?.Flash(mode == 1 ? "Controllers: point, then pull the trigger" : "Hands: look at a button and pinch", 4f);
        }

        void Update()
        {
            PipelineWarmup.Poll();
            if (!Ready) return;
            UpdateCarvingActive();
            UpdatePlaceHandle();
            UpdateInputModeHint();
            Bench.TurnButtonsVisible = !Placement.Active;
            var kb = Keyboard.current;
            if (kb == null) return;
            for (int i = 0; i < CarveTools.All.Length && i < 8; i++)
                if (kb[(UnityEngine.InputSystem.Key)((int)UnityEngine.InputSystem.Key.Digit1 + i)].wasPressedThisFrame) { Carving.SelectTool(CarveTools.All[i].Id); Panel.RefreshAll(); }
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

        /// <summary>Puts a saved pumpkin back on the turntable, carving, ink, lid and candle as they were.</summary>
        public void LoadPumpkin(LibraryEntry e)
        {
            if (e == null || Auto.Running || m_Busy || e.Id == CurrentEntryId) return;
            SaveCurrent();
            bool wasLit = Bench.Pumpkin != null && Bench.Pumpkin.Candle.Lit;
            PumpkinChunk.ClearAll();
            var p = Bench.SpawnPumpkin(e.Seed, e.PumpkinKind);
            Carving.SetTarget(p);
            CurrentEntryId = e.Id;
            Shelf?.Refresh();
            // Turn its carving to face you.
            Bench.SpinTo((e.FrontU - 0.75f) * 360f);
            if (wasLit) AudioDirector.Instance?.SetLoop(Loop.Crackle, 0f);
            AudioDirector.Instance?.Play(Sfx.Pop, p.transform.position, 0.7f);
            StartCoroutine(PopIn(p.transform));
            ForgetDesign();
            var marks = Library.LoadMarks(e);
            Library.LoadVolume(e, bytes =>
            {
                if (p == null || p.Canvas == null) { if (marks != null) Destroy(marks); return; }
                if (bytes != null) p.Canvas.Volume.LoadBytes(bytes);
                if (marks != null)
                {
                    Graphics.Blit(marks, p.Canvas.Marks);
                    p.Canvas.Marks.GenerateMips();
                    Destroy(marks);
                }
                p.Canvas.ClearUndo();
                Carving.Regions?.Request(p.Canvas);
                var carver = p.GetComponent<PumpkinCarver>();
                if (carver != null && e.HasLid) { carver.SeatNextLid = true; carver.RequestIslandCheck(); }
                p.Candle.SetStyle((FlameStyle)e.Flame);
                if (e.Lit)
                {
                    p.Candle.SetLit(true);
                    AudioDirector.Instance?.SetLoop(Loop.Crackle, 0.35f, p.Candle.FlamePosition);
                }
                if (p.TryGetCarveFocus(out _) == false) p.NoteCarving(new Vector2(e.FrontU, 0.5f), 1f);
                m_SavedVersion = p.Canvas.Version;
                CarveFX.Instance?.Sparkle(p.transform.position + Vector3.up * 0.1f, 24);
            });
        }

        void OnApplicationQuit() => SaveCurrent();

        void OnApplicationPause(bool paused)
        {
            if (paused) SaveCurrent();
            if (!paused && Platform != null && Environment != null && Environment.Mode == WorldMode.Passthrough)
                Platform.SetPassthrough(true);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
