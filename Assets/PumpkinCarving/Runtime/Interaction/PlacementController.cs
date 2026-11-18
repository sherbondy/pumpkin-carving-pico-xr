using System;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>
    /// "Place" mode: the whole carving station follows your gaze / ray across real surfaces.
    /// Tables take it directly; on the floor a tree-stump pedestal raises it to carving height.
    /// Pinch / trigger / click to drop it, which also creates a spatial anchor.
    /// Only spots within a couple of steps count: a ray grazing the floor or a far counter would
    /// otherwise fling the station across the room. Out-of-range spots show a red ring.
    /// </summary>
    public sealed class PlacementController : MonoBehaviour
    {
        public bool Active { get; private set; }
        public event Action<bool> ActiveChanged;
        public event Action Placed;
        /// <summary>A drop was refused; the argument is the (English) reason to show.</summary>
        public event Action<string> Rejected;

        /// <summary>Farthest drop point, measured flat from your head (m).</summary>
        public const float MaxReach = 2.5f;
        /// <summary>Surfaces must be at least this far below your eyes (shelves, fridge tops).</summary>
        const float k_MinBelowEyes = 0.3f;
        /// <summary>A pinch drags the hand ray a little, so the drop uses where it pointed just before.</summary>
        const float k_PinchLookBack = 0.1f;

        Workbench m_Bench;
        InputHub m_Input;
        Camera m_Head;
        Transform m_Reticle;
        Material m_ReticleMat;
        Vector3 m_TargetPos;
        Quaternion m_TargetRot;
        float m_TargetPedestal;
        bool m_TargetReal, m_HasTarget;
        string m_Invalid;
        float m_StartTime;

        /// <summary>Why the current aim point can't take the station (null when it can, or nothing is hit).</summary>
        public string Invalid => m_Invalid;
        public bool HasTarget => m_HasTarget;

        struct Sample { public float Time; public Vector3 Pos; public Quaternion Rot; public float Pedestal; }
        readonly Sample[] m_History = new Sample[16];
        int m_HistoryCount, m_HistoryHead;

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
            m_Invalid = null;
            m_HistoryCount = 0;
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

        Pointer m_Aim;

        /// <summary>
        /// The hand or controller that pinched last aims (the one that pressed Move, or another
        /// that pinches now), so either hand can place. Before any pinch: a controller, a hand,
        /// then the mouse.
        /// </summary>
        Pointer AimPointer()
        {
            Pointer last = null;
            foreach (var p in m_Input.All)
                if (p.Active && p.LastSelectTime >= 0f && (last == null || p.LastSelectTime > last.LastSelectTime)) last = p;
            if (last != null) return last;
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
            // Aimed spots from another hand's ray aren't where this one wants it.
            if (p != m_Aim) { m_Aim = p; m_HistoryCount = 0; }
            Ray ray = p != null ? p.Ray : new Ray(m_Head.transform.position, m_Head.transform.forward);
            var head = m_Head.transform.position;
            m_HasTarget = false;
            m_Invalid = null;
            if (SurfaceManager.Instance != null && SurfaceManager.Instance.Raycast(ray, out var hit, out var surface)
                && Vector3.Dot(hit.normal, Vector3.up) > 0.8f)
            {
                var toUser = head - hit.point;
                toUser.y = 0f;
                if (toUser.magnitude > MaxReach) m_Invalid = "Too far away";
                else if (hit.point.y > head.y - k_MinBelowEyes) m_Invalid = "Too high";
                // The pumpkin's carved face (u = 0.75 → -Z) looks towards you.
                var rot = toUser.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(-toUser.normalized, Vector3.up) : Quaternion.identity;
                bool isFloor = surface.Kind == SurfaceKind.Floor || hit.point.y < 0.25f;
                m_Reticle.position = hit.point + Vector3.up * 0.004f;
                m_Reticle.rotation = rot;
                m_Reticle.gameObject.SetActive(true);
                m_ReticleMat.SetColor("_Color", m_Invalid != null ? new Color(1f, 0.22f, 0.18f) : isFloor ? new Color(0.6f, 1f, 0.7f) : new Color(1f, 0.6f, 0.15f));
                if (m_Invalid == null)
                {
                    m_HasTarget = true;
                    m_TargetPos = hit.point;
                    m_TargetRot = rot;
                    m_TargetReal = true;
                    m_TargetPedestal = isFloor ? Mathf.Clamp(head.y - 0.72f, 0.5f, 1.0f) : 0f;
                    Record();
                    // Preview: the bench hovers above the spot (out of range, it waits where it was).
                    m_Bench.SetPedestal(m_TargetPedestal, true);
                    var hover = hit.point + Vector3.up * (0.06f + Mathf.Sin(Time.time * 4f) * 0.01f);
                    m_Bench.transform.SetPositionAndRotation(Vector3.Lerp(m_Bench.transform.position, hover, MathUtil.Damp(12f, Time.deltaTime)),
                        Quaternion.Slerp(m_Bench.transform.rotation, m_TargetRot, MathUtil.Damp(10f, Time.deltaTime)));
                }
            }
            else
            {
                m_Reticle.gameObject.SetActive(false);
            }

            // A pinch on a panel button (e.g. "Cancel") is for the button, not a drop point.
            bool overUI = p != null && (p.Hover is UIButton3D || p.Captured is UIButton3D);
            bool confirm = p != null && p.SelectDown && !overUI && Time.time - m_StartTime > 0.4f;
            if (!confirm) return;
            if (TryDropPoint(out var drop))
            {
                m_Bench.PlaceAt(drop.Pos, drop.Rot, drop.Pedestal, m_TargetReal, true);
                Active = false;
                m_Reticle.gameObject.SetActive(false);
                ActiveChanged?.Invoke(false);
                Placed?.Invoke();
            }
            else if (m_Invalid != null)
            {
                AudioDirector.Instance?.PlayUI(Sfx.Undo, 0.8f, 0.5f);
                Rejected?.Invoke(m_Invalid);
            }
        }

        void Record()
        {
            m_History[m_HistoryHead] = new Sample { Time = Time.time, Pos = m_TargetPos, Rot = m_TargetRot, Pedestal = m_TargetPedestal };
            m_HistoryHead = (m_HistoryHead + 1) % m_History.Length;
            m_HistoryCount = Mathf.Min(m_HistoryCount + 1, m_History.Length);
        }

        /// <summary>
        /// The valid spot aimed at just before the pinch began (the pinch itself tugs a hand ray
        /// down), else the current one. Nothing valid in the last half second → no drop.
        /// </summary>
        bool TryDropPoint(out Sample drop)
        {
            drop = default;
            bool found = false;
            for (int i = 0; i < m_HistoryCount; i++)
            {
                var s = m_History[(m_HistoryHead - 1 - i + m_History.Length) % m_History.Length];
                if (Time.time - s.Time > 0.5f) break;
                drop = s;
                found = true;
                if (Time.time - s.Time >= k_PinchLookBack) break;
            }
            return found && (m_HasTarget || m_Invalid == null);
        }
    }
}
