using UnityEngine;
using UnityEngine.InputSystem;

namespace PumpkinCarving
{
    /// <summary>
    /// Desktop stand-in for head tracking: right-drag to look, WASD/QE-free move with Shift+WASD,
    /// scroll to dolly. Autopilot can take over the pose for scripted captures.
    /// </summary>
    public sealed class EditorCameraRig : MonoBehaviour
    {
        Camera m_Cam;
        float m_Yaw, m_Pitch;
        public bool Scripted { get; set; }

        public void Init(Camera cam)
        {
            m_Cam = cam;
            var t = cam.transform;
            if (t.position.sqrMagnitude < 0.01f) t.position = new Vector3(0f, 1.55f, -0.15f);
            t.rotation = Quaternion.Euler(28f, 0f, 0f);
            var e = t.rotation.eulerAngles;
            m_Yaw = e.y;
            m_Pitch = e.x > 180f ? e.x - 360f : e.x;
        }

        public void SetPose(Vector3 pos, Vector3 lookAt)
        {
            m_Cam.transform.position = pos;
            m_Cam.transform.LookAt(lookAt);
            var e = m_Cam.transform.rotation.eulerAngles;
            m_Yaw = e.y;
            m_Pitch = e.x > 180f ? e.x - 360f : e.x;
        }

        void Update()
        {
            if (Scripted || m_Cam == null) return;
            var mouse = Mouse.current;
            var kb = Keyboard.current;
            if (mouse == null) return;
            var t = m_Cam.transform;
            if (mouse.rightButton.isPressed)
            {
                var d = mouse.delta.ReadValue();
                m_Yaw += d.x * 0.15f;
                m_Pitch = Mathf.Clamp(m_Pitch - d.y * 0.15f, -80f, 80f);
                t.rotation = Quaternion.Euler(m_Pitch, m_Yaw, 0f);
            }
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f) t.position += t.forward * scroll * 0.0008f;
            if (kb != null && kb.leftShiftKey.isPressed)
            {
                var move = Vector3.zero;
                if (kb.wKey.isPressed) move += t.forward;
                if (kb.sKey.isPressed) move -= t.forward;
                if (kb.dKey.isPressed) move += t.right;
                if (kb.aKey.isPressed) move -= t.right;
                move.y = 0f;
                t.position += move.normalized * Time.deltaTime * 1.2f;
            }
        }
    }
}
