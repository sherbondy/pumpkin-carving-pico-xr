using TMPro;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>
    /// Title card floating in front of you over passthrough while the station is set up (on the
    /// headset, waiting for the room's tables can take a few seconds). Fades out when dismissed.
    /// </summary>
    public sealed class LoadingCard : MonoBehaviour
    {
        Camera m_Head;
        TextMeshPro m_Title, m_Status;
        float m_Alpha, m_Target = 1f;
        bool m_Placed;

        public static LoadingCard Show(Transform parent, Camera head)
        {
            var go = new GameObject("LoadingCard");
            go.transform.SetParent(parent, false);
            var c = go.AddComponent<LoadingCard>();
            c.m_Head = head;
            c.m_Title = UIText.Make(go.transform, "Carve-o'-Lantern", 0.04f, UITheme.Orange, true, TextAlignmentOptions.Center, 0.6f);
            c.m_Title.outlineWidth = 0.15f;
            c.m_Title.outlineColor = new Color32(40, 8, 0, 255);
            c.m_Title.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            c.m_Status = UIText.Make(go.transform, "Getting your pumpkin ready...", 0.016f, UITheme.Text, false, TextAlignmentOptions.Center, 0.6f);
            c.m_Status.transform.localPosition = new Vector3(0f, -0.028f, 0f);
            c.Apply();
            return c;
        }

        public void Dismiss() => m_Target = 0f;

        void LateUpdate()
        {
            var head = m_Head.transform;
            var fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            var pos = head.position + fwd.normalized * 1.3f + Vector3.down * 0.06f;
            var rot = Quaternion.LookRotation(pos - head.position, Vector3.up);
            // Lazy follow; snap when far off (the head pose can start out at identity).
            if (!m_Placed || Vector3.Angle(transform.position - head.position, pos - head.position) > 50f)
            {
                transform.SetPositionAndRotation(pos, rot);
                m_Placed = true;
            }
            else
            {
                float k = MathUtil.Damp(3f, Time.deltaTime);
                transform.SetPositionAndRotation(Vector3.Lerp(transform.position, pos, k), Quaternion.Slerp(transform.rotation, rot, k));
            }
            m_Alpha = Mathf.MoveTowards(m_Alpha, m_Target, Time.deltaTime * (m_Target > 0f ? 2f : 3f));
            Apply();
            if (m_Target <= 0f && m_Alpha <= 0f) Destroy(gameObject);
        }

        void Apply()
        {
            m_Title.alpha = m_Alpha;
            m_Status.alpha = m_Alpha * (0.65f + 0.35f * Mathf.Sin(Time.time * 3f));
        }
    }
}
