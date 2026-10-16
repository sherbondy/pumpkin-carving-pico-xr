using System;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>
    /// "Place" mode: the whole carving station follows your gaze / ray across real surfaces.
    /// Tables take it directly; on the floor a tree-stump pedestal raises it to carving height.
    /// Pinch / trigger / click to drop it, which also creates a spatial anchor.
    /// </summary>
    public sealed class PlacementController : MonoBehaviour
    {
        public bool Active { get; private set; }
        public event Action<bool> ActiveChanged;
        public event Action Placed;

        Workbench m_Bench;
        InputHub m_Input;
        Camera m_Head;
        Transform m_Reticle;
        Material m_ReticleMat;
        Vector3 m_TargetPos;
        Quaternion m_TargetRot;
        float m_TargetPedestal;
        bool m_TargetReal, m_HasTarget;
        float m_StartTime;

        public void Init(Workbench bench, InputHub input, Camera head)
        {
            m_Bench = bench;
            m_Input = input;
            m_Head = head;
            var r = new GameObject("PlacementReticle");
            r.transform.SetParent(transform, false);
            var b = new MeshBuilder();
            for (int ring = 0; ring < 2; ring++)
            {
                float r0 = ring == 0 ? 0.20f : 0.235f, r1 = ring == 0 ? 0.215f : 0.24f;
                int start = b.VertexCount;
                for (int i = 0; i <= 64; i++)
                {
                    float a = i / 64f * MathUtil.TwoPi;
                    var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    b.AddVertex(d * r0, Vector3.up, Vector2.zero, Color.white);
                    b.AddVertex(d * r1, Vector3.up, Vector2.zero, Color.white);
                }
                for (int i = 0; i < 64; i++)
                {
                    int a = start + i * 2;
                    b.AddTriangle(a, a + 1, a + 2);
                    b.AddTriangle(a + 1, a + 3, a + 2);
                }
            }
            r.AddComponent<MeshFilter>().sharedMesh = b.ToMesh("Reticle");
            m_ReticleMat = PumpkinAssets.NewMaterial("PumpkinCarving/Unlit", "Reticle");
            m_ReticleMat.SetColor("_Color", new Color(1f, 0.6f, 0.15f, 1f));
            m_ReticleMat.SetFloat("_Pulse", 5f);
            r.AddComponent<MeshRenderer>().sharedMaterial = m_ReticleMat;
            m_Reticle = r.transform;
            r.SetActive(false);
        }

        public void Begin()
        {
            if (Active || m_Bench.Busy) return;
            Active = true;
            m_Bench.ReleaseAnchor();
            m_StartTime = Time.time;
            m_HasTarget = false;
            m_Reticle.gameObject.SetActive(true);
            AudioDirector.Instance?.PlayUI(Sfx.Whoosh, 1.3f, 0.4f);
            ActiveChanged?.Invoke(true);
        }

        public void Cancel()
        {
            if (!Active) return;
            Active = false;
            m_Reticle.gameObject.SetActive(false);
            ActiveChanged?.Invoke(false);
        }

        Pointer AimPointer()
        {
            foreach (var p in m_Input.All)
                if (p.Active && (p.Kind == PointerKind.RightController || p.Kind == PointerKind.LeftController)) return p;
            if (m_Input.RightHand.Active) return m_Input.RightHand;
            if (m_Input.LeftHand.Active) return m_Input.LeftHand;
            if (m_Input.Mouse.Active) return m_Input.Mouse;
            return null;
        }

        void Update()
        {
            if (!Active) return;
            var p = AimPointer();
            Ray ray = p != null ? p.Ray : new Ray(m_Head.transform.position, m_Head.transform.forward);
            if (SurfaceManager.Instance != null && SurfaceManager.Instance.Raycast(ray, out var hit, out var surface)
                && Vector3.Dot(hit.normal, Vector3.up) > 0.8f)
            {
                m_HasTarget = true;
                m_TargetPos = hit.point;
                var toUser = m_Head.transform.position - hit.point;
                toUser.y = 0f;
                // The pumpkin's carved face (u = 0.75 → -Z) looks towards you.
                m_TargetRot = toUser.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(-toUser.normalized, Vector3.up) : Quaternion.identity;
                bool isFloor = surface.Kind == SurfaceKind.Floor || hit.point.y < 0.25f;
                m_TargetReal = true;
                m_TargetPedestal = isFloor ? Mathf.Clamp(m_Head.transform.position.y - 0.72f, 0.5f, 1.0f) : 0f;
                m_Reticle.position = hit.point + Vector3.up * 0.004f;
                m_Reticle.rotation = m_TargetRot;
                m_Reticle.gameObject.SetActive(true);
                m_ReticleMat.SetColor("_Color", isFloor ? new Color(0.6f, 1f, 0.7f) : new Color(1f, 0.6f, 0.15f));
                // Preview: the bench hovers above the spot.
                m_Bench.SetPedestal(m_TargetPedestal, true);
                var hover = hit.point + Vector3.up * (0.06f + Mathf.Sin(Time.time * 4f) * 0.01f);
                m_Bench.transform.SetPositionAndRotation(Vector3.Lerp(m_Bench.transform.position, hover, MathUtil.Damp(12f, Time.deltaTime)),
                    Quaternion.Slerp(m_Bench.transform.rotation, m_TargetRot, MathUtil.Damp(10f, Time.deltaTime)));
            }
            else
            {
                m_HasTarget = false;
                m_Reticle.gameObject.SetActive(false);
            }

            // A pinch on a panel button (e.g. "Cancel") is for the button, not a drop point.
            bool overUI = p != null && (p.Hover is UIButton3D || p.Captured is UIButton3D);
            bool confirm = p != null && p.SelectDown && !overUI && Time.time - m_StartTime > 0.4f;
            if (confirm && m_HasTarget)
            {
                m_Bench.PlaceAt(m_TargetPos, m_TargetRot, m_TargetPedestal, m_TargetReal, true);
                Active = false;
                m_Reticle.gameObject.SetActive(false);
                ActiveChanged?.Invoke(false);
                Placed?.Invoke();
            }
        }
    }
}
