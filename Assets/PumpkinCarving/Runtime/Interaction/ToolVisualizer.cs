using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>
    /// Shows the current tool: riding on the fingertip / controller near the pumpkin, or as a ghost at
    /// a carving ray's cursor (mouse, emulator) with a ring showing the brush size.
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
            m_Model = CarveTools.BuildModel(m_Ctrl.Tool, m_Ctrl.Stamp, transform, m_Ctrl.SizeScale, m_Ctrl.StampText);
            m_Model.SetActive(false);
        }

        public void Punch() => m_Punch = 1f;

        // Distances from the skin (m): within touch range a fingertip is about to carve directly;
        // within hold range a hand or controller near the pumpkin shows the tool it holds.
        const float k_TouchRange = 0.06f, k_HoldRange = 0.35f;

        /// <summary>The fingertip/controller tip closest to the pumpkin's skin.</summary>
        static Pointer ClosestTip(InputHub hub, Pumpkin target, out float surfaceDist)
        {
            Pointer best = null;
            surfaceDist = float.MaxValue;
            foreach (var p in hub.All)
            {
                if (!p.Active || !p.HasTip) continue;
                float d = -target.Penetration(p.Tip, out _);
                if (p.IsController) d = Mathf.Min(d, k_HoldRange * 0.5f); // controllers always hold the tool
                if (d < surfaceDist) { surfaceDist = d; best = p; }
            }
            return best;
        }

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
                // Who holds the tool, in order:
                //  1. a direct stroke: the finger/controller doing it, at the smoothed tip the cut follows;
                //  2. a ray stroke (mouse, emulator stand-in hand): the spot being cut;
                //  3. a fingertip within touching distance of the skin (about to carve);
                //  4. a carving ray hovering the pumpkin: a ghost tool at the cursor;
                //  5. otherwise a hand or controller near the pumpkin just holds it.
                bool haveCursor = m_Ctrl.TryGetCursor(out var cpos, out var cnormal, out bool cursorCarving, out _);
                Pointer tipPointer = null;
                bool directStroke = m_Ctrl.TryGetDirectStroke(out var direct);
                if (directStroke) tipPointer = direct;
                else if (m_Ctrl.FingertipTools && !(haveCursor && cursorCarving))
                {
                    tipPointer = ClosestTip(hub, target, out float surfaceDist);
                    bool touching = tipPointer != null && surfaceDist < k_TouchRange;
                    if (!touching && (haveCursor || tipPointer == null || surfaceDist > k_HoldRange)) tipPointer = null;
                }

                if (tipPointer != null)
                {
                    show = true;
                    carving = directStroke;
                    if (m_Ctrl.TryGetWorkPose(tipPointer, out var stuck))
                    {
                        // A tool at work is drawn where it works (the knife in its slot, the gouge at
                        // its depth, a pencil on the skin), not wherever the finger has wandered.
                        pos = stuck.position;
                        rot = stuck.rotation;
                    }
                    else
                    {
                        m_Ctrl.TryGetTip(tipPointer, out pos);
                        rot = Quaternion.LookRotation(tipPointer.TipForward, tipPointer.TipUp);
                    }
                }
                else if (haveCursor)
                {
                    show = true;
                    carving = cursorCarving;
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
            float saw = 0f;
            m_Model.transform.SetPositionAndRotation(m_SmoothPos + m_SmoothRot * Vector3.forward * (saw + m_Punch * 0.01f), m_SmoothRot);

            float r = CarveTools.Get(m_Ctrl.Tool).Radius * m_Ctrl.SizeScale;
            if (m_Ctrl.Tool == CarveTool.Stamp) r = 0.02f * m_Ctrl.SizeScale;
            m_Ring.localScale = Vector3.one * Mathf.Max(r, 0.0025f) * (1f + 0.15f * m_Punch);
        }
    }
}
