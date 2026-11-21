using System;
using System.Collections.Generic;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>
    /// Stencil lettering for the Stamps tool: words in a rounded single-stroke alphabet (A–Z, 0–9),
    /// drawn thick, with bridges left across the stroke of every letter that encloses a hole (A, B,
    /// D, O, P, Q, R, 0, 4, 6, 8, 9...). A bridge is uncut skin joining the letter's centre to the
    /// pumpkin around it, so the centre of an O stays put when the O is cut, and an ink guide never
    /// invites a cut that would drop it out.
    ///
    /// Design space as everywhere: metres on the skin, +y towards the stem, centred on the stamp.
    /// <see cref="Mask"/> is what a cut removes (1 = right through); <see cref="Contours"/> are the
    /// outlines of the same pieces, for marker ink: each becomes a region, the bridges stay clear.
    /// </summary>
    public static class LetterStamp
    {
        public const int MaxLength = 8;
        /// <summary>Grid units: a letter is 4 wide and 6 tall.</summary>
        const float Unit = 1f / 6f, Stroke = 0.95f, Advance = 6.0f;
        /// <summary>Raster resolution (pixels per grid unit).</summary>
        const int PxPerUnit = 12;
        /// <summary>Widest a word gets on the pumpkin (m); longer words shrink to fit.</summary>
        const float MaxWidth = 0.2f;

        public static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new System.Text.StringBuilder();
            foreach (char ch in s.ToUpperInvariant())
            {
                if (sb.Length >= MaxLength) break;
                if (Glyph(ch) != null || ch == ' ') sb.Append(ch);
            }
            return sb.ToString().Trim();
        }

        sealed class Built
        {
            public string Text;
            public float Size;
            public Texture2D Mask;
            public List<Vector2[]> Contours;
            public Vector2 Extent;
        }

        static readonly List<Built> s_Cache = new List<Built>();

        /// <summary>What a cut takes out (R8, 1 = through), and its width and height on the skin (m).</summary>
        public static Texture2D Mask(string text, float letterHeight, out Vector2 extent)
        {
            var b = Build(text, letterHeight);
            extent = b.Extent;
            return b.Mask;
        }

        /// <summary>The outlines of the cut pieces (design space, m), for an ink guide.</summary>
        public static List<Vector2[]> Contours(string text, float letterHeight) => Build(text, letterHeight).Contours;

        /// <summary>A preview of the word for buttons (R8: tint it); the caller owns it.</summary>
        public static Texture2D Preview(string text)
        {
            var m = Build(text, 0.04f).Mask;
            var copy = new Texture2D(m.width, m.height, TextureFormat.R8, false, true) { wrapMode = TextureWrapMode.Clamp };
            copy.SetPixelData(m.GetRawTextureData<byte>(), 0);
            copy.Apply(false, false);
            return copy;
        }

        static Built Build(string text, float letterHeight)
        {
            text = Clean(text);
            foreach (var c in s_Cache) if (c.Text == text && Mathf.Approximately(c.Size, letterHeight)) return c;
            if (s_Cache.Count >= 6)
            {
                if (s_Cache[0].Mask != null) ObjectUtil.SafeDestroy(s_Cache[0].Mask);
                s_Cache.RemoveAt(0);
            }
            int n = Mathf.Max(1, text.Length);
            float widthUnits = n * Advance - (Advance - 4f - Stroke) + Stroke;
            // Long words shrink to fit the front of the pumpkin.
            float unitM = letterHeight * Unit;
            if (widthUnits * unitM > MaxWidth) unitM = MaxWidth / widthUnits;
            float pad = 1.6f;
            int w = Mathf.CeilToInt((widthUnits + 2f * pad) * PxPerUnit), h = Mathf.CeilToInt((6f + Stroke + 2f * pad) * PxPerUnit);
            var ink = new bool[w * h];
            float ox = pad + Stroke / 2f, oy = pad + Stroke / 2f;
            for (int c = 0; c < text.Length; c++)
            {
                var strokes = Glyph(text[c]);
                if (strokes == null) continue;
                float x0 = ox + c * Advance;
                foreach (var line in strokes)
                    for (int i = 0; i + 1 < line.Length; i++)
                        Thick(ink, w, h, new Vector2(x0 + line[i].x, oy + line[i].y), new Vector2(x0 + line[i + 1].x, oy + line[i + 1].y), Stroke / 2f);
            }
            Bridge(ink, w, h, Mathf.RoundToInt(0.72f * PxPerUnit));

            var mask = new Texture2D(w, h, TextureFormat.R8, false, true) { name = "LetterStamp", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new byte[w * h];
            for (int i = 0; i < px.Length; i++) px[i] = ink[i] ? (byte)255 : (byte)0;
            mask.SetPixelData(px, 0);
            mask.Apply(false, false);

            float pxM = unitM / PxPerUnit;
            var extent = new Vector2(w * pxM, h * pxM);
            var contours = new List<Vector2[]>();
            foreach (var loop in Trace(ink, w, h))
            {
                if (loop.Count < 8) continue;
                var pts = new List<Vector2>();
                for (int i = 0; i < loop.Count; i += 2)
                    pts.Add(new Vector2((loop[i].x - w / 2f) * pxM, (loop[i].y - h / 2f) * pxM));
                contours.Add(pts.ToArray());
            }
            var built = new Built { Text = text, Size = letterHeight, Mask = mask, Contours = contours, Extent = extent };
            s_Cache.Add(built);
            return built;
        }

        static void Thick(bool[] ink, int w, int h, Vector2 a, Vector2 b, float r)
        {
            a *= PxPerUnit; b *= PxPerUnit; r *= PxPerUnit;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - r - 1)), x1 = Mathf.Min(w - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + r + 1));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - r - 1)), y1 = Mathf.Min(h - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + r + 1));
            var ab = b - a;
            float len2 = Mathf.Max(ab.sqrMagnitude, 1e-6f);
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
                if ((p - a - ab * t).sqrMagnitude <= r * r) ink[y * w + x] = true;
            }
        }

        /// <summary>
        /// For every enclosed hole, clears gaps through the stroke to the outside: the shortest way
        /// out, and the opposite way too when there is one (two bridges, like a classic stencil O).
        /// </summary>
        static void Bridge(bool[] ink, int w, int h, int width)
        {
            for (int pass = 0; pass < 12; pass++)
            {
                var label = Label(ink, w, h, out var sizes, out var outside);
                int hole = -1;
                for (int id = 1; id < sizes.Count; id++) if (!outside.Contains(id) && sizes[id] > 4) { hole = id; break; }
                if (hole < 0) return;
                // The hole's centre.
                double sx = 0, sy = 0;
                int count = 0;
                for (int i = 0; i < ink.Length; i++) if (label[i] == hole) { sx += i % w; sy += i / w; count++; }
                int cx = (int)(sx / count), cy = (int)(sy / count);
                if (label[cy * w + cx] != hole)
                {
                    // An odd-shaped hole: start from its pixel nearest the centre.
                    float best = float.MaxValue;
                    for (int i = 0; i < ink.Length; i++)
                    {
                        if (label[i] != hole) continue;
                        float d = (i % w - cx) * (i % w - cx) + (i / w - cy) * (i / w - cy);
                        if (d < best) { best = d; cx = i % w; cy = i / w; }
                    }
                }
                var dirs = new[] { new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1) };
                int bestDir = -1, bestLen = int.MaxValue;
                var lens = new int[4];
                for (int d = 0; d < 4; d++)
                {
                    lens[d] = Crossing(ink, label, outside, w, h, cx, cy, dirs[d]);
                    if (lens[d] > 0 && lens[d] < bestLen) { bestLen = lens[d]; bestDir = d; }
                }
                if (bestDir < 0) return;
                Clear(ink, w, h, cx, cy, dirs[bestDir], lens[bestDir], width, label, hole);
                int opposite = bestDir ^ 1;
                if (lens[opposite] > 0 && lens[opposite] < bestLen * 2.2f) Clear(ink, w, h, cx, cy, dirs[opposite], lens[opposite], width, label, hole);
            }
        }

        /// <summary>Steps from a hole's centre in one direction: how far until the outside (0: never).</summary>
        static int Crossing(bool[] ink, int[] label, HashSet<int> outside, int w, int h, int x, int y, Vector2Int d)
        {
            bool crossed = false;
            for (int k = 1; ; k++)
            {
                int xx = x + d.x * k, yy = y + d.y * k;
                if (xx < 0 || yy < 0 || xx >= w || yy >= h) return 0;
                int i = yy * w + xx;
                if (ink[i]) { crossed = true; continue; }
                if (crossed && outside.Contains(label[i])) return k;
                if (crossed) return 0; // into another hole: not this way
            }
        }

        static void Clear(bool[] ink, int w, int h, int x, int y, Vector2Int d, int len, int width, int[] label, int hole)
        {
            int half = width / 2;
            for (int k = 0; k <= len; k++)
            for (int s = -half; s <= half; s++)
            {
                int xx = x + d.x * k + (d.y != 0 ? s : 0), yy = y + d.y * k + (d.x != 0 ? s : 0);
                if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                ink[yy * w + xx] = false;
            }
        }

        /// <summary>Labels the clear (non-ink) areas; <paramref name="outside"/> are those touching the edge.</summary>
        static int[] Label(bool[] ink, int w, int h, out List<int> sizes, out HashSet<int> outside)
        {
            var label = new int[w * h];
            sizes = new List<int> { 0 };
            outside = new HashSet<int>();
            var q = new Queue<int>();
            int next = 1;
            for (int s = 0; s < label.Length; s++)
            {
                if (ink[s] || label[s] != 0) continue;
                int id = next++, count = 0;
                bool edge = false;
                label[s] = id;
                q.Enqueue(s);
                while (q.Count > 0)
                {
                    int i = q.Dequeue();
                    count++;
                    int y = i / w, x = i - y * w;
                    if (x == 0 || y == 0 || x == w - 1 || y == h - 1) edge = true;
                    if (x > 0) Visit(i - 1);
                    if (x < w - 1) Visit(i + 1);
                    if (y > 0) Visit(i - w);
                    if (y < h - 1) Visit(i + w);
                    void Visit(int j)
                    {
                        if (ink[j] || label[j] != 0) return;
                        label[j] = id;
                        q.Enqueue(j);
                    }
                }
                sizes.Add(count);
                if (edge) outside.Add(id);
            }
            return label;
        }

        /// <summary>Closed outlines of the ink (marching squares), in pixel coordinates.</summary>
        static List<List<Vector2>> Trace(bool[] ink, int w, int h)
        {
            bool At(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && ink[y * w + x];
            // Edges between cell corners, keyed by their midpoint (doubled to stay integral).
            var next = new Dictionary<long, long>();
            long Key(int x2, int y2) => ((long)x2 << 32) | (uint)y2;
            void Edge(int ax, int ay, int bx, int by) { next[Key(ax, ay)] = Key(bx, by); }
            for (int y = -1; y < h; y++)
            for (int x = -1; x < w; x++)
            {
                // Corners (pixel centres) of the cell: 1 bl, 2 br, 4 tr, 8 tl.
                int c = (At(x, y) ? 1 : 0) | (At(x + 1, y) ? 2 : 0) | (At(x + 1, y + 1) ? 4 : 0) | (At(x, y + 1) ? 8 : 0);
                // Edge midpoints (doubled): bottom, right, top, left.
                int bx = 2 * x + 1, by = 2 * y, rx = 2 * x + 2, ry = 2 * y + 1, tx = 2 * x + 1, ty = 2 * y + 2, lx = 2 * x, ly = 2 * y + 1;
                // Ink kept on the left of each directed edge (counter-clockwise outlines).
                switch (c)
                {
                    case 1: Edge(lx, ly, bx, by); break;
                    case 2: Edge(bx, by, rx, ry); break;
                    case 3: Edge(lx, ly, rx, ry); break;
                    case 4: Edge(rx, ry, tx, ty); break;
                    case 5: Edge(lx, ly, tx, ty); Edge(rx, ry, bx, by); break;
                    case 6: Edge(bx, by, tx, ty); break;
                    case 7: Edge(lx, ly, tx, ty); break;
                    case 8: Edge(tx, ty, lx, ly); break;
                    case 9: Edge(tx, ty, bx, by); break;
                    case 10: Edge(bx, by, lx, ly); Edge(tx, ty, rx, ry); break;
                    case 11: Edge(tx, ty, rx, ry); break;
                    case 12: Edge(rx, ry, lx, ly); break;
                    case 13: Edge(rx, ry, bx, by); break;
                    case 14: Edge(bx, by, lx, ly); break;
                }
            }
            var loops = new List<List<Vector2>>();
            var used = new HashSet<long>();
            foreach (var start in next.Keys)
            {
                if (used.Contains(start)) continue;
                var loop = new List<Vector2>();
                long k = start;
                for (int guard = 0; guard < 200000; guard++)
                {
                    if (!used.Add(k)) break;
                    int x2 = (int)(k >> 32), y2 = (int)(uint)(k & 0xffffffff);
                    // Pixel centres sit at +0.5: a doubled midpoint (x2, y2) is at (x2/2 + 0.5).
                    loop.Add(new Vector2(x2 * 0.5f + 0.5f, y2 * 0.5f + 0.5f));
                    if (!next.TryGetValue(k, out k)) break;
                }
                loops.Add(loop);
            }
            return loops;
        }

        // ---- The alphabet (grid units: x 0..4, y 0..6 from the baseline) -------------------------------------

        static readonly Dictionary<char, Vector2[][]> s_Glyphs = new Dictionary<char, Vector2[][]>();

        static Vector2[] P(params float[] xy)
        {
            var p = new Vector2[xy.Length / 2];
            for (int i = 0; i < p.Length; i++) p[i] = new Vector2(xy[2 * i], xy[2 * i + 1]);
            return p;
        }

        static Vector2[] Oval(float cx, float cy, float rx, float ry, int n = 28)
        {
            var p = new Vector2[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float a = i / (float)n * Mathf.PI * 2f;
                p[i] = new Vector2(cx + Mathf.Cos(a) * rx, cy + Mathf.Sin(a) * ry);
            }
            return p;
        }

        static Vector2[][] Glyph(char c)
        {
            if (s_Glyphs.Count == 0) Init();
            return s_Glyphs.TryGetValue(c, out var g) ? g : null;
        }

        static void Init()
        {
            void G(char c, params Vector2[][] strokes) => s_Glyphs[c] = strokes;
            G('A', P(0, 0, 2, 6, 4, 0), P(0.75f, 2.1f, 3.25f, 2.1f));
            G('B', P(0, 0, 0, 6, 2.6f, 6, 3.5f, 5.4f, 3.5f, 3.7f, 2.7f, 3.1f, 0, 3.1f), P(2.7f, 3.1f, 3.8f, 2.4f, 3.8f, 0.7f, 3, 0, 0, 0));
            G('C', P(4, 4.9f, 3.1f, 6, 1.1f, 6, 0, 4.7f, 0, 1.3f, 1.1f, 0, 3.1f, 0, 4, 1.1f));
            G('D', P(0, 0, 0, 6, 2.2f, 6, 3.5f, 5.1f, 4, 3, 3.5f, 0.9f, 2.2f, 0, 0, 0));
            G('E', P(4, 6, 0, 6, 0, 0, 4, 0), P(0, 3, 3, 3));
            G('F', P(4, 6, 0, 6, 0, 0), P(0, 3, 3, 3));
            G('G', P(4, 4.9f, 3.1f, 6, 1.1f, 6, 0, 4.7f, 0, 1.3f, 1.1f, 0, 3, 0, 4, 1, 4, 2.7f, 2.2f, 2.7f));
            G('H', P(0, 0, 0, 6), P(4, 0, 4, 6), P(0, 3, 4, 3));
            G('I', P(2, 0, 2, 6), P(0.9f, 6, 3.1f, 6), P(0.9f, 0, 3.1f, 0));
            G('J', P(4, 6, 4, 1.3f, 3, 0, 1.1f, 0, 0, 1.3f));
            G('K', P(0, 0, 0, 6), P(4, 6, 0, 2.2f), P(1.4f, 3.4f, 4, 0));
            G('L', P(0, 6, 0, 0, 4, 0));
            G('M', P(0, 0, 0, 6, 2, 2.6f, 4, 6, 4, 0));
            G('N', P(0, 0, 0, 6, 4, 0, 4, 6));
            G('O', Oval(2, 3, 2, 3));
            G('P', P(0, 0, 0, 6, 2.9f, 6, 4, 5.1f, 4, 3.9f, 2.9f, 2.9f, 0, 2.9f));
            G('Q', Oval(2, 3, 2, 3), P(2.5f, 1.4f, 4.3f, -0.4f));
            G('R', P(0, 0, 0, 6, 2.9f, 6, 4, 5.1f, 4, 3.9f, 2.9f, 2.9f, 0, 2.9f), P(2.2f, 2.9f, 4, 0));
            G('S', P(4, 5, 3, 6, 1, 6, 0, 5, 0, 4, 1, 3.1f, 3, 2.9f, 4, 2, 4, 1, 3, 0, 1, 0, 0, 1));
            G('T', P(0, 6, 4, 6), P(2, 6, 2, 0));
            G('U', P(0, 6, 0, 1.3f, 1.1f, 0, 2.9f, 0, 4, 1.3f, 4, 6));
            G('V', P(0, 6, 2, 0, 4, 6));
            G('W', P(0, 6, 1, 0, 2, 4, 3, 0, 4, 6));
            G('X', P(0, 0, 4, 6), P(0, 6, 4, 0));
            G('Y', P(0, 6, 2, 3, 4, 6), P(2, 3, 2, 0));
            G('Z', P(0, 6, 4, 6, 0, 0, 4, 0));
            G('0', Oval(2, 3, 1.8f, 3));
            G('1', P(0.9f, 4.7f, 2, 6, 2, 0), P(0.9f, 0, 3.1f, 0));
            G('2', P(0, 5, 1, 6, 3, 6, 4, 5, 4, 3.9f, 0, 0, 4, 0));
            G('3', P(0, 5, 1, 6, 3, 6, 4, 5, 4, 4, 3, 3.1f, 1.6f, 3.1f), P(3, 3.1f, 4, 2.1f, 4, 1, 3, 0, 1, 0, 0, 1));
            G('4', P(3, 0, 3, 6, 0, 1.8f, 4, 1.8f));
            G('5', P(4, 6, 0, 6, 0, 3.3f, 2.8f, 3.6f, 4, 2.6f, 4, 1, 3, 0, 1, 0, 0, 1));
            G('6', P(3.8f, 5.3f, 2.7f, 6, 1.2f, 6, 0, 4.6f, 0, 1.2f, 1, 0, 3, 0, 4, 1.2f, 4, 2.3f, 3, 3.3f, 1, 3.3f, 0, 2.3f));
            G('7', P(0, 6, 4, 6, 1.4f, 0));
            G('8', Oval(2, 4.55f, 1.65f, 1.45f), Oval(2, 1.5f, 1.95f, 1.5f));
            G('9', P(0.2f, 0.7f, 1.3f, 0, 2.8f, 0, 4, 1.4f, 4, 4.8f, 3, 6, 1, 6, 0, 4.8f, 0, 3.7f, 1, 2.7f, 3, 2.7f, 4, 3.7f));
        }
    }
}
