using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif

namespace PumpkinCarving
{
    /// <summary>
    /// Asks for the sensor permissions the way people expect: the app first comes up in your room
    /// (passthrough on), explains what each permission is for, and only when you continue does the
    /// headset show its own prompts. Hand tracking may not be allowed yet, so besides a fingertip,
    /// a pinch or a controller, simply looking at Continue for a moment presses it.
    /// In the Editor it only appears with -permissionCard (for screenshots), and grants itself.
    /// </summary>
    public sealed class PermissionGate : MonoBehaviour
    {
        public const string Hands = "com.picovr.permission.HAND_TRACKING";
        public const string Eyes = "com.picovr.permission.EYE_TRACKING";
        public const string Spatial = "com.picovr.permission.SPATIAL_DATA";
        static readonly string[] k_All = { Hands, Eyes, Spatial };

        public bool Done { get; private set; }
        public readonly List<string> Denied = new List<string>();

        const float W = 0.38f, H = 0.31f, k_Dwell = 1.4f;
        Camera m_Head;
        List<string> m_Missing;
        UIButton3D m_Continue;
        UISurface m_DwellBar;
        TextMeshPro m_Intro, m_Hint;
        float m_Dwell;
        bool m_Confirmed, m_Placed;
        Transform m_Content;

        /// <summary>Permissions this app needs that haven't been granted yet.</summary>
        public static List<string> Missing()
        {
            var missing = new List<string>();
#if UNITY_ANDROID && !UNITY_EDITOR
            foreach (var p in k_All)
                if (!Permission.HasUserAuthorizedPermission(p)) missing.Add(p);
#else
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-permissionCard") >= 0) missing.AddRange(k_All);
#endif
            return missing;
        }

        public static PermissionGate Show(Transform parent, Camera head, List<string> missing)
        {
            var go = new GameObject("PermissionGate");
            go.transform.SetParent(parent, false);
            var gate = go.AddComponent<PermissionGate>();
            gate.m_Head = head;
            gate.m_Missing = missing;
            gate.Build();
            gate.StartCoroutine(gate.Run());
            return gate;
        }

        void Build()
        {
            m_Content = new GameObject("Card").transform;
            m_Content.SetParent(transform, false);
            var bg = UISurface.Create(m_Content, "Background", new Vector2(W, H), 0.022f, 0);
            bg.Top = UITheme.PanelTop;
            bg.Bottom = UITheme.PanelBottom;
            bg.Rim = new Color(1f, 0.5f, 0.12f, 0.7f);
            bg.RimWidth = 0.002f;
            bg.Mist = 1f;
            bg.Pad = 0.03f;
            bg.Glow = new Color(1f, 0.4f, 0.05f, 0.3f);
            bg.GlowWidth = 0.02f;
            bg.Apply();
            bg.transform.localPosition = new Vector3(0f, 0f, 0.004f);
            var col = bg.gameObject.AddComponent<BoxCollider>();
            col.size = new Vector3(W, H, 0.004f);

            float left = -W / 2f + 0.018f, inner = W - 0.036f;
            var title = UIText.Make(m_Content, "Before we carve...", 0.019f, UITheme.Orange, true, TextAlignmentOptions.Left, inner);
            title.enableWordWrapping = false;
            title.outlineWidth = 0.15f;
            title.outlineColor = new Color32(40, 8, 0, 255);
            title.transform.localPosition = new Vector3(0f, H / 2f - 0.03f, 0f);
            // Intro: up to three lines from just under the title.
            const float introTop = H / 2f - 0.052f, introH = 0.042f;
            m_Intro = UIText.Make(m_Content, "Carve-o'-Lantern uses your headset's sensors to set a pumpkin on your real table and let you carve it with your hands. It doesn't save or send any of this data.",
                0.009f, UITheme.Text, false, TextAlignmentOptions.TopLeft, inner);
            m_Intro.rectTransform.sizeDelta = new Vector2(inner, introH);
            m_Intro.transform.localPosition = new Vector3(0f, introTop - introH / 2f, 0f);

            var rows = new (string perm, string icon, string head, string why)[]
            {
                (Hands, "hand", "Hand tracking", "Carve with your fingertips and press buttons."),
                (Eyes, "eye", "Eye tracking", "Look at a button and pinch to press it."),
                (Spatial, "pin", "Spatial data", "Find your tables and keep your pumpkin where you put it."),
            };
            // One row per permission, a clear gap below the intro and above the Continue row.
            float y = introTop - introH - 0.026f;
            foreach (var row in rows)
            {
                if (!m_Missing.Contains(row.perm)) continue;
                var icon = UISurface.Create(m_Content, "Icon", new Vector2(0.032f, 0.032f), 0.009f, 1);
                icon.Icon = IconFactory.Get(row.icon);
                icon.IconColor = UITheme.Orange;
                icon.IconRect = new Rect(0.18f, 0.18f, 0.64f, 0.64f);
                icon.Apply();
                icon.transform.localPosition = new Vector3(left + 0.016f, y, 0f);
                float textW = inner - 0.048f, textX = left + 0.044f + textW / 2f;
                var heading = UIText.Make(m_Content, row.head, 0.0105f, UITheme.Text, false, TextAlignmentOptions.Left, textW);
                heading.enableWordWrapping = false;
                heading.transform.localPosition = new Vector3(textX, y + 0.0075f, 0f);
                var why = UIText.Make(m_Content, row.why, 0.0082f, UITheme.TextDim, false, TextAlignmentOptions.Left, textW);
                why.enableWordWrapping = false;
                why.transform.localPosition = new Vector3(textX, y - 0.0085f, 0f);
                y -= 0.048f;
            }

            m_Continue = UIButton3D.Create(m_Content, "Continue", new Vector2(0.12f, 0.036f), "Continue", null, 0.013f);
            m_Continue.transform.localPosition = new Vector3(W / 2f - 0.018f - 0.06f, -H / 2f + 0.034f, 0f);
            CarvingPanel.StylePrimary(m_Continue);
            m_Continue.OnClick = () => m_Confirmed = true;
            m_DwellBar = UISurface.Create(m_Content, "Dwell", new Vector2(0.12f, 0.003f), 0.0015f, 2);
            m_DwellBar.Top = m_DwellBar.Bottom = UITheme.Orange;
            m_DwellBar.Pad = 0.002f;
            m_DwellBar.transform.localPosition = m_Continue.transform.localPosition + new Vector3(0f, -0.024f, 0f);
            m_DwellBar.Apply();
            m_Hint = UIText.Make(m_Content, "Look at Continue for a moment, or press it.", 0.008f, UITheme.TextDim, false, TextAlignmentOptions.Left, 0.2f);
            m_Hint.transform.localPosition = new Vector3(left + 0.1f, -H / 2f + 0.034f, 0f);
        }

        IEnumerator Run()
        {
            Debug.Log($"[PermissionGate] Showing card for {string.Join(", ", m_Missing)}");
            AudioDirector.Instance?.PlayUI(Sfx.Chime, 0.9f, 0.4f);
            // Autopilot runs: photograph the card, then carry on as if confirmed.
            var pilot = AutoPilot.FromLaunchArgs();
            if (pilot != null && (pilot.CaptureDir != null || !Application.isEditor))
            {
                yield return new WaitForSeconds(2f);
                AutoPilot.Capture(m_Head, "permission_card", m_Content);
                Debug.Log("[PermissionGate] Autopilot: continuing");
                m_Confirmed = true;
            }
            while (!m_Confirmed) yield return null;
            AudioDirector.Instance?.PlayUI(Sfx.Click, 1f, 0.5f);
            m_Continue.gameObject.SetActive(false);
            m_DwellBar.gameObject.SetActive(false);
            m_Hint.text = "";
            m_Intro.text = Loc.Tr("Answer the headset's prompts to continue.");

            int answered = 0;
#if UNITY_ANDROID && !UNITY_EDITOR
            var callbacks = new PermissionCallbacks();
            callbacks.PermissionGranted += p => answered++;
            callbacks.PermissionDenied += p => { Denied.Add(p); answered++; };
#pragma warning disable 618
            callbacks.PermissionDeniedAndDontAskAgain += p => { Denied.Add(p); answered++; };
#pragma warning restore 618
            callbacks.PermissionRequestDismissed += p => answered++;
            Permission.RequestUserPermissions(m_Missing.ToArray(), callbacks);
            float waited = 0f;
            while (answered < m_Missing.Count && waited < 120f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            // Anything left unanswered (prompt dismissed) counts as not granted.
            foreach (var p in m_Missing)
                if (!Permission.HasUserAuthorizedPermission(p) && !Denied.Contains(p)) Denied.Add(p);
#else
            yield return new WaitForSeconds(0.8f);
            answered = m_Missing.Count;
#endif
            Debug.Log($"[PermissionGate] Asked for {string.Join(", ", m_Missing)}; denied: {(Denied.Count > 0 ? string.Join(", ", Denied) : "none")}");
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.25f)
            {
                m_Content.localScale = Vector3.one * Mathf.Lerp(1f, 0.85f, t);
                yield return null;
            }
            m_Content.gameObject.SetActive(false);
            Done = true;
        }

        void LateUpdate()
        {
            // Float in front of you, a little below eye level, following lazily.
            var head = m_Head.transform;
            var fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            var pos = head.position + fwd.normalized * 0.85f + Vector3.down * 0.08f;
            var rot = Quaternion.LookRotation(pos - head.position, Vector3.up);
            if (!m_Placed || Vector3.Angle(transform.position - head.position, pos - head.position) > 35f)
            {
                transform.SetPositionAndRotation(pos, rot);
                m_Placed = true;
            }
            else
            {
                float k = MathUtil.Damp(2.5f, Time.deltaTime);
                transform.SetPositionAndRotation(Vector3.Lerp(transform.position, pos, k), Quaternion.Slerp(transform.rotation, rot, k));
            }

            // Look-to-press: works before hand tracking is allowed.
            if (m_Continue == null || !m_Continue.gameObject.activeInHierarchy || m_Confirmed) return;
            bool looking = Physics.Raycast(new Ray(head.position, head.forward), out var hit, 3f)
                           && hit.collider.transform.IsChildOf(m_Continue.transform);
            m_Dwell = looking ? m_Dwell + Time.deltaTime : Mathf.MoveTowards(m_Dwell, 0f, Time.deltaTime * 2f);
            float k01 = Mathf.Clamp01(m_Dwell / k_Dwell);
            m_DwellBar.Size = new Vector2(Mathf.Max(0.002f, 0.12f * k01), 0.003f);
            m_DwellBar.transform.localPosition = m_Continue.transform.localPosition + new Vector3(-0.06f + 0.06f * k01, -0.024f, 0f);
            m_DwellBar.Opacity = k01 > 0.01f ? 1f : 0f;
            m_DwellBar.Apply();
            m_Continue.Pulse = 0.55f + k01 * 0.6f;
            if (m_Dwell >= k_Dwell) m_Continue.SimulateClick();
        }
    }
}
