using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
#if ENABLE_PICO_XR_SDK
using ByteDance.PICO.XR;
#endif

namespace PumpkinCarving
{
    /// <summary>
    /// PICO XR mode implementation (PICO Unity SDK 6.1). All SDK poses are reported in tracking
    /// space and are converted through the XR Origin's camera-offset transform here.
    /// </summary>
    public sealed class PicoPlatform : IXRPlatform
    {
        public string Name => "PICO XR";
        public bool IsDevice => !Application.isEditor;
        public HandState LeftHand { get; } = new HandState();
        public HandState RightHand { get; } = new HandState();
        public ControllerState LeftController { get; } = new ControllerState();
        public ControllerState RightController { get; } = new ControllerState();
        public bool HandsActive { get; private set; }

#if ENABLE_PICO_XR_SDK
        HandJointLocations m_LateLocations = new HandJointLocations();
        float m_VstOffset = -1f;

        public bool LatestHandJoints(bool left, Vector3[] positions, Quaternion[] rotations)
        {
            if (!HandsActive || IsEmulator) return false;
            bool ok;
            try { ok = PXR_HandTracking.GetJointLocations(left ? HandType.HandLeft : HandType.HandRight, ref m_LateLocations); }
            catch (Exception) { ok = false; }
            if (!ok || m_LateLocations.isActive == 0 || m_LateLocations.jointLocations == null) return false;
            int n = Mathf.Min(m_LateLocations.jointLocations.Length, Mathf.Min(positions.Length, rotations.Length));
            for (int i = 0; i < n; i++)
            {
                var loc = m_LateLocations.jointLocations[i];
                positions[i] = ToWorld(loc.pose.Position.ToVector3());
                rotations[i] = ToWorld(loc.pose.Orientation.ToQuat());
            }
            return true;
        }

        public float PassthroughNearOffset
        {
            get
            {
                if (m_VstOffset < 0f)
                {
                    try { m_VstOffset = Mathf.Clamp(PXR_Plugin.System.UPxr_VstModelOffset(), 0f, 0.1f); }
                    catch (Exception) { m_VstOffset = 0.03f; }
                    Debug.Log($"[PicoPlatform] Passthrough near offset {m_VstOffset * 1000f:F0} mm");
                }
                return m_VstOffset;
            }
        }

        public float HandScale(bool left)
        {
            float scale = 0f;
            try { if (!PXR_HandTracking.GetHandScale(left ? HandType.HandLeft : HandType.HandRight, ref scale)) scale = 0f; }
            catch (Exception) { scale = 0f; }
            return scale > 0.5f && scale < 1.6f ? scale : 0f;
        }
#else
        public bool LatestHandJoints(bool left, Vector3[] positions, Quaternion[] rotations) => false;
        public float PassthroughNearOffset => 0f;
        public float HandScale(bool left) => 0f;
#endif
        public bool EyeTrackingAvailable { get; private set; }
        public bool PassthroughSupported => true;
        public bool PassthroughEnabled { get; private set; }
        public bool PlaneDetectionRunning { get; private set; }
        public IReadOnlyList<DetectedSurface> Surfaces => m_Surfaces;
        public bool AnchorsSupported { get; private set; }
        public bool SpatialFrameReady { get; private set; }
        public event Action SurfacesChanged;

        readonly Transform m_TrackingSpace;
        readonly Camera m_Head;
        readonly List<DetectedSurface> m_Surfaces = new List<DetectedSurface>();
        readonly Dictionary<Guid, DetectedSurface> m_SurfaceById = new Dictionary<Guid, DetectedSurface>();
        float m_LastNight = -1f;
        Ray m_Gaze;
        bool m_GazeValid;

        /// <summary>
        /// Running on the PICO Emulator. Its eye-hand simulator drives a stand-in hand (static finger
        /// pose, aim ray from the mouse, pinch on click) instead of tracked fingers.
        /// </summary>
        public bool IsEmulator { get; }

        public PicoPlatform(Transform trackingSpace, Camera head)
        {
            m_TrackingSpace = trackingSpace;
            m_Head = head;
            IsEmulator = DetectEmulator();
#if ENABLE_PICO_XR_SDK
            PXR_Manager.VstDisplayStatusChanged += OnVstStatus;
#endif
        }

        bool m_FeaturesStarted;

        /// <summary>
        /// Starts eye tracking, plane detection and spatial anchors. Deferred until the user has
        /// answered the permission prompts (the runtime would otherwise prompt on its own, over a
        /// black screen, before the app has shown anything).
        /// </summary>
        public void StartFeatures()
        {
            if (m_FeaturesStarted) return;
            m_FeaturesStarted = true;
#if ENABLE_PICO_XR_SDK
            InitEyeTracking();
            StartMixedReality();
#endif
        }

        static bool DetectEmulator()
        {
            if (Application.isEditor) return false;
            try
            {
                // The emulator reports itself as a Swan headset in DEVICE/MODEL; the hardware name and
                // build fingerprint still give it away.
                using (var build = new AndroidJavaClass("android.os.Build"))
                {
                    string hw = (build.GetStatic<string>("HARDWARE") ?? "").ToLowerInvariant();
                    string fp = (build.GetStatic<string>("FINGERPRINT") ?? "").ToLowerInvariant();
                    bool emu = hw.Contains("ranchu") || hw.Contains("goldfish") || fp.Contains("emulator");
                    Debug.Log($"[PicoPlatform] hardware={hw} emulator={emu}");
                    return emu;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PicoPlatform] Build query failed: " + e.Message);
                return false;
            }
        }

        Vector3 ToWorld(Vector3 p) => m_TrackingSpace != null ? m_TrackingSpace.TransformPoint(p) : p;
        Quaternion ToWorld(Quaternion q) => m_TrackingSpace != null ? m_TrackingSpace.rotation * q : q;
        Vector3 ToTracking(Vector3 p) => m_TrackingSpace != null ? m_TrackingSpace.InverseTransformPoint(p) : p;
        Quaternion ToTracking(Quaternion q) => m_TrackingSpace != null ? Quaternion.Inverse(m_TrackingSpace.rotation) * q : q;

        public void Tick()
        {
            UpdateControllers();
#if ENABLE_PICO_XR_SDK
            try
            {
                HandsActive = PXR_HandTracking.GetActiveInputDevice() == ActiveInputDevice.HandTrackingActive;
            }
            catch (Exception) { HandsActive = false; }
            UpdateHand(HandType.HandLeft, LeftHand);
            UpdateHand(HandType.HandRight, RightHand);
            UpdateEyes();
#endif
        }

        // ---- Controllers (Unity XR input, provided by the PICO loader) ----------------------------

        void UpdateControllers()
        {
            ReadController(XRNode.LeftHand, LeftController);
            ReadController(XRNode.RightHand, RightController);
        }

        void ReadController(XRNode node, ControllerState s)
        {
            var dev = InputDevices.GetDeviceAtXRNode(node);
            bool isController = dev.isValid && (dev.characteristics & InputDeviceCharacteristics.Controller) != 0
                                            && (dev.characteristics & InputDeviceCharacteristics.HandTracking) == 0;
            s.Tracked = false;
            if (!isController) return;
            if (dev.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && !tracked) return;
            if (!dev.TryGetFeatureValue(CommonUsages.devicePosition, out var pos)) return;
            dev.TryGetFeatureValue(CommonUsages.deviceRotation, out var rot);
            s.Tracked = !HandsActive;
            s.Position = ToWorld(pos);
            s.Rotation = ToWorld(rot);
            dev.TryGetFeatureValue(CommonUsages.trigger, out s.Trigger);
            dev.TryGetFeatureValue(CommonUsages.grip, out s.Grip);
            dev.TryGetFeatureValue(CommonUsages.primaryButton, out s.Primary);
            dev.TryGetFeatureValue(CommonUsages.secondaryButton, out s.Secondary);
            dev.TryGetFeatureValue(CommonUsages.menuButton, out s.Menu);
            dev.TryGetFeatureValue(CommonUsages.primary2DAxis, out s.Stick);
        }

#if ENABLE_PICO_XR_SDK
        // ---- Hands ---------------------------------------------------------------------------------

        HandJointLocations m_Locations = new HandJointLocations();
        HandAimState m_Aim = new HandAimState();
        readonly bool[] m_SystemPinch = new bool[2];
        readonly bool[] m_GrabPinch = new bool[2];
        readonly float[] m_RayLostAt = { -1f, -1f };
        /// <summary>The runtime reports its own pinch classification (AimRayTouched) on this headset.</summary>
        bool m_SawSystemTouch;

        // Emulator / fallback thresholds for the hand-interaction pinch value (the runtime's own
        // press threshold is 0.8; release just below it so a click lands as the fingers part).
        const float k_PinchPress = 0.8f, k_PinchRelease = 0.65f;

        void UpdateHand(HandType type, HandState h)
        {
            bool ok;
            try { ok = PXR_HandTracking.GetJointLocations(type, ref m_Locations); }
            catch (Exception) { ok = false; }
            h.Synthetic = IsEmulator;
            h.Tracked = ok && m_Locations.isActive != 0 && m_Locations.jointLocations != null && HandsActive;
            if (!h.Tracked)
            {
                ResetHand(type, h);
                return;
            }
            int n = Mathf.Min(m_Locations.jointLocations.Length, (int)HandJointId.Count);
            for (int i = 0; i < n; i++)
            {
                var loc = m_Locations.jointLocations[i];
                h.Joints[i] = ToWorld(loc.pose.Position.ToVector3());
                h.Rotations[i] = ToWorld(loc.pose.Orientation.ToQuat());
                h.Radii[i] = loc.radius > 0f ? loc.radius : 0.008f;
            }

            bool aimOk;
            try { aimOk = PXR_HandTracking.GetAimState(type, ref m_Aim); }
            catch (Exception) { aimOk = false; }
            // AimRayValid only says whether the system draws its ray; AimComputed means the pose is
            // usable (the emulator only ever sets the latter).
            h.AimValid = aimOk && (m_Aim.aimStatus & (HandAimStatus.AimComputed | HandAimStatus.AimRayValid)) != 0;
            var head = m_Head != null ? m_Head.transform.position : Vector3.zero;
            if (h.AimValid)
            {
                var p = ToWorld(m_Aim.aimRayPose.Position.ToVector3());
                var r = ToWorld(m_Aim.aimRayPose.Orientation.ToQuat());
                h.AimRay = new Ray(p, r * Vector3.forward);
            }

            if (h.Synthetic)
            {
                // The simulator drives one hand from the mouse and parks the other at the head.
                if (!h.AimValid || (h.AimRay.origin - head).sqrMagnitude < 0.08f * 0.08f)
                {
                    ResetHand(type, h);
                    return;
                }
                // Its aim pose lies on the line of sight through the cursor; cast from the eyes so
                // things nearer than the aim origin (the panel) can be hit too.
                if (Vector3.Angle(h.AimRay.origin - head, h.AimRay.direction) < 10f)
                    h.AimRay = new Ray(head, h.AimRay.direction);
            }

            // Pinch, as the headset itself classifies it. Real hands use the runtime's aim state:
            // AimRayTouched is the pinch PICO OS's own UI clicks with, and a pinch can only start
            // while the runtime shows the hand's ray (AimRayValid: hand raised and facing forward),
            // so curled or turned hands, tracking glitches and fingers that are merely close never
            // click. Release follows the runtime's flag directly, so a click lands the moment the
            // fingers part, like the system UI. Fingertip distance is no longer used at all.
            // The emulator's stand-in hand (static pose, no aim flags) pinches by its pinch value.
            int idx = type == HandType.HandLeft ? 0 : 1;
            float system = ReadSystemPinch(type, out bool pinchReady);
            bool rayValid = aimOk && (m_Aim.aimStatus & HandAimStatus.AimRayValid) != 0;
            bool rayTouched = aimOk && (m_Aim.aimStatus & HandAimStatus.AimRayTouched) != 0;
            if (rayTouched) m_SawSystemTouch = true;
            float now = Time.unscaledTime;
            if (rayValid) m_RayLostAt[idx] = -1f;
            else if (m_RayLostAt[idx] < 0f) m_RayLostAt[idx] = now;
            bool rayLost = !rayValid && m_RayLostAt[idx] >= 0f && now - m_RayLostAt[idx] > 0.15f;
            if (h.Synthetic)
            {
                m_SystemPinch[idx] = m_SystemPinch[idx] ? system > k_PinchRelease : system > k_PinchPress;
                h.Pinching = m_SystemPinch[idx];
            }
            else if (m_SawSystemTouch || rayTouched)
            {
                // Start only with a valid ray; keep it while the runtime says touched (a brief ray
                // dropout mid-drag is tolerated, a lasting one ends it).
                h.Pinching = h.Pinching ? rayTouched && !rayLost : rayTouched && rayValid;
            }
            else
            {
                // Until the runtime has reported a touch, fall back to the hand-interaction profile's
                // pinch (ready-gated), with the runtime's own press threshold.
                bool readyNow = pinchReady || system > 0.95f;
                m_SystemPinch[idx] = m_SystemPinch[idx] ? system > k_PinchRelease && !rayLost : readyNow && rayValid && system > k_PinchPress;
                h.Pinching = m_SystemPinch[idx];
            }
            // Near-field grab (picking a tool up): the runtime's pinch value regardless of the ray
            // (a hand reaching for a handle is rarely in its pointing pose).
            m_GrabPinch[idx] = m_GrabPinch[idx] ? system > k_PinchRelease : (pinchReady || h.Synthetic || system > 0.95f) && system > k_PinchPress;
            h.GrabPinching = m_GrabPinch[idx] || (h.Pinching && !h.Synthetic);
            h.RayValid = rayValid || h.Synthetic;
            h.PinchStrength = h.Synthetic ? system : Mathf.Max(system, aimOk ? m_Aim.touchStrengthRay : 0f);

            if (!h.AimValid)
            {
                // Shoulder-to-pinch ray as a fallback.
                var shoulder = head + Vector3.down * 0.15f + (type == HandType.HandLeft ? -1f : 1f) * 0.15f * (m_Head != null ? m_Head.transform.right : Vector3.right);
                h.AimRay = new Ray(h.PinchPoint, (h.PinchPoint - shoulder).normalized);
                h.AimValid = true;
            }
        }

        void ResetHand(HandType type, HandState h)
        {
            h.Tracked = false;
            h.Pinching = false;
            h.GrabPinching = false;
            h.RayValid = false;
            h.PinchStrength = 0f;
            h.AimValid = false;
            int idx = type == HandType.HandLeft ? 0 : 1;
            m_SystemPinch[idx] = false;
            m_GrabPinch[idx] = false;
        }

        static float ReadSystemPinch(HandType type, out bool ready)
        {
            var device = type == HandType.HandLeft ? PicoHandInteraction.left : PicoHandInteraction.right;
            ready = device != null && device.added && device.pinchReady.isPressed;
            return device != null && device.added ? device.pinchValue.ReadValue() : 0f;
        }

        // ---- Eyes ----------------------------------------------------------------------------------

        bool m_EyeStarted;
        EyeTrackingData m_EyeData;

        void InitEyeTracking()
        {
            try
            {
                bool supported = false;
                int count = 0;
                EyeTrackingMode[] modes = new EyeTrackingMode[2];
                int r = PXR_MotionTracking.GetEyeTrackingSupported(ref supported, ref count, ref modes);
                if (r == 0 && supported)
                {
                    var start = new EyeTrackingStartInfo { needCalibration = 1, mode = EyeTrackingMode.PXR_ETM_BOTH };
                    m_EyeStarted = PXR_MotionTracking.StartEyeTracking(ref start) == 0;
                    m_EyeData = new EyeTrackingData { eyeDatas = new PerEyeData[(int)PerEyeUsage.EyeCount] };
                    for (int i = 0; i < m_EyeData.eyeDatas.Length; i++)
                        m_EyeData.eyeDatas[i].SetVersion(PXR_MotionTracking.PXR_EYE_TRACKING_API_VERSION);
                }
                Debug.Log($"[PicoPlatform] Eye tracking supported={supported} started={m_EyeStarted}");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PicoPlatform] Eye tracking unavailable: " + e.Message);
            }
        }

        void UpdateEyes()
        {
            m_GazeValid = false;
            EyeTrackingAvailable = false;
            if (m_Head == null) return;
            if (TryGetEyeTrackingGaze(out m_Gaze) || TryGetHmdEyeGaze(out m_Gaze))
            {
                m_GazeValid = true;
                EyeTrackingAvailable = true;
            }
        }

        /// <summary>Combined eye pose from PXR_MotionTracking (what the Interaction Pack's gaze cursor uses).</summary>
        bool TryGetEyeTrackingGaze(out Ray gaze)
        {
            gaze = default;
            if (!m_EyeStarted) return false;
            try
            {
                bool tracking = false;
                var state = new EyeTrackingState();
                if (PXR_MotionTracking.GetEyeTrackingState(ref tracking, ref state) != 0 || !tracking) return false;
                var info = new EyeTrackingDataGetInfo
                {
                    displayTime = 0,
                    flags = EyeTrackingDataGetFlags.PXR_EYE_POSITION | EyeTrackingDataGetFlags.PXR_EYE_ORIENTATION
                };
                if (PXR_MotionTracking.GetEyeTrackingData(ref info, ref m_EyeData) != 0) return false;
                var c = m_EyeData.eyeDatas[(int)PerEyeUsage.Combined];
                if (c.isPoseValid == 0) return false;
                Vector3 origin = c.pose.position.ToVector3FlippedZ();
                Quaternion rot = c.pose.orientation.ToQuatFlippedZ();
                Vector3 dirTracking = rot * Vector3.forward;

                // The SDK docs are ambiguous about the space; gaze stays near head-forward, so pick
                // whichever interpretation (tracking space vs head-relative) agrees with the head.
                var headT = m_Head.transform;
                Vector3 asTracking = (m_TrackingSpace != null ? m_TrackingSpace.rotation * dirTracking : dirTracking).normalized;
                Vector3 asHead = (headT.rotation * dirTracking).normalized;
                Vector3 dir = Vector3.Dot(asTracking, headT.forward) >= Vector3.Dot(asHead, headT.forward) ? asTracking : asHead;
                Vector3 o = origin.sqrMagnitude > 0.01f && (ToWorld(origin) - headT.position).sqrMagnitude < 0.04f ? ToWorld(origin) : headT.position;
                gaze = new Ray(o, dir);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        static readonly InputFeatureUsage<bool> k_EyeGazeTracked = new InputFeatureUsage<bool>("isEyeGazeTracked");
        static readonly InputFeatureUsage<Vector3> k_EyeGazePosition = new InputFeatureUsage<Vector3>("eyeGazePosition");
        static readonly InputFeatureUsage<Quaternion> k_EyeGazeRotation = new InputFeatureUsage<Quaternion>("eyeGazeRotation");

        /// <summary>The HMD's eye-gaze interaction pose (tracking space), when the runtime provides it.</summary>
        bool TryGetHmdEyeGaze(out Ray gaze)
        {
            gaze = default;
            var hmd = InputDevices.GetDeviceAtXRNode(XRNode.CenterEye);
            if (!hmd.isValid
                || !hmd.TryGetFeatureValue(k_EyeGazeTracked, out bool tracked) || !tracked
                || !hmd.TryGetFeatureValue(k_EyeGazeRotation, out var rot)
                || (rot.x == 0f && rot.y == 0f && rot.z == 0f)) // identity or empty: no sample
                return false;
            hmd.TryGetFeatureValue(k_EyeGazePosition, out var pos);
            var head = m_Head.transform;
            var dir = ToWorld(rot) * Vector3.forward;
            if (Vector3.Dot(dir, head.forward) < 0.2f) return false; // implausible: behind or far off-axis
            var origin = pos.sqrMagnitude > 0.01f ? ToWorld(pos) : head.position;
            if ((origin - head.position).sqrMagnitude > 0.04f) origin = head.position;
            gaze = new Ray(origin, dir);
            return true;
        }

        // ---- Mixed reality ---------------------------------------------------------------------------

        async void StartMixedReality()
        {
            if (Application.isEditor) return;
            try
            {
                var anchorResult = await PXR_MixedReality.StartSenseDataProvider(PxrSenseDataProviderType.SpatialAnchor);
                AnchorsSupported = anchorResult == PxrResult.SUCCESS;
                Debug.Log("[PicoPlatform] Spatial anchor provider: " + anchorResult);
            }
            catch (Exception e) { Debug.LogWarning("[PicoPlatform] Anchors unavailable: " + e.Message); }

            SpatialFrameReady = true;

            try
            {
                PXR_Manager.PlaneDetectionDataUpdated += OnPlanes;
                var planeResult = await PXR_MixedReality.StartSenseDataProvider(PxrSenseDataProviderType.PlaneDetection);
                PlaneDetectionRunning = planeResult == PxrResult.SUCCESS;
                Debug.Log("[PicoPlatform] Plane detection provider: " + planeResult);
                if (PlaneDetectionRunning)
                {
                    var (res, planes) = await PXR_MixedReality.QueryPlaneAnchorAsync();
                    if (res == PxrResult.SUCCESS && planes != null) OnPlanes(planes);
                }
            }
            catch (Exception e) { Debug.LogWarning("[PicoPlatform] Plane detection unavailable: " + e.Message); }
        }

        void OnPlanes(List<PxrPlaneData> planes)
        {
            bool changed = false;
            foreach (var p in planes)
            {
                if (p.state == MeshChangeState.Removed)
                {
                    if (m_SurfaceById.Remove(p.uuid)) changed = true;
                    continue;
                }
                if (p.position == Vector3.zero && p.rotation == Quaternion.identity) continue; // pose invalid
                var s = m_SurfaceById.TryGetValue(p.uuid, out var existing) ? existing : new DetectedSurface { Id = p.uuid };
                s.Center = ToWorld(p.position);
                s.Rotation = ToWorld(p.rotation);
                s.Kind = KindFromLabel(p.label);
                if (p.vertices != null && p.vertices.Length >= 3)
                {
                    s.Vertices = new Vector3[p.vertices.Length];
                    for (int i = 0; i < p.vertices.Length; i++)
                        s.Vertices[i] = ToWorld(p.position + p.rotation * p.vertices[i]);
                    s.Triangles = null;
                    if (p.indices != null)
                    {
                        s.Triangles = new int[p.indices.Length];
                        for (int i = 0; i < p.indices.Length; i++) s.Triangles[i] = p.indices[i];
                    }
                }
                // The plane's normal axis isn't documented (local Z is not it in practice), so derive
                // it from the polygon itself; fall back to whichever local axis best fits the label.
                var n = PolygonNormal(s.Vertices);
                if (n.sqrMagnitude < 1e-6f)
                {
                    var axes = new[] { s.Rotation * Vector3.up, s.Rotation * Vector3.forward, s.Rotation * Vector3.right };
                    bool horizontal = s.Kind == SurfaceKind.Floor || s.Kind == SurfaceKind.Table || s.Kind == SurfaceKind.Ceiling;
                    n = axes[0];
                    foreach (var ax in axes)
                        if (horizontal ? Mathf.Abs(ax.y) > Mathf.Abs(n.y) : Mathf.Abs(ax.y) < Mathf.Abs(n.y)) n = ax;
                }
                // Plane normal sign isn't documented: orient horizontal planes by their semantics.
                if (Mathf.Abs(n.y) > 0.8f)
                {
                    bool shouldFaceUp = s.Kind != SurfaceKind.Ceiling;
                    if ((n.y > 0f) != shouldFaceUp) n = -n;
                }
                else if (m_Head != null && Vector3.Dot(n, m_Head.transform.position - s.Center) < 0f)
                {
                    n = -n; // walls face the room
                }
                s.Normal = n.normalized;
                if (s.Kind == SurfaceKind.Other && Mathf.Abs(s.Normal.y) < 0.5f) s.Kind = SurfaceKind.Wall;
                if (s.Vertices != null)
                {
                    // Centre and half-extents from the polygon, in a basis lying in the plane.
                    var t1 = Vector3.Cross(s.Normal, Mathf.Abs(s.Normal.y) > 0.8f ? Vector3.forward : Vector3.up).normalized;
                    var t2 = Vector3.Cross(s.Normal, t1);
                    var c = Vector3.zero;
                    foreach (var v in s.Vertices) c += v;
                    c /= s.Vertices.Length;
                    float a0 = float.MaxValue, a1 = float.MinValue, b0 = float.MaxValue, b1 = float.MinValue;
                    foreach (var v in s.Vertices)
                    {
                        float a = Vector3.Dot(v - c, t1), b = Vector3.Dot(v - c, t2);
                        a0 = Mathf.Min(a0, a); a1 = Mathf.Max(a1, a); b0 = Mathf.Min(b0, b); b1 = Mathf.Max(b1, b);
                    }
                    s.Center = c + t1 * (a0 + a1) * 0.5f + t2 * (b0 + b1) * 0.5f;
                    s.Extents = new Vector2((a1 - a0) * 0.5f, (b1 - b0) * 0.5f);
                    s.Rotation = Quaternion.LookRotation(s.Normal, t2);
                }
                else
                {
                    s.Extents = new Vector2(Mathf.Abs(p.box2D.extent.width) * 0.5f, Mathf.Abs(p.box2D.extent.height) * 0.5f);
                }
                m_SurfaceById[p.uuid] = s;
                changed = true;
            }
            if (!changed) return;
            m_Surfaces.Clear();
            m_Surfaces.AddRange(m_SurfaceById.Values);
            SurfacesChanged?.Invoke();
        }

        /// <summary>Newell's method: robust normal of a (possibly non-convex) polygon.</summary>
        static Vector3 PolygonNormal(Vector3[] v)
        {
            if (v == null || v.Length < 3) return Vector3.zero;
            var n = Vector3.zero;
            for (int i = 0; i < v.Length; i++)
            {
                var a = v[i];
                var b = v[(i + 1) % v.Length];
                n.x += (a.y - b.y) * (a.z + b.z);
                n.y += (a.z - b.z) * (a.x + b.x);
                n.z += (a.x - b.x) * (a.y + b.y);
            }
            return n.sqrMagnitude > 1e-10f ? n.normalized : Vector3.zero;
        }

        static SurfaceKind KindFromLabel(PxrSemanticLabel label)
        {
            switch (label)
            {
                case PxrSemanticLabel.Floor: return SurfaceKind.Floor;
                case PxrSemanticLabel.Ceiling: return SurfaceKind.Ceiling;
                case PxrSemanticLabel.Wall:
                case PxrSemanticLabel.VirtualWall:
                case PxrSemanticLabel.Door:
                case PxrSemanticLabel.Window:
                    return SurfaceKind.Wall;
                case PxrSemanticLabel.Table:
                case PxrSemanticLabel.Cabinet:
                case PxrSemanticLabel.Sofa:
                case PxrSemanticLabel.Chair:
                case PxrSemanticLabel.Bed:
                    return SurfaceKind.Table;
                default: return SurfaceKind.Other;
            }
        }

        void OnVstStatus(PxrVstStatus status)
        {
            Debug.Log("[PicoPlatform] VST status " + status);
        }
#endif

        /// <summary>One-line snapshot of every input channel the runtime exposes (diagnostics).</summary>
        public string DebugInputReport()
        {
            var sb = new System.Text.StringBuilder();
#if ENABLE_PICO_XR_SDK
            try { sb.Append("active=").Append(PXR_HandTracking.GetActiveInputDevice()); }
            catch (Exception e) { sb.Append("active=ERR ").Append(e.GetType().Name); }
            foreach (var t in new[] { HandType.HandLeft, HandType.HandRight })
            {
                var loc = new HandJointLocations();
                var aim = new HandAimState();
                bool ok = false, aok = false;
                try { ok = PXR_HandTracking.GetJointLocations(t, ref loc); } catch (Exception) { }
                try { aok = PXR_HandTracking.GetAimState(t, ref aim); } catch (Exception) { }
                var aimPos = aim.aimRayPose.Position.ToVector3();
                var aimFwd = aim.aimRayPose.Orientation.ToQuat() * Vector3.forward;
                var headT = m_Head != null ? ToTracking(m_Head.transform.position) : Vector3.zero;
                sb.Append($" | {t} joints={ok}/{loc.isActive}/{loc.jointCount} aim={aok}/{aim.aimStatus} touch={aim.touchStrengthRay:F2} aimPos={aimPos:F2} aimFwd={aimFwd:F2} angFromHead={Vector3.Angle(aimPos - headT, aimFwd):F0}");
            }
            foreach (var d in UnityEngine.InputSystem.InputSystem.devices)
            {
                if (d is PicoHandInteraction h)
                    sb.Append($" | PHI[{string.Join("/", h.usages)}] tracked={h.isTracked.isPressed} pinch={h.pinchValue.ReadValue():F2} touched={h.pinchTouched.isPressed} ready={h.pinchReady.isPressed} act={h.pointerActivateValue.ReadValue():F2} aimPos={h.pointerPosition.ReadValue():F2} aimFwd={(h.pointerRotation.ReadValue() * Vector3.forward):F2}");
            }
            bool tracking = false;
            var st = new EyeTrackingState();
            int r = -99;
            try { r = PXR_MotionTracking.GetEyeTrackingState(ref tracking, ref st); } catch (Exception) { }
            sb.Append($" | eye r={r} tracking={tracking} code={st.code} started={m_EyeStarted} gazeValid={m_GazeValid}");
            if (m_GazeValid) sb.Append($" gazeDir={m_Gaze.direction:F2}");
            try
            {
                var info = new EyeTrackingDataGetInfo { displayTime = 0, flags = EyeTrackingDataGetFlags.PXR_EYE_POSITION | EyeTrackingDataGetFlags.PXR_EYE_ORIENTATION };
                var data = new EyeTrackingData { eyeDatas = new PerEyeData[(int)PerEyeUsage.EyeCount] };
                for (int i = 0; i < data.eyeDatas.Length; i++) data.eyeDatas[i].SetVersion(PXR_MotionTracking.PXR_EYE_TRACKING_API_VERSION);
                int dr = PXR_MotionTracking.GetEyeTrackingData(ref info, ref data);
                var c = data.eyeDatas[(int)PerEyeUsage.Combined];
                var q = c.pose.orientation.ToQuatFlippedZ();
                sb.Append($" data r={dr} valid={c.isPoseValid} pos={c.pose.position.ToVector3FlippedZ():F3} fwd={(q * Vector3.forward):F3}");
            }
            catch (Exception e) { sb.Append(" data ERR " + e.GetType().Name); }
            var hmd = InputDevices.GetDeviceAtXRNode(XRNode.CenterEye);
            if (hmd.isValid && hmd.TryGetFeatureValue(CommonUsages.eyesData, out Eyes eyes))
            {
                bool fp = eyes.TryGetFixationPoint(out var fix);
                bool lr = eyes.TryGetLeftEyeRotation(out var lrot);
                sb.Append($" xrEyes fix={fp}:{fix:F2} leftRot={lr}:{(lrot * Vector3.forward):F2}");
            }
            if (hmd.isValid)
            {
                hmd.TryGetFeatureValue(k_EyeGazeTracked, out bool gt);
                hmd.TryGetFeatureValue(k_EyeGazePosition, out var gp);
                hmd.TryGetFeatureValue(k_EyeGazeRotation, out var gr);
                hmd.TryGetFeatureValue(new InputFeatureUsage<Vector3>("CombinedEyeGazeVector"), out var cv);
                sb.Append($" hmdGaze tracked={gt} pos={gp:F2} fwd={(gr * Vector3.forward):F2} combinedVec={cv:F2}");
            }
            string H(HandState hs) => $"{(hs.Tracked ? "on" : "off")}{(hs.Synthetic ? "/syn" : "")}{(hs.Pinching ? "/pinch" : "")}{(hs.GrabPinching ? "/grab" : "")}{(hs.RayValid ? "/ray" : "")} str={hs.PinchStrength:F2} sysTouch={m_SawSystemTouch} ray={hs.AimRay.origin:F2}->{hs.AimRay.direction:F2}";
            sb.Append($" | L {H(LeftHand)} | R {H(RightHand)}");
            sb.Append($" | ctrlL={LeftController.Tracked} ctrlR={RightController.Tracked} handL={LeftHand.Tracked}/{LeftHand.Pinching} handR={RightHand.Tracked}/{RightHand.Pinching}");
#endif
            return sb.ToString();
        }

        public bool TryGetGaze(out Ray gaze)
        {
            gaze = m_Gaze;
            return m_GazeValid;
        }

        /// <summary>
        /// Passthrough on before the app has built anything, so launch goes from the system loading
        /// screen straight into your room instead of a black void.
        /// </summary>
        public static void EnablePassthroughEarly()
        {
#if ENABLE_PICO_XR_SDK
            try { PXR_Manager.EnableVideoSeeThrough = true; }
            catch (Exception e) { Debug.LogWarning("[PicoPlatform] Early VST failed: " + e.Message); }
#endif
        }

        /// <summary>
        /// Foveated rendering: level -1 (off) to 3 (top), optionally following the eyes (ETFR).
        /// The periphery is shaded at lower density, which is where most of the GPU time goes.
        /// </summary>
        public static bool SetFoveation(int level, bool eyeTracked)
        {
#if ENABLE_PICO_XR_SDK
            try
            {
                bool ok = PXR_FoveationRendering.SetFoveationLevel((FoveationLevel)Mathf.Clamp(level, -1, 3), eyeTracked);
                Debug.Log($"[PicoPlatform] Foveation level={level} eyeTracked={eyeTracked} ok={ok}");
                return ok;
            }
            catch (Exception e) { Debug.LogWarning("[PicoPlatform] Foveation failed: " + e.Message); }
#endif
            return false;
        }

        public void SetFoveation(bool heavyScene)
        {
            // High in Spooky Hollow, where every pixel runs a lit procedural shader; low over
            // passthrough, where the GPU has headroom and panel text stays sharpest. Following the
            // eyes when they're tracked, so full detail is wherever you look.
            SetFoveation(heavyScene ? 2 : 0, EyeTrackingAvailable && !IsEmulator);
        }

        public void SetPassthrough(bool on)
        {
            PassthroughEnabled = on;
#if ENABLE_PICO_XR_SDK
            try { PXR_Manager.EnableVideoSeeThrough = on; }
            catch (Exception e) { Debug.LogWarning("[PicoPlatform] VST toggle failed: " + e.Message); }
#endif
            if (on && m_LastNight > 0f) ApplyNight(m_LastNight, true);
        }

        public void SetPassthroughNight(float amount)
        {
            amount = Mathf.Clamp01(amount);
            if (Mathf.Abs(amount - m_LastNight) < 0.02f) return;
            ApplyNight(amount, false);
        }

        bool m_EffectUnsupported;
        float m_LastEffectTime = -1f;

        void ApplyNight(float amount, bool force)
        {
            m_LastNight = amount;
#if ENABLE_PICO_XR_SDK
            if (Application.isEditor || m_EffectUnsupported) return;
            // The runtime ramps the effect itself; a few updates per second are plenty.
            if (!force && amount > 0.001f && amount < 0.999f && Time.unscaledTime - m_LastEffectTime < 0.25f) return;
            m_LastEffectTime = Time.unscaledTime;
            try
            {
                // Colour temperature can't be combined with the others on Swan, so the cool tint
                // comes from the eye-buffer overlay; here we only dim and desaturate the feed.
                int r = PXR_MixedReality.EnableVideoSeeThroughEffect(amount > 0.001f || force);
                r |= PXR_MixedReality.SetVideoSeeThroughEffect(PxrLayerEffect.Brightness, -32f * amount, 0.2f);
                r |= PXR_MixedReality.SetVideoSeeThroughEffect(PxrLayerEffect.Saturation, -38f * amount, 0.2f);
                r |= PXR_MixedReality.SetVideoSeeThroughEffect(PxrLayerEffect.Contrast, 6f * amount, 0.2f);
                if (r != 0)
                {
                    // e.g. the PICO Emulator has no passthrough style support; the overlay still works.
                    m_EffectUnsupported = true;
                    Debug.Log("[PicoPlatform] VST colour effects unavailable (" + r + "); using overlay only.");
                }
            }
            catch (Exception e)
            {
                m_EffectUnsupported = true;
                Debug.LogWarning("[PicoPlatform] VST effect failed: " + e.Message);
            }
#endif
        }

        // ---- Anchors -------------------------------------------------------------------------------

        public async void CreateAnchor(Pose pose, Action<object> onCreated)
        {
#if ENABLE_PICO_XR_SDK
            if (!AnchorsSupported) { onCreated?.Invoke(null); return; }
            try
            {
                var (result, handle, uuid) = await PXR_MixedReality.CreateSpatialAnchorAsync(ToTracking(pose.position), ToTracking(pose.rotation));
                Debug.Log($"[PicoPlatform] Anchor create {result} {uuid}");
                onCreated?.Invoke(result == PxrResult.SUCCESS ? (object)handle : null);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PicoPlatform] Anchor create failed: " + e.Message);
                onCreated?.Invoke(null);
            }
#else
            onCreated?.Invoke(null);
#endif
        }

        public bool TryLocateAnchor(object anchor, out Pose pose)
        {
            pose = default;
#if ENABLE_PICO_XR_SDK
            if (!(anchor is ulong handle)) return false;
            try
            {
                if (PXR_MixedReality.LocateAnchor(handle, out var p, out var r) != PxrResult.SUCCESS) return false;
                if (p == Vector3.zero && r == Quaternion.identity) return false; // not tracked
                pose = new Pose(ToWorld(p), ToWorld(r));
                return true;
            }
            catch (Exception) { return false; }
#else
            return false;
#endif
        }

        public void DestroyAnchor(object anchor)
        {
#if ENABLE_PICO_XR_SDK
            if (anchor is ulong handle)
            {
                try { PXR_MixedReality.DestroyAnchor(handle); } catch (Exception) { }
            }
#endif
        }

        public void Haptic(bool right, float amplitude, float seconds)
        {
#if ENABLE_PICO_XR_SDK
            if (Application.isEditor || HandsActive) return;
            try
            {
                PXR_Input.SendHapticImpulse(right ? PXR_Input.VibrateType.RightController : PXR_Input.VibrateType.LeftController,
                    Mathf.Clamp01(amplitude), Mathf.Clamp(Mathf.RoundToInt(seconds * 1000f), 1, 1000), 170);
            }
            catch (Exception) { }
#endif
        }

        public void Shutdown()
        {
#if ENABLE_PICO_XR_SDK
            PXR_Manager.PlaneDetectionDataUpdated -= OnPlanes;
            PXR_Manager.VstDisplayStatusChanged -= OnVstStatus;
            try
            {
                if (m_EyeStarted)
                {
                    var stop = new EyeTrackingStopInfo();
                    PXR_MotionTracking.StopEyeTracking(ref stop);
                }
            }
            catch (Exception) { }
#endif
        }
    }
}
