using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>A picture laid on the pumpkin: what shows on the skin, and (for carving designs) how deep to carve.</summary>
    public sealed class PhotoDesign
    {
        public string Name;
        /// <summary>Shown on the skin like a taped-on print.</summary>
        public Texture2D Print;
        /// <summary>Carve depth per pixel (0 keep .. 1 right through); null for the plain photo.</summary>
        public Texture2D Depth;
        /// <summary>How it would look lit (for the panel's suggestion cards).</summary>
        public Texture2D Preview;
        /// <summary>Width and height on the pumpkin (m).</summary>
        public Vector2 Size;
        public float PrintOpacity = 0.85f;
        public bool Carves => Depth != null;

        public void Release()
        {
            if (Print != null) ObjectUtil.SafeDestroy(Print);
            if (Depth != null) ObjectUtil.SafeDestroy(Depth);
            if (Preview != null && Preview != Print) ObjectUtil.SafeDestroy(Preview);
        }
    }

    /// <summary>
    /// Turns a photo into things to carve, the way photo-pumpkin carvers do (see
    /// <see cref="PhotoConvert"/>, which first finds the photo's subject):
    ///  - Photo: the picture itself, printed on the skin to trace with the marker;
    ///  - Glow: the subject in four tones (light parts shaved thinnest so they glow brightest), the
    ///    background left as skin;
    ///  - Silhouette: the subject cut right through;
    ///  - Outline: the subject's contour as one continuous line, plus its strongest inner edges.
    /// The photo itself is ready at once (one small GPU downscale, read back without stalling); the
    /// image work runs on a worker thread at about 220 px.
    /// </summary>
    public static class PhotoDesigner
    {
        const int Work = 220;
        const float WidthM = 0.13f;

        /// <param name="photoReady">Called first, with the plain photo (its card and print can show straight away).</param>
        /// <param name="done">Called when the carving designs are ready, with all four (the photo first).</param>
        public static void Suggest(Texture2D photo, Action<PhotoDesign> photoReady, Action<List<PhotoDesign>> done)
        {
            // Downscale on the GPU (fast, filtered) and read it back asynchronously.
            float aspect = photo.width / (float)Mathf.Max(1, photo.height);
            int w = aspect >= 1f ? Work : Mathf.Max(16, Mathf.RoundToInt(Work * aspect));
            int h = aspect >= 1f ? Mathf.Max(16, Mathf.RoundToInt(Work / aspect)) : Work;
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(photo, rt);
            var size = new Vector2(WidthM, WidthM * h / w);
            if (size.y > WidthM) size = new Vector2(WidthM * w / h, WidthM);

            void Got(Color32[] px)
            {
                RenderTexture.ReleaseTemporary(rt);
                var small = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "PhotoPrint" };
                small.SetPixels32(px);
                small.Apply(false, false);
                var original = new PhotoDesign { Name = "Photo", Print = small, Preview = small, Size = size, PrintOpacity = 0.9f };
                photoReady?.Invoke(original);
                int n = w * h;
                var r = new float[n]; var g = new float[n]; var b = new float[n];
                for (int i = 0; i < n; i++) { r[i] = px[i].r / 255f; g[i] = px[i].g / 255f; b[i] = px[i].b / 255f; }
                var sw = System.Diagnostics.Stopwatch.StartNew();
                Task.Run(() => PhotoConvert.Compute(r, g, b, w, h)).ContinueWith(t => UnityMain.Post(() =>
                {
                    var list = new List<PhotoDesign> { original };
                    if (t.Exception != null) Debug.LogException(t.Exception);
                    else
                    {
                        var res = t.Result;
                        Debug.Log($"[Photo] Designs in {sw.ElapsedMilliseconds} ms: subject {res.SubjectFraction:P0}{(res.FellBack ? " (fallback)" : "")}");
                        list.Add(Make("Glow", res.Glow, w, h, size, 0.15f));
                        list.Add(Make("Silhouette", res.Silhouette, w, h, size, 0.05f));
                        list.Add(Make("Outline", res.Outline, w, h, size, 0.05f));
                    }
                    done(list);
                }));
            }

            if (SystemInfo.supportsAsyncGPUReadback)
            {
                UnityEngine.Rendering.AsyncGPUReadback.Request(rt, 0, TextureFormat.RGBA32, req =>
                {
                    if (req.hasError) { Got(ReadNow(rt, w, h)); return; }
                    Got(req.GetData<Color32>().ToArray());
                });
            }
            else Got(ReadNow(rt, w, h));
        }

        static Color32[] ReadNow(RenderTexture rt, int w, int h)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tmp = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tmp.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tmp.Apply(false, false);
            RenderTexture.active = prev;
            var px = tmp.GetPixels32();
            ObjectUtil.SafeDestroy(tmp);
            return px;
        }

        static PhotoDesign Make(string name, float[] depth, int w, int h, Vector2 size, float ink)
        {
            var d = new Texture2D(w, h, TextureFormat.R8, false, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = name + "Depth" };
            var db = new byte[w * h];
            var print = new Color32[w * h];
            var preview = new Color32[w * h];
            var skin = new Color(0.32f, 0.1f, 0.02f);
            var glow = new Color(1f, 0.78f, 0.32f);
            for (int i = 0; i < db.Length; i++)
            {
                float v = Mathf.Clamp01(depth[i]);
                db[i] = (byte)(v * 255f);
                // Printed like a pattern: darker and more opaque the deeper it's carved.
                byte g = (byte)(Mathf.Lerp(0.55f, ink, v) * 255f);
                print[i] = new Color32(g, (byte)(g * 0.9f), (byte)(g * 0.85f), (byte)(v > 0.01f ? Mathf.Lerp(120f, 235f, v) : 0f));
                // Lit: the thinner the wall, the brighter it glows.
                var c = Color.Lerp(skin, glow, Mathf.Pow(v, 0.7f));
                preview[i] = new Color32((byte)(c.r * 255f), (byte)(c.g * 255f), (byte)(c.b * 255f), 255);
            }
            d.SetPixelData(db, 0);
            d.Apply(false, true);
            var p = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = name + "Print" };
            p.SetPixels32(print);
            p.Apply(false, true);
            var pv = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = name + "Preview" };
            pv.SetPixels32(preview);
            pv.Apply(false, true);
            return new PhotoDesign { Name = name, Depth = d, Print = p, Preview = pv, Size = size, PrintOpacity = 0.8f };
        }

        /// <summary>A stand-in "photo" for the Editor: a cat looking out of a moonlit window.</summary>
        public static Texture2D TestPicture()
        {
            const int w = 320, h = 256;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var p = new Vector2(x / (float)w, y / (float)h);
                // Sky gradient and a big moon behind.
                float sky = Mathf.Lerp(0.55f, 0.85f, p.y);
                float moon = (p - new Vector2(0.62f, 0.62f)).magnitude < 0.26f ? 1f : 0f;
                float v = Mathf.Lerp(sky, 0.97f, moon);
                // The cat: body, head, ears, tail (dark).
                bool cat = Ellipse(p, new Vector2(0.42f, 0.26f), new Vector2(0.17f, 0.2f))
                           || Ellipse(p, new Vector2(0.42f, 0.55f), new Vector2(0.11f, 0.11f))
                           || Tri(p, new Vector2(0.33f, 0.6f), new Vector2(0.36f, 0.75f), new Vector2(0.41f, 0.63f))
                           || Tri(p, new Vector2(0.43f, 0.63f), new Vector2(0.48f, 0.75f), new Vector2(0.51f, 0.6f))
                           || Ellipse(p, new Vector2(0.62f, 0.14f), new Vector2(0.09f, 0.035f));
                bool eye = Ellipse(p, new Vector2(0.385f, 0.56f), new Vector2(0.018f, 0.012f)) || Ellipse(p, new Vector2(0.455f, 0.56f), new Vector2(0.018f, 0.012f));
                if (cat) v = 0.08f + 0.05f * Mathf.Sin(x * 0.3f);
                if (eye) v = 0.9f;
                // A window frame.
                if (p.x < 0.04f || p.x > 0.96f || p.y < 0.05f || p.y > 0.95f || Mathf.Abs(p.x - 0.5f) < 0.012f && !cat) v = 0.22f;
                byte b = (byte)(Mathf.Clamp01(v) * 255f);
                px[y * w + x] = new Color32(b, (byte)(b * 0.95f), (byte)Mathf.Min(255, b * 1.05f), 255);
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        static bool Ellipse(Vector2 p, Vector2 c, Vector2 r) { var d = (p - c); return (d.x * d.x) / (r.x * r.x) + (d.y * d.y) / (r.y * r.y) <= 1f; }

        static bool Tri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
            float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
            float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }
    }
}
