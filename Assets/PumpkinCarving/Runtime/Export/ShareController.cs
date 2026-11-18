using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Scripting;

namespace PumpkinCarving
{
    /// <summary>
    /// The Share tab's exports, each kept off the critical path so the headset never stutters.
    /// The main thread only queues GPU work; pixels come back asynchronously into native memory,
    /// and every encode, mesh build and file write runs on a worker:
    ///  - Photo: a 1600 x 1600 render, JPEG-encoded straight from the readback;
    ///  - 360° GIF: 72 small renders orbiting the pumpkin (25 fps), one every other frame, then palette,
    ///    dither and LZW (the panel preview plays the spin meanwhile);
    ///  - 3D model: the carve mask is read back and rebuilt into a textured ~100k-triangle GLB,
    ///    then shown spinning on the panel.
    /// Everything lands in the headset's Pictures / Download folders (see ExportSaver).
    /// </summary>
    public sealed class ShareController : MonoBehaviour
    {
        public const int PhotoSize = 1600, GifSize = 400, GifFrames = 72, GifDelayCs = 4;

        PumpkinApp m_App;
        PumpkinPhotographer m_Photographer;
        public PumpkinPhotographer Photographer => m_Photographer;

        bool m_Busy;

        public bool Busy
        {
            get => m_Busy;
            private set
            {
                if (m_Busy == value) return;
                m_Busy = value;
                HoldGarbageCollection(value);
            }
        }
        /// <summary>Status line in English (translated by the panel); <see cref="StatusArg"/> fills its {0}.</summary>
        public string Status { get; private set; } = "";
        public string StatusArg { get; private set; } = "";
        public bool LastFailed { get; private set; }
        /// <summary>What the preview frame shows (the last photo, or the GIF's frames in turn).</summary>
        public Texture Preview { get; private set; }
        /// <summary>The last exported model and its textures, for the spinning preview.</summary>
        public Mesh ModelPreview { get; private set; }
        public Texture2D ModelAlbedo { get; private set; }
        public Texture2D ModelGlow { get; private set; }
        /// <summary>The direction the model's carving faces (pumpkin-local), so the preview can turn it towards you.</summary>
        public Vector3 ModelFacing { get; private set; } = Vector3.back;
        public event Action Flashed;

        RenderTexture m_PhotoPreview;
        readonly List<RenderTexture> m_GifPreview = new List<RenderTexture>();
        bool m_PlayGif;
        float m_GifClock;

        public void Init(PumpkinApp app)
        {
            m_App = app;
            ExportSaver.Init();
            m_Photographer = PumpkinPhotographer.Create(app);
        }

        bool CanStart => !Busy && m_App.Bench != null && m_App.Bench.Pumpkin != null && SystemInfo.supportsAsyncGPUReadback;

        public void TakePhoto() { if (CanStart) StartCoroutine(Photo()); }
        public void MakeGif() { if (CanStart) StartCoroutine(Gif()); }
        public void ExportModel() { if (CanStart) StartCoroutine(Model()); }

        void SetStatus(string english, string arg = "", bool failed = false)
        {
            Status = english;
            StatusArg = arg;
            LastFailed = failed;
        }

        static RenderTexture Target(int size, int msaa)
        {
            var desc = new RenderTextureDescriptor(size, size, RenderTextureFormat.ARGB32, msaa > 1 ? 24 : 0)
            {
                msaaSamples = msaa,
                sRGB = true,
            };
            var rt = RenderTexture.GetTemporary(desc);
            rt.filterMode = FilterMode.Bilinear;
            return rt;
        }

        static RenderTexture Keep(int size)
        {
            var rt = new RenderTexture(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { filterMode = FilterMode.Bilinear, useMipMap = false };
            rt.Create();
            return rt;
        }

        // ---- Photo --------------------------------------------------------------------------------

        IEnumerator Photo()
        {
            Busy = true;
            m_PlayGif = false;
            SetStatus("Say cheese!");
            yield return null;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            m_Photographer.Prepare();
            var msaa = Target(PhotoSize, 4);
            var flat = Target(PhotoSize, 1);
            var pose = m_Photographer.Frame(0f, out float fov);
            m_Photographer.Render(msaa, pose, fov);
            Graphics.Blit(msaa, flat);
            RenderTexture.ReleaseTemporary(msaa);
            if (m_PhotoPreview == null) m_PhotoPreview = Keep(320);
            Graphics.Blit(flat, m_PhotoPreview);
            Debug.Log($"[Share] Photo queued in {clock.Elapsed.TotalMilliseconds:F1} ms (main thread)");
            Preview = m_PhotoPreview;
            AudioDirector.Instance?.PlayUI(Sfx.Shutter, 1f, 0.7f);
            Flashed?.Invoke();

            // Read straight into native memory (no copy on the main thread); the worker encodes it.
            var pixels = new NativeArray<byte>(PhotoSize * PhotoSize * 4, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            bool done = false, ok = false;
            AsyncGPUReadback.RequestIntoNativeArray(ref pixels, flat, 0, TextureFormat.RGBA32, req =>
            {
                ok = !req.hasError;
                done = true;
            });
            while (!done) yield return null;
            RenderTexture.ReleaseTemporary(flat);
            if (!ok) { pixels.Dispose(); Fail("GPU readback failed"); yield break; }

            string name = ExportSaver.FileName(ExportKind.Photo);
            string where = null;
            Exception error = null;
            var task = Task.Run(() =>
            {
                try
                {
                    using var jpg = ImageConversion.EncodeNativeArrayToJPG(pixels, GraphicsFormat.R8G8B8A8_SRGB, PhotoSize, PhotoSize, 0, 92);
                    where = ExportSaver.Save(ExportKind.Photo, name, jpg.ToArray());
                }
                catch (Exception e) { error = e; }
            });
            while (!task.IsCompleted) yield return null;
            pixels.Dispose();
            Finish(error, "Photo saved to {0}", ExportSaver.Destination(ExportKind.Photo), where);
        }

        // ---- GIF ------------------------------------------------------------------------------------

        IEnumerator Gif()
        {
            Busy = true;
            // While filming, the preview shows each frame as it's taken; then it plays the spin.
            m_PlayGif = false;
            m_Photographer.Prepare();
            var msaa = Target(GifSize, 4);
            var flat = Target(GifSize, 1);
            var pixels = new NativeArray<byte>[GifFrames];
            int pending = GifFrames, failed = 0;
            // Every frame goes to the preview too, so it plays as smoothly as the GIF itself.
            if (m_GifPreview.Count == 0)
                for (int i = 0; i < GifFrames; i++) m_GifPreview.Add(Keep(200));
            m_GifClock = 0f;
            for (int i = 0; i < GifFrames; i++)
            {
                SetStatus("Filming a spin... {0}", $"{Mathf.RoundToInt(i * 100f / GifFrames)}%");
                var pose = m_Photographer.Frame(i * 360f / GifFrames, out float fov);
                m_Photographer.Render(msaa, pose, fov);
                Graphics.Blit(msaa, flat);
                Graphics.Blit(flat, m_GifPreview[i]);
                Preview = m_GifPreview[i];
                pixels[i] = new NativeArray<byte>(GifSize * GifSize * 4, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                AsyncGPUReadback.RequestIntoNativeArray(ref pixels[i], flat, 0, TextureFormat.RGBA32, req =>
                {
                    if (req.hasError) failed++;
                    pending--;
                });
                // One capture every other frame keeps the headset's own frames on time.
                yield return null;
                yield return null;
            }
            while (pending > 0) yield return null;
            m_PlayGif = true;
            m_GifClock = 0f;
            RenderTexture.ReleaseTemporary(msaa);
            RenderTexture.ReleaseTemporary(flat);
            AudioDirector.Instance?.PlayUI(Sfx.Shutter, 1.15f, 0.5f);
            void Dispose() { foreach (var px in pixels) px.Dispose(); }
            if (failed > 0) { Dispose(); Fail("GPU readback failed"); yield break; }

            string name = ExportSaver.FileName(ExportKind.Gif);
            string where = null;
            Exception error = null;
            float encoded = 0f;
            var task = Task.Run(() =>
            {
                try
                {
                    var frames = new byte[GifFrames][];
                    for (int i = 0; i < GifFrames; i++) frames[i] = pixels[i].ToArray();
                    var gif = GifEncoder.Encode(frames, GifSize, GifSize, GifDelayCs, p => encoded = p);
                    where = ExportSaver.Save(ExportKind.Gif, name, gif);
                }
                catch (Exception e) { error = e; }
            });
            while (!task.IsCompleted)
            {
                SetStatus("Making the GIF... {0}", $"{Mathf.RoundToInt(encoded * 100f)}%");
                yield return null;
            }
            Dispose();
            Finish(error, "GIF saved to {0}", ExportSaver.Destination(ExportKind.Gif), where);
        }

        // ---- Model ----------------------------------------------------------------------------------

        IEnumerator Model()
        {
            Busy = true;
            SetStatus("Sculpting a 3D model...");
            var pumpkin = m_App.Bench.Pumpkin;
            byte[] mask = null, skin = null;
            bool read = false;
            PumpkinModelExporter.Capture(pumpkin, (m, s) => { mask = m; skin = s; read = true; });
            var parts = PumpkinModelExporter.Parts(pumpkin);
            var shape = pumpkin.Shape;
            bool lit = pumpkin.Candle != null && pumpkin.Candle.Lit;
            var facing = pumpkin.TryGetCarveFocus(out var focus)
                ? shape.Normal(focus.x, focus.y)
                : pumpkin.transform.InverseTransformDirection(m_App.Head.transform.position - pumpkin.transform.position);
            while (!read) yield return null;
            if (mask == null) { Fail("GPU readback failed"); yield break; }

            string name = ExportSaver.FileName(ExportKind.Model);
            string where = null;
            Exception error = null;
            PumpkinModel model = null;
            int bytes = 0;
            var task = Task.Run(() =>
            {
                try
                {
                    model = PumpkinModelExporter.Build(shape, mask, skin, parts, lit);
                    var glb = model.ToGlb("CarvedPumpkin");
                    bytes = glb.Length;
                    where = ExportSaver.Save(ExportKind.Model, name, glb);
                }
                catch (Exception e) { error = e; }
            });
            while (!task.IsCompleted) yield return null;
            if (model != null)
            {
                // Hand the preview over a frame at a time (mesh, then textures) to keep frames even.
                ReleaseModelPreview();
                ModelFacing = facing;
                ModelPreview = model.ToMesh();
                yield return null;
                ModelAlbedo = model.Texture(false);
                yield return null;
                ModelGlow = model.Texture(true);
                Debug.Log($"[Share] Model: {model.Positions.Count} vertices, {model.Triangles} triangles, {bytes / 1024} KB, lit={lit}");
            }
            Finish(error, "Model saved to {0} ({1})", ExportSaver.Destination(ExportKind.Model), where, $"{bytes / (1024f * 1024f):F1} MB");
            AudioDirector.Instance?.PlayUI(Sfx.Chime, 1.2f, 0.45f);
        }

        // ---- Common ---------------------------------------------------------------------------------

        /// <summary>
        /// Exports churn through tens of MB of temporary arrays on worker threads, and a collection
        /// then stops every thread, the headset's main thread included. So while one runs the
        /// collector waits (the heap just grows a little), then catches up incrementally, a slice
        /// per frame. (The Editor doesn't allow switching it off.)
        /// </summary>
        static void HoldGarbageCollection(bool hold)
        {
            if (Application.isEditor) return;
            GarbageCollector.GCMode = hold ? GarbageCollector.Mode.Disabled : GarbageCollector.Mode.Enabled;
            if (!hold && GarbageCollector.isIncremental) GarbageCollector.CollectIncremental(1_000_000);
        }

        void Finish(Exception error, string english, string destination, string where, string extra = null)
        {
            Busy = false;
            if (error != null)
            {
                Debug.LogWarning("[Share] Export failed: " + error);
                SetStatus("Couldn't save: {0}", error.Message, true);
                return;
            }
            Debug.Log("[Share] Saved " + where);
            SetStatus(english, extra == null ? destination : destination + "|" + extra);
        }

        void Fail(string why)
        {
            Busy = false;
            Debug.LogWarning("[Share] " + why);
            SetStatus("Couldn't save: {0}", why, true);
        }

        void Update()
        {
            // The preview plays the spin (while it's encoding, and afterwards until the next photo).
            if (m_PlayGif && m_GifPreview.Count > 0)
            {
                m_GifClock += Time.deltaTime;
                int frame = (int)(m_GifClock / (GifDelayCs * 0.01f)) % m_GifPreview.Count;
                Preview = m_GifPreview[frame];
            }
        }

        void OnDestroy()
        {
            Busy = false;
            if (m_PhotoPreview != null) ProceduralBake.Release(m_PhotoPreview);
            foreach (var rt in m_GifPreview) ProceduralBake.Release(rt);
            ReleaseModelPreview();
        }

        void ReleaseModelPreview()
        {
            if (ModelPreview != null) ObjectUtil.SafeDestroy(ModelPreview);
            if (ModelAlbedo != null) ObjectUtil.SafeDestroy(ModelAlbedo);
            if (ModelGlow != null) ObjectUtil.SafeDestroy(ModelGlow);
            ModelPreview = null;
            ModelAlbedo = ModelGlow = null;
        }
    }
}
