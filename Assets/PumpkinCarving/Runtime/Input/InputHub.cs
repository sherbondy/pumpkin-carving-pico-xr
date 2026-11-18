using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PumpkinCarving
{
    /// <summary>
    /// Builds pointers from the platform each frame and routes hover/select/drag to IPointerTargets.
    /// Eye-hand interaction: eye gaze (when available) aims both hands' indirect pointers and the
    /// runtime's pinch selects, so "look + pinch" works with either hand. Without eye tracking (or
    /// with the emulator's simulated eye-hand input) the hand's own aim ray is used.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class InputHub : MonoBehaviour
    {
        public static InputHub Instance { get; private set; }

        public IXRPlatform Platform { get; private set; }
        public Camera Head { get; private set; }
        public readonly Pointer LeftHand = new Pointer(PointerKind.LeftHand);
        public readonly Pointer RightHand = new Pointer(PointerKind.RightHand);
        public readonly Pointer LeftController = new Pointer(PointerKind.LeftController);
        public readonly Pointer RightController = new Pointer(PointerKind.RightController);
        public readonly Pointer Mouse = new Pointer(PointerKind.Mouse);
        public readonly List<Pointer> All = new List<Pointer>();

        /// <summary>Scripted input (autopilot / tests) overrides the mouse pointer when set.</summary>
        public Pointer Scripted { get; set; }
        public bool MouseEnabled { get; set; }
        public float MaxRayDistance = 12f;

        /// <summary>Asked before routing each pointer: true while it holds something (see ToolRack).</summary>
        public System.Func<Pointer, bool> GrabClaim;

        /// <summary>Called by touchables (pumpkin, UI) to report proximity of a tip; suppresses indirect select.</summary>
        public System.Func<Vector3, bool> IsNearTouchable;

        static readonly RaycastHit[] s_Hits = new RaycastHit[16];

        public void Init(IXRPlatform platform, Camera head)
        {
            Instance = this;
            Platform = platform;
            Head = head;
            All.Clear();
            All.Add(LeftHand);
            All.Add(RightHand);
            All.Add(LeftController);
            All.Add(RightController);
            All.Add(Mouse);
            MouseEnabled = !platform.IsDevice;
        }

        void Update()
        {
            if (Platform == null) return;
            Platform.Tick();
            UpdateHands();
            UpdateControllers();
            UpdateMouse();
            foreach (var p in All)
            {
                // A hand or controller holding a tool: its pinch/grip belongs to the tool, not the UI.
                if (GrabClaim != null && p.Active && GrabClaim(p))
                {
                    ReleaseAll(p);
                    continue;
                }
                Route(p);
            }
        }

        void UpdateHands()
        {
            bool hasGaze = Platform.TryGetGaze(out var gaze);
            UpdateHand(LeftHand, Platform.LeftHand, hasGaze, gaze);
            UpdateHand(RightHand, Platform.RightHand, hasGaze, gaze);
        }

        void UpdateHand(Pointer p, HandState h, bool hasGaze, Ray gaze)
        {
            if (!h.Tracked)
            {
                if (p.Active) ReleaseAll(p);
                p.Clear();
                return;
            }
            p.Active = true;
            // A stand-in hand (the emulator's eye-hand simulator) has no real fingertip to touch with.
            p.HasTip = !h.Synthetic;
            p.Tip = h.IndexTip;
            p.TipForward = h.IndexDirection;
            p.TipUp = h.Rotations[(int)HandJointId.IndexTip] * Vector3.up;
            p.DragAnchor = h.PinchPoint;
            p.NearTouch = p.HasTip && IsNearTouchable != null && IsNearTouchable(p.Tip);
            // The emulator's simulator aims its stand-in hand from the mouse cursor (its stand-in for
            // the eyes), so that ray wins over any eye pose the runtime may also report.
            bool useGaze = hasGaze && !h.Synthetic;
            p.RayFromEyes = useGaze || h.Synthetic;
            // Eye gaze + a real hand: the pinch freezes the gaze ray and the hand's motion drives the
            // drag (eyes jitter, hands are precise). Otherwise the ray keeps following its source.
            p.DragFromHand = useGaze;
            if (!p.Select || !p.DragFromHand) p.Ray = useGaze ? gaze : h.AimRay;
            bool pinch = h.Pinching && (!p.NearTouch || p.Select);
            p.SetSelect(pinch);
            p.SelectStrength = h.PinchStrength;
            p.SetGrab(h.GrabPinching);
            p.GrabPoint = h.PinchPoint;
            p.GrabRotation = h.Rotations[(int)HandJointId.Palm];
        }

        void UpdateControllers()
        {
            UpdateController(LeftController, Platform.LeftController);
            UpdateController(RightController, Platform.RightController);
        }

        void UpdateController(Pointer p, ControllerState c)
        {
            if (!c.Tracked)
            {
                if (p.Active) ReleaseAll(p);
                p.Clear();
                return;
            }
            p.Active = true;
            p.Ray = c.Ray;
            p.RayFromEyes = false;
            p.DragFromHand = false;
            p.HasTip = true;
            p.TipForward = c.Rotation * Vector3.forward;
            p.TipUp = c.Rotation * Vector3.up;
            p.Tip = c.Position + p.TipForward * 0.075f;
            p.DragAnchor = c.Position;
            p.NearTouch = IsNearTouchable != null && IsNearTouchable(p.Tip);
            p.SetSelect(p.Select ? c.Trigger > 0.35f : c.Trigger > 0.6f);
            p.SelectStrength = c.Trigger;
            p.SetGrab(p.Grab ? c.Grip > 0.35f : c.Grip > 0.6f);
            p.GrabPoint = c.Position + p.TipForward * 0.02f;
            p.GrabRotation = c.Rotation;
        }

        void UpdateMouse()
        {
            if (Scripted != null)
            {
                // Autopilot drives the mouse pointer's state directly.
                Mouse.Active = Scripted.Active;
                Mouse.Ray = Scripted.Ray;
                Mouse.SetSelect(Scripted.Select);
                Mouse.DragAnchor = Scripted.DragAnchor;
                Mouse.HasTip = Scripted.HasTip;
                Mouse.Tip = Scripted.Tip;
                Mouse.TipForward = Scripted.TipForward;
                Mouse.TipUp = Scripted.TipUp;
                Mouse.SetGrab(Scripted.Grab);
                Mouse.GrabPoint = Scripted.GrabPoint;
                Mouse.GrabRotation = Scripted.GrabRotation;
                return;
            }
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (!MouseEnabled || mouse == null || Head == null)
            {
                Mouse.Clear();
                return;
            }
            Mouse.Active = true;
            Vector2 pos = mouse.position.ReadValue();
            Mouse.Ray = Head.ScreenPointToRay(pos);
            Mouse.RayFromEyes = true;
            Mouse.DragAnchor = Mouse.Ray.origin + Mouse.Ray.direction * 0.5f;
            Mouse.SetSelect(mouse.leftButton.isPressed);
            Mouse.SetGrab(mouse.middleButton.isPressed);
            Mouse.HasTip = false;
        }

        void Route(Pointer p)
        {
            if (!p.Active) return;

            if (p.Captured != null)
            {
                if (p.Select)
                {
                    p.Captured.OnDrag(p);
                }
                else
                {
                    var c = p.Captured;
                    p.Captured = null;
                    c.OnRelease(p);
                }
                return;
            }

            IPointerTarget best = null;
            RaycastHit bestHit = default;
            int n = Physics.RaycastNonAlloc(p.Ray, s_Hits, MaxRayDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            float bestScore = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var hit = s_Hits[i];
                var t = hit.collider.GetComponentInParent<IPointerTarget>();
                if (t == null || !((MonoBehaviour)t).isActiveAndEnabled) continue;
                // Higher priority wins within a small distance tolerance (UI over pumpkin).
                float score = hit.distance - t.Priority * 0.05f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = t;
                    bestHit = hit;
                }
            }
            p.HasHit = best != null;
            p.HoverHit = bestHit;
            p.HitDistance = best != null ? bestHit.distance : MaxRayDistance;

            if (p.Hover != best)
            {
                p.Hover?.OnHoverExit(p);
                p.Hover = best;
            }
            if (best != null)
            {
                best.OnHover(p, bestHit);
                if (p.SelectDown)
                {
                    p.Captured = best;
                    best.OnSelect(p, bestHit);
                }
            }
        }

        void ReleaseAll(Pointer p)
        {
            if (p.Captured != null)
            {
                var c = p.Captured;
                p.Captured = null;
                c.OnRelease(p);
            }
            if (p.Hover != null)
            {
                p.Hover.OnHoverExit(p);
                p.Hover = null;
            }
        }

        public IEnumerable<Pointer> TipPointers()
        {
            foreach (var p in All)
                if (p.Active && p.HasTip) yield return p;
        }

        public Pointer DominantTipPointer()
        {
            if (RightHand.Active) return RightHand;
            if (LeftHand.Active) return LeftHand;
            if (RightController.Active) return RightController;
            if (LeftController.Active) return LeftController;
            return null;
        }

        void OnDestroy()
        {
            Platform?.Shutdown();
            if (Instance == this) Instance = null;
        }
    }
}
