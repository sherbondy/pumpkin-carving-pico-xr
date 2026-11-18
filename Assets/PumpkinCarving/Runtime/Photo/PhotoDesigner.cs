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
    /// Turns a photo into things to carve, the way photo-pumpkin carvers do:
    ///  - Photo: the picture itself, printed on the skin to trace with the marker;
    ///  - Glow: three tones (light parts shaved thinnest so they glow brightest, mids half way,
    ///    darks left as skin), framed in a soft oval;
    ///  - Silhouette: the subject (found by Otsu's threshold, cleaned up) cut right through;
    ///  - Outline: its edges etched as glowing lines.
    /// The image work runs on a worker thread at about 200 px.
    /// </summary>
    public static class PhotoDesigner
    {
        const int Work = 200;
        const float WidthM = 0.13f;

        public static void Suggest(Texture2D photo, Action<List<PhotoDesign>> done)
        {
            // Downscale on the GPU (fast, filtered), read back once.
            float aspect = photo.width / (float)Mathf.Max(1, photo.height);
            int w = aspect >= 1f ? Work : Mathf.Max(16, Mathf.RoundToInt(Work * aspect));
            int h = aspect >= 1f ? Mathf.Max(16, Mathf.RoundToInt(Work / aspect)) : Work;
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(photo, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var small = new Texture2D(w, h, TextureFormat.RGBA32, false);
            small.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            small.Apply(false, false);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            var px = small.GetPixels32();
            var size = new Vector2(WidthM, WidthM * h / w);
            if (size.y > WidthM) size = new Vector2(WidthM * w / h, WidthM);

            Task.Run(() => Compute(px, w, h)).ContinueWith(t => UnityMain.Post(() =>
            {
                var list = new List<PhotoDesign>();
                if (t.Exception != null) Debug.LogException(t.Exception);
                // The photo itself (to trace).
                list.Add(new PhotoDesign { Name = "Photo", Print = small, Preview = small, Size = size, PrintOpacity = 0.9f });
                if (t.Exception == null)
                {
                    var r = t.Result;
                    list.Add(Make("Glow", r.Glow, w, h, size, 0.15f));
                    list.Add(Make("Silhouette", r.Silhouette, w, h, size, 0.05f));
                    list.Add(Make("Outline", r.Outline, w, h, size, 0.05f));
                }
                done(list);
            }));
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

        sealed class Result
        {
            public float[] Glow, Silhouette, Outline;
        }

        static Result Compute(Color32[] px, int w, int h)
        {
            int n = w * h;
            var gray = new float[n];
            for (int i = 0; i < n; i++) gray[i] = (0.299f * px[i].r + 0.587f * px[i].g + 0.114f * px[i].b) / 255f;
            // Stretch contrast between the 2nd and 98th percentiles, then soften.
            float lo = Percentile(gray, 0.02f), hi = Percentile(gray, 0.98f);
            for (int i = 0; i < n; i++) gray[i] = Mathf.Clamp01((gray[i] - lo) / Mathf.Max(hi - lo, 1e-3f));
            var soft = Blur(Blur(gray, w, h), w, h);
            var r = new Result();

            // Glow: three tones in a soft oval.
            float t1 = Percentile(soft, 0.36f), t2 = Percentile(soft, 0.7f);
            var levels = new int[n];
            for (int i = 0; i < n; i++) levels[i] = soft[i] > t2 ? 2 : soft[i] > t1 ? 1 : 0;
            levels = Majority(levels, w, h);
            r.Glow = new float[n];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                float ex = (x + 0.5f) / w * 2f - 1f, ey = (y + 0.5f) / h * 2f - 1f;
                float oval = 1f - Mathf.Clamp01((Mathf.Sqrt(ex * ex + ey * ey) - 0.82f) / 0.14f);
                r.Glow[i] = (levels[i] == 2 ? 0.82f : levels[i] == 1 ? 0.45f : 0f) * (oval > 0.5f ? 1f : 0f);
            }

            // Silhouette: the class that touches the border least is the subject.
            float otsu = Otsu(soft);
            var fg = new bool[n];
            int borderDark = 0, borderLight = 0;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                bool dark = soft[y * w + x] < otsu;
                if (x == 0 || y == 0 || x == w - 1 || y == h - 1) { if (dark) borderDark++; else borderLight++; }
            }
            bool subjectDark = borderDark <= borderLight;
            for (int i = 0; i < n; i++) fg[i] = (soft[i] < otsu) == subjectDark;
            fg = Dilate(Erode(fg, w, h), w, h);
            fg = KeepLargest(fg, w, h, 0.08f);
            fg = FillHoles(fg, w, h, 0.04f);
            r.Silhouette = new float[n];
            for (int i = 0; i < n; i++) r.Silhouette[i] = fg[i] ? 1f : 0f;

            // Outline: strong edges, thickened a little, specks removed.
            var mag = new float[n];
            for (int y = 1; y < h - 1; y++)
            for (int x = 1; x < w - 1; x++)
            {
                float gx = soft[(y - 1) * w + x + 1] + 2f * soft[y * w + x + 1] + soft[(y + 1) * w + x + 1]
                         - soft[(y - 1) * w + x - 1] - 2f * soft[y * w + x - 1] - soft[(y + 1) * w + x - 1];
                float gy = soft[(y + 1) * w + x - 1] + 2f * soft[(y + 1) * w + x] + soft[(y + 1) * w + x + 1]
                         - soft[(y - 1) * w + x - 1] - 2f * soft[(y - 1) * w + x] - soft[(y - 1) * w + x + 1];
                mag[y * w + x] = Mathf.Sqrt(gx * gx + gy * gy);
            }
            float edge = Mathf.Max(Percentile(mag, 0.86f), 0.08f);
            var lines = new bool[n];
            for (int i = 0; i < n; i++) lines[i] = mag[i] > edge;
            lines = RemoveSpecks(lines, w, h, 14);
            lines = Dilate(lines, w, h);
            r.Outline = new float[n];
            for (int i = 0; i < n; i++) r.Outline[i] = lines[i] ? 0.2f : 0f;
            return r;
        }

        static float Percentile(float[] a, float q)
        {
            var c = (float[])a.Clone();
            Array.Sort(c);
            return c[Mathf.Clamp((int)(q * (c.Length - 1)), 0, c.Length - 1)];
        }

        static float[] Blur(float[] a, int w, int h)
        {
            var o = new float[a.Length];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float s = 0f;
                int c = 0;
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int xx = x + dx, yy = y + dy;
                    if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                    s += a[yy * w + xx];
                    c++;
                }
                o[y * w + x] = s / c;
            }
            return o;
        }

        static int[] Majority(int[] a, int w, int h)
        {
            var o = (int[])a.Clone();
            var count = new int[3];
            for (int y = 1; y < h - 1; y++)
            for (int x = 1; x < w - 1; x++)
            {
                count[0] = count[1] = count[2] = 0;
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++) count[a[(y + dy) * w + x + dx]]++;
                int best = count[0] >= count[1] && count[0] >= count[2] ? 0 : count[1] >= count[2] ? 1 : 2;
                if (count[best] >= 5) o[y * w + x] = best;
            }
            return o;
        }

        static float Otsu(float[] a)
        {
            var hist = new int[64];
            foreach (var v in a) hist[Mathf.Clamp((int)(v * 63f), 0, 63)]++;
            float total = a.Length, sum = 0f;
            for (int i = 0; i < 64; i++) sum += i * hist[i];
            float sumB = 0f, wB = 0f, best = -1f;
            int thr = 32;
            for (int i = 0; i < 64; i++)
            {
                wB += hist[i];
                if (wB <= 0f) continue;
                float wF = total - wB;
                if (wF <= 0f) break;
                sumB += i * hist[i];
                float mB = sumB / wB, mF = (sum - sumB) / wF;
                float between = wB * wF * (mB - mF) * (mB - mF);
                if (between > best) { best = between; thr = i; }
            }
            return (thr + 0.5f) / 63f;
        }

        static bool[] Erode(bool[] a, int w, int h) => Morph(a, w, h, true);
        static bool[] Dilate(bool[] a, int w, int h) => Morph(a, w, h, false);

        static bool[] Morph(bool[] a, int w, int h, bool erode)
        {
            var o = new bool[a.Length];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                bool all = true, any = false;
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int xx = Mathf.Clamp(x + dx, 0, w - 1), yy = Mathf.Clamp(y + dy, 0, h - 1);
                    bool v = a[yy * w + xx];
                    all &= v;
                    any |= v;
                }
                o[y * w + x] = erode ? all : any;
            }
            return o;
        }

        static int[] Components(bool[] a, int w, int h, bool value, out List<int> sizes)
        {
            var label = new int[a.Length];
            sizes = new List<int> { 0 };
            var q = new Queue<int>();
            int next = 1;
            for (int s = 0; s < a.Length; s++)
            {
                if (label[s] != 0 || a[s] != value) continue;
                int id = next++, count = 0;
                label[s] = id;
                q.Enqueue(s);
                while (q.Count > 0)
                {
                    int i = q.Dequeue();
                    count++;
                    int y = i / w, x = i - y * w;
                    if (x > 0) Visit(i - 1);
                    if (x < w - 1) Visit(i + 1);
                    if (y > 0) Visit(i - w);
                    if (y < h - 1) Visit(i + w);
                    void Visit(int j)
                    {
                        if (label[j] != 0 || a[j] != value) return;
                        label[j] = id;
                        q.Enqueue(j);
                    }
                }
                sizes.Add(count);
            }
            return label;
        }

        static bool[] KeepLargest(bool[] a, int w, int h, float minFraction)
        {
            var label = Components(a, w, h, true, out var sizes);
            int max = 0;
            foreach (var s in sizes) max = Mathf.Max(max, s);
            var o = new bool[a.Length];
            for (int i = 0; i < a.Length; i++) o[i] = label[i] != 0 && sizes[label[i]] >= max * minFraction;
            return o;
        }

        static bool[] FillHoles(bool[] a, int w, int h, float maxFraction)
        {
            var label = Components(a, w, h, false, out var sizes);
            var touches = new HashSet<int>();
            for (int x = 0; x < w; x++) { touches.Add(label[x]); touches.Add(label[(h - 1) * w + x]); }
            for (int y = 0; y < h; y++) { touches.Add(label[y * w]); touches.Add(label[y * w + w - 1]); }
            var o = (bool[])a.Clone();
            for (int i = 0; i < a.Length; i++)
                if (!a[i] && !touches.Contains(label[i]) && sizes[label[i]] < a.Length * maxFraction) o[i] = true;
            return o;
        }

        static bool[] RemoveSpecks(bool[] a, int w, int h, int min)
        {
            var label = Components(a, w, h, true, out var sizes);
            var o = new bool[a.Length];
            for (int i = 0; i < a.Length; i++) o[i] = label[i] != 0 && sizes[label[i]] >= min;
            return o;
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
