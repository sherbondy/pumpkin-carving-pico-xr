using System.IO;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>
    /// Offline video capture for the Editor: locks the game clock to a fixed frame rate (so every
    /// frame is captured no matter how long it takes to render) and writes the head camera's view
    /// to numbered JPEGs for ffmpeg. Runs after everything else so each frame is final.
    /// </summary>
    [DefaultExecutionOrder(32000)]
    public sealed class FrameRecorder : MonoBehaviour
    {
        public int Width = 1920, Height = 1080;
        public float FieldOfView = 50f;
        /// <summary>False: keep the fixed clock and count frames, but write only stills.</summary>
        public bool WriteFrames = true;
        public bool Recording { get; private set; }
        public int Frames { get; private set; }

        Camera m_Cam;
        string m_Dir;
        RenderTexture m_Rt;
        Texture2D m_Tex;

        public void Begin(Camera cam, string dir, int fps)
        {
            m_Cam = cam;
            m_Dir = dir;
            Directory.CreateDirectory(dir);
            Frames = 0;
            Time.captureFramerate = fps;
            Recording = true;
        }

        /// <summary>Stills only: the camera to render, without recording frames.</summary>
        public void Use(Camera cam) => m_Cam = cam;

        public void End()
        {
            Recording = false;
            Time.captureFramerate = 0;
        }

        void LateUpdate()
        {
            if (!Recording || m_Cam == null) return;
            if (!WriteFrames) { Frames++; return; }
            var tex = Render(Width, Height);
            File.WriteAllBytes(Path.Combine(m_Dir, $"frame_{Frames++:D5}.jpg"), tex.EncodeToJPG(94));
        }

        /// <summary>High-resolution PNG of the current frame.</summary>
        public void Still(string path, int w, int h)
        {
            if (m_Cam == null) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, Render(w, h).EncodeToPNG());
        }

        Texture2D Render(int w, int h)
        {
            if (m_Rt == null || m_Rt.width != w || m_Rt.height != h)
            {
                if (m_Rt != null) m_Rt.Release();
                m_Rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
                m_Rt.Create();
                if (m_Tex != null) Destroy(m_Tex);
                m_Tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            }
            var prev = m_Cam.targetTexture;
            float fov = m_Cam.fieldOfView;
            m_Cam.fieldOfView = FieldOfView;
            m_Cam.targetTexture = m_Rt;
            m_Cam.Render();
            m_Cam.targetTexture = prev;
            m_Cam.fieldOfView = fov;
            var active = RenderTexture.active;
            RenderTexture.active = m_Rt;
            m_Tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            m_Tex.Apply();
            RenderTexture.active = active;
            return m_Tex;
        }

        void OnDestroy()
        {
            if (Recording) End();
            if (m_Rt != null) m_Rt.Release();
        }
    }
}
