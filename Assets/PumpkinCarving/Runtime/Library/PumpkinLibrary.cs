using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace PumpkinCarving
{
    /// <summary>One saved pumpkin.</summary>
    [Serializable]
    public sealed class LibraryEntry
    {
        public string Id;
        public int Seed;
        public int Kind;
        public int Flame;
        public bool Lit;
        public bool Displayed;
        public bool HasLid;
        /// <summary>Which way the carving faces (shell u), so displays turn it towards you.</summary>
        public float FrontU = 0.75f;
        public long Saved;

        public PumpkinKind PumpkinKind => (PumpkinKind)Kind;
    }

    [Serializable]
    sealed class LibraryIndex
    {
        public List<LibraryEntry> Entries = new List<LibraryEntry>();
        /// <summary>Deleted, but still recoverable until the next delete or the next launch.</summary>
        public List<LibraryEntry> Trash = new List<LibraryEntry>();
    }

    /// <summary>
    /// Your pumpkins, kept on the headset (persistentDataPath/library/&lt;id&gt;): a thumbnail, the
    /// carve volume (gzipped), the marker ink and the carve summary that displays and the patch
    /// lanterns use. The current pumpkin is saved when you start another, open a saved one, or
    /// leave the app; the Library tab saves on demand too.
    /// </summary>
    public sealed class PumpkinLibrary : MonoBehaviour
    {
        public static PumpkinLibrary Instance { get; private set; }
        public const int MaxEntries = 24, ThumbSize = 256;

        public IReadOnlyList<LibraryEntry> Entries => m_Index.Entries;
        public event Action Changed;
        public bool Busy => m_Saving > 0;

        LibraryIndex m_Index = new LibraryIndex();
        readonly Dictionary<string, Texture2D> m_Thumbs = new Dictionary<string, Texture2D>();
        readonly Dictionary<string, Texture2D> m_Summaries = new Dictionary<string, Texture2D>();
        string m_Root;
        int m_Saving;

        public static PumpkinLibrary Create(Transform parent)
        {
            var go = new GameObject("PumpkinLibrary");
            go.transform.SetParent(parent, false);
            var lib = go.AddComponent<PumpkinLibrary>();
            Instance = lib;
            lib.m_Root = Path.Combine(Application.persistentDataPath, "library");
            lib.LoadIndex();
            return lib;
        }

        string Dir(string id) => Path.Combine(m_Root, id);
        string IndexPath => Path.Combine(m_Root, "index.json");

        void LoadIndex()
        {
            try
            {
                if (File.Exists(IndexPath)) m_Index = JsonUtility.FromJson<LibraryIndex>(File.ReadAllText(IndexPath)) ?? new LibraryIndex();
                m_Index.Entries.RemoveAll(e => e == null || !Directory.Exists(Dir(e.Id)));
                if (m_Index.Trash == null) m_Index.Trash = new List<LibraryEntry>();
                // Deletions from last time are final now.
                foreach (var e in m_Index.Trash) if (e != null) Purge(e);
                m_Index.Trash.Clear();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Library] Index unreadable: " + e.Message);
                m_Index = new LibraryIndex();
            }
            Debug.Log($"[Library] {m_Index.Entries.Count} saved pumpkins");
        }

        void SaveIndex()
        {
            try
            {
                Directory.CreateDirectory(m_Root);
                File.WriteAllText(IndexPath, JsonUtility.ToJson(m_Index));
            }
            catch (Exception e) { Debug.LogWarning("[Library] Index not saved: " + e.Message); }
            Changed?.Invoke();
        }

        public LibraryEntry Find(string id) => id == null ? null : m_Index.Entries.Find(e => e.Id == id);

        // ---- Saving ----------------------------------------------------------------------------------------

        /// <summary>
        /// Saves <paramref name="pk"/> as <paramref name="id"/> (a new entry when null) and returns its
        /// id at once; the files are written in the background.
        /// </summary>
        public string Save(Pumpkin pk, string id, int seed, PumpkinPhotographer photographer, Action<LibraryEntry> done = null)
        {
            if (pk == null || pk.Canvas == null) return id;
            var entry = Find(id);
            if (entry == null)
            {
                entry = new LibraryEntry { Id = id ?? DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") };
                m_Index.Entries.Insert(0, entry);
            }
            else
            {
                m_Index.Entries.Remove(entry);
                m_Index.Entries.Insert(0, entry);
            }
            entry.Seed = seed;
            entry.Kind = (int)pk.Kind;
            entry.Flame = (int)pk.Candle.Style;
            entry.Lit = pk.Candle.Lit;
            entry.Saved = DateTime.UtcNow.Ticks;
            if (pk.TryGetCarveFocus(out var focus)) entry.FrontU = focus.x;
            var carver = pk.GetComponent<PumpkinCarver>();
            var lid = carver != null && carver.Lid != null ? carver.LidIsland : null;
            entry.HasLid = lid != null;
            string dir = Dir(entry.Id);
            Directory.CreateDirectory(dir);
            m_Saving++;

            int pending = 4;
            byte[] vol = null, marks = null, summary = null, thumb = null;
            void Part()
            {
                if (--pending > 0) return;
                Task.Run(() =>
                {
                    try
                    {
                        if (vol != null)
                        {
                            if (lid != null) RefillLid(vol, lid);
                            using (var fs = File.Create(Path.Combine(dir, "volume.gz")))
                            using (var gz = new GZipStream(fs, System.IO.Compression.CompressionLevel.Fastest))
                                gz.Write(vol, 0, vol.Length);
                        }
                        if (marks != null) File.WriteAllBytes(Path.Combine(dir, "marks.png"), ImageConversion.EncodeArrayToPNG(marks, UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm, (uint)CarveCanvas.MarksWidth, (uint)CarveCanvas.MarksHeight));
                        if (summary != null) File.WriteAllBytes(Path.Combine(dir, "summary.png"), ImageConversion.EncodeArrayToPNG(summary, UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm, (uint)CarveVolume.W, (uint)CarveVolume.H));
                        if (thumb != null) File.WriteAllBytes(Path.Combine(dir, "thumb.png"), ImageConversion.EncodeArrayToPNG(thumb, UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_SRGB, ThumbSize, ThumbSize));
                    }
                    catch (Exception e) { Debug.LogWarning("[Library] Save failed: " + e.Message); }
                }).ContinueWith(_ => UnityMain.Post(() =>
                {
                    m_Saving--;
                    if (m_Thumbs.TryGetValue(entry.Id, out var old)) { ObjectUtil.SafeDestroy(old); m_Thumbs.Remove(entry.Id); }
                    if (m_Summaries.TryGetValue(entry.Id, out var oldS)) { ObjectUtil.SafeDestroy(oldS); m_Summaries.Remove(entry.Id); }
                    Prune();
                    SaveIndex();
                    Debug.Log($"[Library] Saved {entry.Id} ({(PumpkinKind)entry.Kind}, lid={entry.HasLid})");
                    done?.Invoke(entry);
                }));
            }

            pk.Canvas.Volume.ReadBytes(b => { vol = b; Part(); });
            ReadRGBA(pk.Canvas.Marks, CarveCanvas.MarksWidth, CarveCanvas.MarksHeight, b => { marks = b; Part(); });
            ReadRGBA(pk.Canvas.Mask, CarveVolume.W, CarveVolume.H, b => { summary = b; Part(); });
            if (photographer != null)
            {
                var rt = RenderTexture.GetTemporary(new RenderTextureDescriptor(ThumbSize, ThumbSize, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 4 });
                var flat = RenderTexture.GetTemporary(new RenderTextureDescriptor(ThumbSize, ThumbSize, RenderTextureFormat.ARGB32, 0) { sRGB = true });
                photographer.Prepare();
                var pose = photographer.Frame(0f, out float fov);
                photographer.Render(rt, pose, fov);
                Graphics.Blit(rt, flat);
                RenderTexture.ReleaseTemporary(rt);
                AsyncGPUReadback.Request(flat, 0, TextureFormat.RGBA32, req =>
                {
                    if (!req.hasError) thumb = req.GetData<byte>().ToArray();
                    RenderTexture.ReleaseTemporary(flat);
                    Part();
                });
            }
            else Part();
            SaveIndex();
            return entry.Id;
        }

        /// <summary>The lid was cut free; put its flesh back in the saved volume so loading re-frees it.</summary>
        static void RefillLid(byte[] vol, Island lid)
        {
            int dw = CarveVolume.DW;
            var cells = new HashSet<int>();
            foreach (int packed in lid.Pixels)
            {
                int x = packed % (dw * 2) % dw, y = packed / (dw * 2);
                cells.Add(y * dw + x);
            }
            int w = CarveVolume.W, h = CarveVolume.H;
            for (int z = 0; z < CarveVolume.D; z++)
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (cells.Contains((y / 2) * dw + x / 2)) vol[(z * h + y) * w + x] = 255;
        }

        static void ReadRGBA(Texture src, int w, int h, Action<byte[]> done)
        {
            var tmp = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Graphics.Blit(src, tmp);
            AsyncGPUReadback.Request(tmp, 0, TextureFormat.RGBA32, req =>
            {
                byte[] data = req.hasError ? null : req.GetData<byte>().ToArray();
                RenderTexture.ReleaseTemporary(tmp);
                done(data);
            });
        }

        void Prune()
        {
            while (m_Index.Entries.Count > MaxEntries)
            {
                var old = m_Index.Entries[m_Index.Entries.Count - 1];
                Delete(old, false);
            }
        }

        public void Delete(LibraryEntry e, bool save = true)
        {
            m_Index.Entries.Remove(e);
            Purge(e);
            if (save) SaveIndex();
        }

        void Purge(LibraryEntry e)
        {
            try { if (Directory.Exists(Dir(e.Id))) Directory.Delete(Dir(e.Id), true); } catch (Exception) { }
            if (m_Thumbs.TryGetValue(e.Id, out var t)) { ObjectUtil.SafeDestroy(t); m_Thumbs.Remove(e.Id); }
            if (m_Summaries.TryGetValue(e.Id, out var s)) { ObjectUtil.SafeDestroy(s); m_Summaries.Remove(e.Id); }
        }

        /// <summary>The pumpkin <see cref="Remove"/> took out last, while it can still come back.</summary>
        public LibraryEntry Removed => m_Index.Trash.Count > 0 ? m_Index.Trash[m_Index.Trash.Count - 1] : null;
        int m_RemovedAt;

        /// <summary>
        /// Takes a pumpkin out of the library (the list, the displays and Spooky Hollow's patch), with
        /// a way back: <see cref="Restore"/> brings it back until the next removal or the next launch.
        /// </summary>
        public void Remove(LibraryEntry e)
        {
            if (e == null || !m_Index.Entries.Contains(e)) return;
            // Only the latest removal can be undone; earlier ones become final.
            foreach (var old in m_Index.Trash) Purge(old);
            m_Index.Trash.Clear();
            m_RemovedAt = m_Index.Entries.IndexOf(e);
            m_Index.Entries.Remove(e);
            m_Index.Trash.Add(e);
            Debug.Log($"[Library] Removed {e.Id} (undo available)");
            SaveIndex();
        }

        public bool Restore()
        {
            var e = Removed;
            if (e == null) return false;
            m_Index.Trash.Remove(e);
            m_Index.Entries.Insert(Mathf.Clamp(m_RemovedAt, 0, m_Index.Entries.Count), e);
            Debug.Log($"[Library] Restored {e.Id}");
            SaveIndex();
            return true;
        }

        public void SetDisplayed(LibraryEntry e, bool on)
        {
            e.Displayed = on;
            SaveIndex();
        }

        // ---- Loading ----------------------------------------------------------------------------------------

        public Texture2D Thumbnail(LibraryEntry e)
        {
            if (m_Thumbs.TryGetValue(e.Id, out var t) && t != null) return t;
            t = LoadPng(Path.Combine(Dir(e.Id), "thumb.png"), false, true);
            if (t != null) m_Thumbs[e.Id] = t;
            return t;
        }

        /// <summary>The carve summary as a texture (R open through, G carved depth), for displays and lanterns.</summary>
        public Texture2D Summary(LibraryEntry e)
        {
            if (m_Summaries.TryGetValue(e.Id, out var t) && t != null) return t;
            t = LoadPng(Path.Combine(Dir(e.Id), "summary.png"), true, false);
            if (t != null)
            {
                t.wrapModeU = TextureWrapMode.Repeat;
                t.wrapModeV = TextureWrapMode.Clamp;
                t.filterMode = FilterMode.Trilinear;
                m_Summaries[e.Id] = t;
            }
            return t;
        }

        public Texture2D LoadMarks(LibraryEntry e) => LoadPng(Path.Combine(Dir(e.Id), "marks.png"), true, false);

        /// <summary>Reads and unzips the saved volume on a worker.</summary>
        public void LoadVolume(LibraryEntry e, Action<byte[]> done)
        {
            string path = Path.Combine(Dir(e.Id), "volume.gz");
            Task.Run(() =>
            {
                try
                {
                    if (!File.Exists(path)) return null;
                    var data = new byte[CarveVolume.W * CarveVolume.H * CarveVolume.D];
                    using (var fs = File.OpenRead(path))
                    using (var gz = new GZipStream(fs, CompressionMode.Decompress))
                    {
                        int read = 0;
                        while (read < data.Length)
                        {
                            int n = gz.Read(data, read, data.Length - read);
                            if (n <= 0) break;
                            read += n;
                        }
                        return read == data.Length ? data : null;
                    }
                }
                catch (Exception ex) { Debug.LogWarning("[Library] Volume unreadable: " + ex.Message); return null; }
            }).ContinueWith(t => UnityMain.Post(() => done(t.Result)));
        }

        static Texture2D LoadPng(string path, bool linear, bool mips)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, mips, linear) { wrapMode = TextureWrapMode.Clamp };
                if (!tex.LoadImage(File.ReadAllBytes(path), false)) { ObjectUtil.SafeDestroy(tex); return null; }
                return tex;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Library] " + Path.GetFileName(path) + ": " + e.Message);
                return null;
            }
        }

        void OnDestroy()
        {
            foreach (var t in m_Thumbs.Values) ObjectUtil.SafeDestroy(t);
            foreach (var t in m_Summaries.Values) ObjectUtil.SafeDestroy(t);
            if (Instance == this) Instance = null;
        }
    }

    /// <summary>Runs callbacks from worker threads on the main thread.</summary>
    public sealed class UnityMain : MonoBehaviour
    {
        static readonly System.Collections.Concurrent.ConcurrentQueue<Action> s_Queue = new System.Collections.Concurrent.ConcurrentQueue<Action>();
        static UnityMain s_Instance;

        public static void Post(Action a)
        {
            s_Queue.Enqueue(a);
        }

        public static void Ensure(Transform parent)
        {
            if (s_Instance != null) return;
            var go = new GameObject("UnityMain");
            go.transform.SetParent(parent, false);
            s_Instance = go.AddComponent<UnityMain>();
        }

        void Update()
        {
            while (s_Queue.TryDequeue(out var a))
            {
                try { a(); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }
    }
}
