using System;
using System.Collections.Generic;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>
    /// No-device fallback used in the Unity Editor (and as a safety net). Mouse acts as gaze,
    /// left click as pinch. A simple procedural living room stands in for the passthrough feed so
    /// the mixed-reality relight can be previewed and screenshot-tested.
    /// </summary>
    public sealed class EditorPlatform : IXRPlatform
    {
        public string Name => "Editor Simulation";
        public bool IsDevice => false;
        public HandState LeftHand { get; } = new HandState();
        public HandState RightHand { get; } = new HandState();
        public ControllerState LeftController { get; } = new ControllerState();
        public ControllerState RightController { get; } = new ControllerState();
        public bool HandsActive => false;
        public bool LatestHandJoints(bool left, Vector3[] positions, Quaternion[] rotations) => false;
        public float PassthroughNearOffset => 0f;
        public float HandScale(bool left) => 0f;
        public bool EyeTrackingAvailable => false;
        public bool PassthroughSupported => true;
        public bool PassthroughEnabled { get; private set; } = true;
        public bool PlaneDetectionRunning => true;
        public bool SpatialFrameReady => true;
        public IReadOnlyList<DetectedSurface> Surfaces => m_Surfaces;
        public bool AnchorsSupported => false;
        public event Action SurfacesChanged;

        readonly List<DetectedSurface> m_Surfaces = new List<DetectedSurface>();
        readonly GameObject m_Room;
        static readonly int k_Night = Shader.PropertyToID("_PC_PassthroughNight");

        public EditorPlatform(Transform parent)
        {
            m_Room = SimulatedRoom.Build(parent, m_Surfaces);
            SurfacesChanged?.Invoke();
            Shader.SetGlobalFloat(k_Night, 0f);
        }

        public bool TryGetGaze(out Ray gaze)
        {
            gaze = default;
            return false;
        }

        public void SetPassthrough(bool on)
        {
            PassthroughEnabled = on;
            if (m_Room != null) m_Room.SetActive(on);
        }

        public void SetPassthroughNight(float amount) => Shader.SetGlobalFloat(k_Night, Mathf.Clamp01(amount));

        public void CreateAnchor(Pose pose, Action<object> onCreated) => onCreated?.Invoke(null);
        public bool TryLocateAnchor(object anchor, out Pose pose) { pose = default; return false; }
        public void DestroyAnchor(object anchor) { }
        public void Haptic(bool right, float amplitude, float seconds) { }
        public void StartFeatures() { }
        public void SetFoveation(bool heavyScene) { }
        public void Tick() { }
        public void Shutdown() { }
    }

    /// <summary>Procedural stand-in for the real room (editor only).</summary>
    public static class SimulatedRoom
    {
        public static readonly Vector3 TableCenter = new Vector3(0f, 0.74f, 0.62f);
        public static readonly Vector3 TableSize = new Vector3(1.3f, 0.04f, 0.75f);

        public static GameObject Build(Transform parent, List<DetectedSurface> surfaces)
        {
            var root = new GameObject("SimulatedPassthroughRoom");
            root.transform.SetParent(parent, false);
            var mat = PumpkinAssets.NewMaterial("PumpkinCarving/FakePassthrough", "FakePassthrough");

            void Box(string name, Vector3 c, Vector3 s, Color col, int pattern = 0)
            {
                var b = new MeshBuilder();
                ProcMesh.AddBox(b, Vector3.zero, s, Quaternion.identity, new Color(col.r, col.g, col.b, pattern / 8f));
                var go = new GameObject(name);
                go.transform.SetParent(root.transform, false);
                go.transform.localPosition = c;
                go.AddComponent<MeshFilter>().sharedMesh = b.ToMesh(name);
                go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            }

            // Living room: floor, three walls, a window, a sofa, a rug and the table we carve on.
            Box("Floor", new Vector3(0, -0.01f, 0.5f), new Vector3(6f, 0.02f, 6f), new Color(0.46f, 0.33f, 0.22f), 1);
            Box("Rug", new Vector3(0, 0.002f, 0.3f), new Vector3(2.4f, 0.01f, 1.7f), new Color(0.35f, 0.28f, 0.33f), 2);
            Box("BackWall", new Vector3(0, 1.4f, 2.6f), new Vector3(6f, 2.8f, 0.05f), new Color(0.82f, 0.80f, 0.74f));
            Box("LeftWall", new Vector3(-2.6f, 1.4f, 0.5f), new Vector3(0.05f, 2.8f, 6f), new Color(0.78f, 0.76f, 0.70f));
            Box("RightWall", new Vector3(2.6f, 1.4f, 0.5f), new Vector3(0.05f, 2.8f, 6f), new Color(0.78f, 0.76f, 0.70f));
            Box("Window", new Vector3(0.9f, 1.5f, 2.57f), new Vector3(1.2f, 1.0f, 0.02f), new Color(0.75f, 0.85f, 0.95f), 3);
            Box("Sofa", new Vector3(-1.5f, 0.25f, 1.9f), new Vector3(1.8f, 0.5f, 0.8f), new Color(0.28f, 0.36f, 0.45f));
            Box("SofaBack", new Vector3(-1.5f, 0.6f, 2.25f), new Vector3(1.8f, 0.5f, 0.2f), new Color(0.26f, 0.34f, 0.43f));
            Box("TableTop", TableCenter + Vector3.down * 0.02f, TableSize, new Color(0.50f, 0.34f, 0.20f), 1);
            foreach (var lx in new[] { -0.6f, 0.6f })
            foreach (var lz in new[] { -0.32f, 0.32f })
                Box("Leg", new Vector3(TableCenter.x + lx, 0.36f, TableCenter.z + lz), new Vector3(0.05f, 0.72f, 0.05f), new Color(0.40f, 0.27f, 0.16f));
            Box("Shelf", new Vector3(2.3f, 0.9f, 1.6f), new Vector3(0.4f, 1.8f, 1.0f), new Color(0.55f, 0.42f, 0.30f), 1);
            Box("Lamp", new Vector3(-2.2f, 0.75f, 2.2f), new Vector3(0.3f, 1.5f, 0.3f), new Color(0.9f, 0.85f, 0.7f));

            surfaces.Add(new DetectedSurface
            {
                Id = Guid.NewGuid(), Kind = SurfaceKind.Table, Center = TableCenter, Rotation = Quaternion.Euler(90, 0, 0),
                Normal = Vector3.up, Extents = new Vector2(TableSize.x / 2f, TableSize.z / 2f),
            });
            surfaces.Add(new DetectedSurface
            {
                Id = Guid.NewGuid(), Kind = SurfaceKind.Floor, Center = new Vector3(0, 0, 0.5f), Rotation = Quaternion.Euler(90, 0, 0),
                Normal = Vector3.up, Extents = new Vector2(2.5f, 2.5f),
            });
            surfaces.Add(new DetectedSurface
            {
                Id = Guid.NewGuid(), Kind = SurfaceKind.Wall, Center = new Vector3(0, 1.4f, 2.57f), Rotation = Quaternion.Euler(0, 180, 0),
                Normal = Vector3.back, Extents = new Vector2(2.5f, 1.4f),
            });
            return root;
        }
    }
}
