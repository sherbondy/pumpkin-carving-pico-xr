using System;
using System.Collections.Generic;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>Hand joints we use, in tracking space converted to world space by the platform.</summary>
    public enum HandJointId
    {
        Palm, Wrist,
        ThumbMeta, ThumbProx, ThumbDist, ThumbTip,
        IndexMeta, IndexProx, IndexInter, IndexDist, IndexTip,
        MiddleMeta, MiddleProx, MiddleInter, MiddleDist, MiddleTip,
        RingMeta, RingProx, RingInter, RingDist, RingTip,
        LittleMeta, LittleProx, LittleInter, LittleDist, LittleTip,
        Count
    }

    public sealed class HandState
    {
        public bool Tracked;
        /// <summary>
        /// A stand-in hand with no real fingers (the PICO Emulator's eye-hand simulator): it aims and
        /// pinches, but its joints are a static pose, so it can't touch things directly.
        /// </summary>
        public bool Synthetic;
        public readonly Vector3[] Joints = new Vector3[(int)HandJointId.Count];
        public readonly Quaternion[] Rotations = new Quaternion[(int)HandJointId.Count];
        public readonly float[] Radii = new float[(int)HandJointId.Count];
        /// <summary>Indirect pinch (look/point and pinch), as the headset's own UI classifies it.</summary>
        public bool Pinching;
        /// <summary>Near-field pinch for picking things up (doesn't need the hand's ray).</summary>
        public bool GrabPinching;
        /// <summary>The runtime currently shows this hand's pointing ray.</summary>
        public bool RayValid;
        public float PinchStrength;
        public Ray AimRay;
        public bool AimValid;

        public Vector3 IndexTip => Joints[(int)HandJointId.IndexTip];
        public Vector3 ThumbTip => Joints[(int)HandJointId.ThumbTip];
        public Vector3 PinchPoint => (IndexTip + ThumbTip) * 0.5f;
        public Vector3 IndexDirection => (Joints[(int)HandJointId.IndexTip] - Joints[(int)HandJointId.IndexDist]).normalized;
        public Vector3 PalmNormal => Rotations[(int)HandJointId.Palm] * Vector3.down;
    }

    public sealed class ControllerState
    {
        public bool Tracked;
        public Vector3 Position;
        public Quaternion Rotation = Quaternion.identity;
        public float Trigger;
        public float Grip;
        public bool Primary, Secondary, Menu;
        public Vector2 Stick;
        public Ray Ray => new Ray(Position, Rotation * Vector3.forward);
    }

    public enum SurfaceKind { Floor, Table, Other, Wall, Ceiling }

    public sealed class DetectedSurface
    {
        public Guid Id;
        public SurfaceKind Kind;
        public Vector3 Center;          // world
        public Quaternion Rotation;     // world; local XY is the plane, normal = Normal
        public Vector3 Normal;
        public Vector2 Extents;         // half size in plane local XY
        public Vector3[] Vertices;      // world-space polygon (may be null)
        public int[] Triangles;
        public bool IsHorizontalUp => Vector3.Dot(Normal, Vector3.up) > 0.85f;
    }

    /// <summary>
    /// Platform boundary between the experience and the PICO SDK (see PicoPlatform) or the
    /// editor/no-device fallback (EditorPlatform). Business logic never touches SDK types.
    /// All poses returned here are in Unity world space.
    /// </summary>
    public interface IXRPlatform
    {
        string Name { get; }
        bool IsDevice { get; }
        HandState LeftHand { get; }
        HandState RightHand { get; }
        ControllerState LeftController { get; }
        ControllerState RightController { get; }
        bool HandsActive { get; }
        /// <summary>
        /// A hand's joints read again just before rendering (world space), so a drawn hand sits
        /// where the real one is now. False when they aren't available (then use the HandState).
        /// </summary>
        bool LatestHandJoints(bool left, Vector3[] positions, Quaternion[] rotations);
        /// <summary>
        /// How far towards you passthrough shows nearby things (metres): a virtual hand meant to
        /// line up with the camera image of your hand is moved back by this along your view.
        /// </summary>
        float PassthroughNearOffset { get; }
        /// <summary>The tracked hand's size relative to the standard hand model (0 if unknown).</summary>
        float HandScale(bool left);

        /// <summary>Eye gaze in world space. False when eye tracking is unavailable (head gaze is used then).</summary>
        bool TryGetGaze(out Ray gaze);
        bool EyeTrackingAvailable { get; }

        bool PassthroughSupported { get; }
        bool PassthroughEnabled { get; }
        void SetPassthrough(bool on);
        /// <summary>Night grade of the camera feed. 0 = natural, 1 = full night relight.</summary>
        void SetPassthroughNight(float amount);

        bool PlaneDetectionRunning { get; }
        /// <summary>True once spatial data (planes/anchors) is known to be in app space.</summary>
        bool SpatialFrameReady { get; }
        IReadOnlyList<DetectedSurface> Surfaces { get; }
        event Action SurfacesChanged;

        bool AnchorsSupported { get; }
        void CreateAnchor(Pose pose, Action<object> onCreated);
        bool TryLocateAnchor(object anchor, out Pose pose);
        void DestroyAnchor(object anchor);

        void Haptic(bool right, float amplitude, float seconds);
        /// <summary>Starts the sensor features that need runtime permissions (after the user has been asked).</summary>
        void StartFeatures();
        /// <summary>Foveated rendering for the current scene: strong for the fill-heavy immersive world, light over passthrough.</summary>
        void SetFoveation(bool heavyScene);
        void Tick();
        void Shutdown();
    }
}
