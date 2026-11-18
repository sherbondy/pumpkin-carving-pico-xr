using UnityEngine;

namespace PumpkinCarving
{
    public enum PointerKind { LeftHand, RightHand, LeftController, RightController, Mouse }

    /// <summary>
    /// One input source, unified across hands, eyes, controllers and mouse:
    ///  - Ray/Select : indirect interaction (eye gaze + pinch, controller ray + trigger, mouse)
    ///  - Tip        : direct interaction (index fingertip or controller tool tip)
    ///  - DragAnchor : a world point that follows the hand while selecting (for gaze+pinch drags)
    /// </summary>
    public sealed class Pointer
    {
        public readonly PointerKind Kind;
        public bool Active;
        public bool IsRight => Kind == PointerKind.RightHand || Kind == PointerKind.RightController || Kind == PointerKind.Mouse;
        public bool IsHand => Kind == PointerKind.LeftHand || Kind == PointerKind.RightHand;
        public bool IsController => Kind == PointerKind.LeftController || Kind == PointerKind.RightController;

        public Ray Ray;
        public bool RayFromEyes;          // ray is the eye gaze (no visible ray line)
        /// <summary>
        /// Gaze + pinch with a real tracked hand: the ray freezes at the pinch and drags follow the
        /// hand's motion through <see cref="DragAnchor"/> (eyes jitter, hands are precise).
        /// </summary>
        public bool DragFromHand;
        public bool Select, SelectDown, SelectUp;
        /// <summary>When this pointer last pinched / clicked (Time.time), or -1 if it never has.</summary>
        public float LastSelectTime = -1f;
        public float SelectStrength;
        public bool Grab, GrabDown, GrabUp;
        /// <summary>Where a held object sits (between thumb and index, or in the controller) and how it's turned.</summary>
        public Vector3 GrabPoint;
        public Quaternion GrabRotation = Quaternion.identity;

        public bool HasTip;
        public Vector3 Tip;
        public Vector3 TipForward = Vector3.forward;
        public Vector3 TipUp = Vector3.up;
        public Vector3 DragAnchor;

        /// <summary>True while the tip is close to something touchable; indirect selection is suppressed.</summary>
        public bool NearTouch;

        public IPointerTarget Hover;
        public IPointerTarget Captured;
        public RaycastHit HoverHit;
        public bool HasHit;
        public float HitDistance = 10f;

        public Pointer(PointerKind kind) { Kind = kind; }

        public void SetSelect(bool value)
        {
            SelectDown = value && !Select;
            SelectUp = !value && Select;
            Select = value;
            if (SelectDown) LastSelectTime = Time.time;
        }

        public void SetGrab(bool value)
        {
            GrabDown = value && !Grab;
            GrabUp = !value && Grab;
            Grab = value;
        }

        public void Clear()
        {
            Active = false;
            SetSelect(false);
            SetGrab(false);
            HasTip = false;
            HasHit = false;
            DragFromHand = false;
        }
    }

    /// <summary>Anything a pointer ray can hover, select and drag.</summary>
    public interface IPointerTarget
    {
        int Priority { get; }
        void OnHover(Pointer p, in RaycastHit hit);
        void OnHoverExit(Pointer p);
        void OnSelect(Pointer p, in RaycastHit hit);
        void OnDrag(Pointer p);
        void OnRelease(Pointer p);
    }
}
