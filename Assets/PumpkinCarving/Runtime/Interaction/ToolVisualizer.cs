using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>
    /// Shows the current tool: riding on the dominant fingertip / controller when it is near the
    /// pumpkin, otherwise as a ghost at the gaze/ray cursor with a ring showing the brush size.
    /// </summary>
    public sealed class ToolVisualizer : MonoBehaviour
    {
        CarvingController m_Ctrl;
        GameObject m_Model;
        Transform m_Ring;
        Material m_RingMat;
        float m_Punch;
        Vector3 m_SmoothPos;
        Quaternion m_SmoothRot = Quaternion.identity;
        bool m_HadPose;

        public void Init(CarvingController ctrl)
        {
            m_Ctrl = ctrl;
            Rebuild();
            var ring = new GameObject("BrushRing");
            ring.transform.SetParent(transform, false);
            ring.AddComponent<MeshFilter>().sharedMesh = RingMesh(48);
            m_RingMat = PumpkinAssets.NewMaterial("PumpkinCarving/Unlit", "BrushRing");
            m_RingMat.SetColor("_Color", new Color(1f, 0.75f, 0.35f, 0.9f));
            m_RingMat.SetFloat("_Pulse", 6f);
            ring.AddComponent<MeshRenderer>().sharedMaterial = m_RingMat;
            m_Ring = ring.transform;
        }

        public void Rebuild()
        {
            if (m_Model != null) Destroy(m_Model);
            m_Model = CarveTools.BuildModel(m_Ctrl.Tool, m_Ctrl.Stamp, transform);
            m_Model.SetActive(false);
        }

        public void Punch() => m_Punch = 1f;

        static Mesh RingMesh(int n)
        {
            var b = new MeshBuilder();
            for (int i = 0; i <= n; i++)
            {
                float a = i / (float)n * MathUtil.TwoPi;
                var d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                b.AddVertex(d * 0.82f, Vector3.back, new Vector2(i / (float)n, 0), Color.white);
                b.AddVertex(d * 1.0f, Vector3.back, new Vector2(i / (float)n, 1), Color.white);
            }
            for (int i = 0; i < n; i++)
            {
                int a = i * 2;
                b.AddTriangle(a, a + 2, a + 1);
                b.AddTriangle(a + 1, a + 2, a + 3);
            }
            return b.ToMesh("Ring");
        }

        void LateUpdate()
        {
            m_Punch = Mathf.MoveTowards(m_Punch, 0f, Time.deltaTime * 4f);
            var target = m_Ctrl.Target;
            var hub = InputHub.Instance;
            bool show = m_Ctrl.Active && !m_Ctrl.Locked && target != null && hub != null;
            Vector3 pos = default;
            Quaternion rot = Quaternion.identity;
            bool ring = false;
            Vector3 ringNormal = Vector3.up;
            bool carving = false;

            if (show)
            {
                show = false;
                // 1. A tip (finger/controller) near the pumpkin holds the tool.
                Pointer tipPointer = null;
                if (m_Ctrl.TryGetDirectStroke(out var direct)) tipPointer = direct;
                else
                {
                    float best = 0.35f;
                    foreach (var p in hub.All)
                    {
                        if (!p.Active || !p.HasTip) continue;
                        float d = Vector3.Distance(p.Tip, target.transform.position) - target.Shape.Rxz;
                        if (p.IsController) d = Mathf.Min(d, 0.2f); // controllers always hold the tool
                        if (d < best) { best = d; tipPointer = p; }
                    }
                }
                if (tipPointer != null)
                {
                    show = true;
                    pos = tipPointer.Tip;
                    rot = Quaternion.LookRotation(tipPointer.TipForward, tipPointer.TipUp);
                    carving = direct != null;
                }
                else if (m_Ctrl.TryGetCursor(out var cpos, out var cnormal, out carving, out _))
                {
                    // 2. Ghost tool at the gaze/ray cursor, pointing into the surface.
                    show = true;
                    pos = cpos + cnormal * (carving ? 0.0f : 0.012f);
                    var up = Vector3.ProjectOnPlane(Vector3.up, cnormal);
                    if (up.sqrMagnitude < 1e-4f) up = Vector3.forward;
                    rot = Quaternion.LookRotation(-cnormal, up) * Quaternion.Euler(-18f, 0f, 0f);
                    ring = true;
                    ringNormal = cnormal;
                    m_Ring.position = cpos + cnormal * 0.0015f;
                    m_Ring.rotation = Quaternion.LookRotation(-cnormal, up);
                }
            }

            if (m_Model != null) m_Model.SetActive(show);
            m_Ring.gameObject.SetActive(ring);
            if (!show) { m_HadPose = false; return; }

            if (!m_HadPose) { m_SmoothPos = pos; m_SmoothRot = rot; m_HadPose = true; }
            float k = MathUtil.Damp(35f, Time.deltaTime);
            m_SmoothPos = Vector3.Lerp(m_SmoothPos, pos, k);
            m_SmoothRot = Quaternion.Slerp(m_SmoothRot, rot, k);
            // Sawing motion while the knife carves; a little press for single-shot tools.
            float saw = carving && m_Ctrl.Tool == CarveTool.Knife ? Mathf.Sin(Time.time * 22f) * 0.004f : 0f;
            m_Model.transform.SetPositionAndRotation(m_SmoothPos + m_SmoothRot * Vector3.forward * (saw + m_Punch * 0.01f), m_SmoothRot);

            float r = CarveTools.Get(m_Ctrl.Tool).Radius * m_Ctrl.SizeScale;
            if (m_Ctrl.Tool == CarveTool.Stamp) r = 0.02f * m_Ctrl.SizeScale;
            m_Ring.localScale = Vector3.one * Mathf.Max(r, 0.0025f) * (1f + 0.15f * m_Punch);
        }
    }
}
