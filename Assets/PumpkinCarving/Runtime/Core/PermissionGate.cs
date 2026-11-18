using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif

namespace PumpkinCarving
{
    /// <summary>
    /// Waits for the sensor permissions to be answered before the features that need them start.
    ///
    /// The PICO runtime asks for hand tracking, eye tracking and spatial data itself as soon as the
    /// XR session starts (logcat: "xml has requestPermissions ..." from APxrRuntime, before any app
    /// code runs), so an explanation card could only ever come after the system prompt. There is no
    /// card: the app waits for the headset's own prompt, and asks itself (no card either) only if the
    /// runtime didn't. Declined features fall back (no planes: the station starts on the floor; no
    /// eye tracking: the hand ray).
    /// </summary>
    public sealed class PermissionGate : MonoBehaviour
    {
        public const string Hands = "com.picovr.permission.HAND_TRACKING";
        public const string Eyes = "com.picovr.permission.EYE_TRACKING";
        public const string Spatial = "com.picovr.permission.SPATIAL_DATA";
        static readonly string[] k_All = { Hands, Eyes, Spatial };

        public bool Done { get; private set; }
        public readonly List<string> Denied = new List<string>();

        List<string> m_Missing;
        bool m_Focused = true;

        /// <summary>Permissions this app needs that haven't been granted yet.</summary>
        public static List<string> Missing()
        {
            var missing = new List<string>();
#if UNITY_ANDROID && !UNITY_EDITOR
            foreach (var p in k_All)
                if (!Permission.HasUserAuthorizedPermission(p)) missing.Add(p);
#endif
            return missing;
        }

        public static PermissionGate Await(Transform parent, List<string> missing)
        {
            var go = new GameObject("PermissionGate");
            go.transform.SetParent(parent, false);
            var gate = go.AddComponent<PermissionGate>();
            gate.m_Missing = missing;
            gate.m_Focused = Application.isFocused;
            gate.StartCoroutine(gate.Run());
            return gate;
        }

        void OnApplicationFocus(bool focus) => m_Focused = focus;
        void OnApplicationPause(bool paused) { if (paused) m_Focused = false; }

        IEnumerator Run()
        {
            Debug.Log($"[PermissionGate] Waiting for {string.Join(", ", m_Missing)}");
#if UNITY_ANDROID && !UNITY_EDITOR
            // 1. The runtime's prompt normally covers the app about a second after launch.
            bool prompted = false;
            for (float t = 0f; t < 5f; t += Time.unscaledDeltaTime)
            {
                if (!m_Focused) { prompted = true; break; }
                if (StillMissing().Count == 0) break;
                yield return null;
            }
            if (prompted)
            {
                // Wait it out; one prompt can chain into the next, so the app must stay in front for
                // a moment before the answers count.
                float steady = 0f, waited = 0f;
                while (steady < 0.8f && waited < 180f)
                {
                    steady = m_Focused ? steady + Time.unscaledDeltaTime : 0f;
                    waited += Time.unscaledDeltaTime;
                    yield return null;
                }
            }
            // 2. Nobody asked (or the runtime skipped some): ask now, once.
            var still = StillMissing();
            if (!prompted && still.Count > 0)
            {
                int answered = 0;
                var callbacks = new PermissionCallbacks();
                callbacks.PermissionGranted += p => answered++;
                callbacks.PermissionDenied += p => answered++;
#pragma warning disable 618
                callbacks.PermissionDeniedAndDontAskAgain += p => answered++;
#pragma warning restore 618
                callbacks.PermissionRequestDismissed += p => answered++;
                Permission.RequestUserPermissions(still.ToArray(), callbacks);
                for (float t = 0f; answered < still.Count && t < 120f; t += Time.unscaledDeltaTime)
                    yield return null;
            }
            Denied.AddRange(StillMissing());
#else
            yield return null;
#endif
            Debug.Log($"[PermissionGate] Done; denied: {(Denied.Count > 0 ? string.Join(", ", Denied) : "none")}");
            Done = true;
        }

        List<string> StillMissing()
        {
            var still = new List<string>();
#if UNITY_ANDROID && !UNITY_EDITOR
            foreach (var p in m_Missing)
                if (!Permission.HasUserAuthorizedPermission(p)) still.Add(p);
#endif
            return still;
        }
    }
}
