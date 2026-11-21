using System;
using System.IO;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>
    /// Gets a picture to put on the pumpkin: from the headset's gallery (the system Photo Picker),
    /// or a new one from its camera app where there is one. Both run in a small Android activity
    /// (Plugins/Android/PhotoPickerActivity.java) that reports back here by name. In the Editor a
    /// generated test picture stands in.
    /// </summary>
    public sealed class PhotoBridge : MonoBehaviour
    {
        public static PhotoBridge Instance { get; private set; }
        public bool Busy { get; private set; }
        /// <summary>The headset has a camera app that can take a photo for us.</summary>
        public bool CameraAvailable { get; private set; }

        Action<Texture2D, string> m_Done;
        // Whoever stopped waiting (back in the app with the picker still open somewhere): a photo
        // that arrives after all still goes to them.
        Action<Texture2D, string> m_Late;

        public static PhotoBridge Ensure()
        {
            if (Instance != null) return Instance;
            // UnitySendMessage finds this by name, so it must be unique and active.
            var go = new GameObject("PhotoBridge");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<PhotoBridge>();
            Instance.CameraAvailable = Instance.QueryCamera();
            return Instance;
        }

        bool QueryCamera()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var pm = activity.Call<AndroidJavaObject>("getPackageManager"))
                using (var intent = new AndroidJavaObject("android.content.Intent", "android.media.action.IMAGE_CAPTURE"))
                using (var info = intent.Call<AndroidJavaObject>("resolveActivity", pm))
                {
                    bool ok = info != null;
                    Debug.Log("[Photo] Camera app: " + ok);
                    return ok;
                }
            }
            catch (Exception e) { Debug.LogWarning("[Photo] Camera query failed: " + e.Message); return false; }
#else
            return false;
#endif
        }

        /// <summary>Asks for a picture (from the camera when <paramref name="camera"/>); <paramref name="done"/> gets it or null and why.</summary>
        public void Request(bool camera, Action<Texture2D, string> done)
        {
            if (Busy) return;
            Busy = true;
            m_Done = done;
            m_Late = null;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var classClass = new AndroidJavaClass("java.lang.Class"))
                using (var cls = classClass.CallStatic<AndroidJavaObject>("forName", "com.pumpkincarving.photo.PhotoPickerActivity"))
                using (var intent = new AndroidJavaObject("android.content.Intent", activity, cls))
                {
                    intent.Call<AndroidJavaObject>("putExtra", "mode", camera ? "camera" : "pick").Dispose();
                    activity.Call("startActivity", intent);
                }
                Debug.Log("[Photo] Requested " + (camera ? "camera" : "gallery"));
            }
            catch (Exception e)
            {
                Finish(null, e.Message);
            }
#else
            Finish(EditorPicture(), null);
#endif
        }

        /// <summary>In the Editor: the picture named by <c>-autopilotPhoto &lt;file&gt;</c>, else the generated test picture.</summary>
        static Texture2D EditorPicture()
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] != "-autopilotPhoto" || !File.Exists(args[i + 1])) continue;
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (tex.LoadImage(File.ReadAllBytes(args[i + 1]), false)) return tex;
            }
            return PhotoDesigner.TestPicture();
        }

        /// <summary>From the Android activity: "ok:&lt;path&gt;", "cancel" or "error:&lt;message&gt;".</summary>
        public void OnPhoto(string msg)
        {
            Debug.Log("[Photo] " + msg);
            if (!Busy)
            {
                // We'd stopped waiting; only a picture is worth bringing back now (and only to
                // someone who asked).
                if (m_Late == null || msg == null || !msg.StartsWith("ok:")) { m_Late = null; return; }
                Busy = true;
                m_Done = m_Late;
            }
            m_Late = null;
            if (msg != null && msg.StartsWith("ok:"))
            {
                string path = msg.Substring(3);
                try
                {
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    tex.LoadImage(File.ReadAllBytes(path), false);
                    try { File.Delete(path); } catch (Exception) { }
                    Finish(tex, null);
                }
                catch (Exception e) { Finish(null, e.Message); }
                return;
            }
            Finish(null, msg == "cancel" ? null : msg);
        }

        float m_ResumedAt = -1f;

        void OnApplicationFocus(bool focus)
        {
            if (focus && Busy) m_ResumedAt = Time.unscaledTime;
        }

        void Update()
        {
            // Back in the app with no answer from the picker (it was closed some other way).
            if (Busy && m_ResumedAt > 0f && Time.unscaledTime - m_ResumedAt > 4f)
            {
                m_ResumedAt = -1f;
                var late = m_Done;
                Finish(null, null);
                m_Late = late;
            }
        }

        void Finish(Texture2D tex, string error)
        {
            Busy = false;
            m_ResumedAt = -1f;
            var done = m_Done;
            m_Done = null;
            done?.Invoke(tex, error);
        }
    }
}
