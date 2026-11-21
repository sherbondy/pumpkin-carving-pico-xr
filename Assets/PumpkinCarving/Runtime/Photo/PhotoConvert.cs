using System;
using System.Collections.Generic;

namespace PumpkinCarving
{
    /// <summary>
    /// The image work behind the photo designs, free of Unity types so it runs on a worker thread
    /// (and in tests). Input is sRGB colour in 0..1, row 0 at the bottom.
    ///
    /// Everything starts from the subject: a background colour model is learnt from the picture's
    /// border, every pixel is scored against it (with a gentle centre prior), and the split is
    /// refined a few times with colour models of both sides and neighbourhood smoothing (a light
    /// GrabCut). Then:
    ///  - Silhouette: that subject, smoothed, cut right through;
    ///  - Glow: the subject in four tones (light parts shaved thinnest so they glow brightest, even
    ///    its darkest parts shaved a little so the whole shape reads), the background left as skin;
    ///  - Outline: the subject's outer contour as one continuous line plus its strongest inner
    ///    edges (Canny: smoothed, thinned, linked by hysteresis, short bits dropped).
    /// </summary>
    public static class PhotoConvert
    {
        public sealed class Result
        {
            public float[] Glow, Silhouette, Outline;
            /// <summary>The subject found (1 subject, 0 background).</summary>
            public bool[] Subject;
            public float SubjectFraction;
            public bool FellBack;
        }

        // Depths through the wall (fractions): Glow tones dark → light, Outline contour and inner lines.
        static readonly float[] k_GlowTones = { 0.3f, 0.5f, 0.66f, 0.82f };
        const float k_OutlineContour = 0.62f, k_OutlineInner = 0.48f;

        public static Result Compute(float[] r, float[] g, float[] b, int w, int h)
        {
            int n = w * h;
            var L = new float[n];
            var A = new float[n];
            var B = new float[n];
            for (int i = 0; i < n; i++) ToLab(r[i], g[i], b[i], out L[i], out A[i], out B[i]);
            // A touch of smoothing for the colour model (noise and JPEG blocks), none for the edges.
            var Ls = Blur(L, w, h, 1);
            var As = Blur(A, w, h, 1);
            var Bs = Blur(B, w, h, 1);

            var res = new Result();
            var subject = FindSubject(Ls, As, Bs, w, h, out bool fellBack);
            res.Subject = subject;
            res.FellBack = fellBack;
            int count = 0;
            for (int i = 0; i < n; i++) if (subject[i]) count++;
            res.SubjectFraction = count / (float)n;

            res.Silhouette = SilhouetteDepth(subject, w, h);
            res.Glow = GlowDepth(L, subject, w, h);
            res.Outline = OutlineDepth(L, subject, w, h);
            return res;
        }

        // ---- Colour -----------------------------------------------------------------------------------

        static float Linear(float c) => c <= 0.04045f ? c / 12.92f : (float)Math.Pow((c + 0.055f) / 1.055f, 2.4f);

        static void ToLab(float r, float g, float b, out float L, out float A, out float B)
        {
            r = Linear(r); g = Linear(g); b = Linear(b);
            float x = (0.4124f * r + 0.3576f * g + 0.1805f * b) / 0.95047f;
            float y = 0.2126f * r + 0.7152f * g + 0.0722f * b;
            float z = (0.0193f * r + 0.1192f * g + 0.9505f * b) / 1.08883f;
            float fx = F(x), fy = F(y), fz = F(z);
            L = 116f * fy - 16f;
            A = 500f * (fx - fy);
            B = 200f * (fy - fz);
        }

        static float F(float t) => t > 0.008856f ? (float)Math.Pow(t, 1.0 / 3.0) : 7.787f * t + 16f / 116f;

        // ---- Subject ----------------------------------------------------------------------------------

        struct Gauss
        {
            public float mL, mA, mB, vL, vA, vB, w, logNorm;
        }

        static bool[] FindSubject(float[] L, float[] A, float[] B, int w, int h, out bool fellBack)
        {
            int n = w * h;
            fellBack = false;
            int band = Math.Max(2, (int)(Math.Min(w, h) * 0.04f));
            var border = new List<int>();
            var side = new List<int>(); // 0 bottom, 1 top, 2 left, 3 right
            var sideCount = new int[4];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (x < band || y < band || x >= w - band || y >= h - band)
                {
                    border.Add(y * w + x);
                    // Row 0 is the bottom: subjects are often cut off by it (a bust, a body).
                    int sd = x < band ? 2 : x >= w - band ? 3 : y < band ? 0 : 1;
                    side.Add(sd);
                    sideCount[sd]++;
                }

            // The colours along the border. One that runs along much of it, or along two of the
            // top, left and right sides (a horizon, a wall), is background; a colour found on only
            // a short stretch of one side is more likely the subject touching the frame.
            var all = Cluster(L, A, B, border, 7);
            var cover = new float[all.Length];
            var perSide = new int[all.Length, 4];
            float total = 0f;
            for (int k = 0; k < border.Count; k++)
            {
                int i = border[k];
                int j = Nearest(all, L[i], A[i], B[i]);
                float wt = side[k] == 0 ? 0.35f : 1f;
                cover[j] += wt;
                total += wt;
                perSide[j, side[k]]++;
            }
            int top = 0;
            for (int j = 1; j < all.Length; j++) if (cover[j] > cover[top]) top = j;
            var bgList = new List<Gauss>();
            var isBg = new bool[all.Length];
            for (int j = 0; j < all.Length; j++)
            {
                int sides = 0;
                for (int sd = 1; sd < 4; sd++) if (perSide[j, sd] >= sideCount[sd] * 0.04f) sides++;
                if (j == top || cover[j] / Math.Max(total, 1f) >= 0.1f || sides >= 2) { isBg[j] = true; bgList.Add(all[j]); }
            }
            var bg = bgList.ToArray();
            var seedBg = new List<int>();
            foreach (int i in border) if (isBg[Nearest(all, L[i], A[i], B[i])] && MinDistance(bg, L[i], A[i], B[i]) < 1.5f) seedBg.Add(i);

            var score = new float[n];
            for (int i = 0; i < n; i++) score[i] = MinDistance(bg, L[i], A[i], B[i]);
            // A gentle centre prior: subjects are usually framed, backgrounds reach the edges.
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float ex = (x + 0.5f) / w * 2f - 1f, ey = (y + 0.5f) / h * 2f - 1f;
                float c = 1f - Math.Min(1f, (float)Math.Sqrt(ex * ex + ey * ey) / 1.25f);
                score[y * w + x] *= 0.7f + 0.6f * c;
            }
            float thr = Otsu(score);
            var fg = new bool[n];
            for (int i = 0; i < n; i++) fg[i] = score[i] > thr;
            foreach (int i in seedBg) fg[i] = false;

            // A light GrabCut: colour models of both sides, likelihood ratio, neighbourhood votes.
            var both = new List<int>(n);
            for (int it = 0; it < 4; it++)
            {
                var fgIdx = new List<int>();
                var bgIdx = new List<int>();
                for (int i = 0; i < n; i++) (fg[i] ? fgIdx : bgIdx).Add(i);
                if (fgIdx.Count < n * 0.01f || bgIdx.Count < n * 0.05f) break;
                var fgM = Cluster(L, A, B, fgIdx, 5);
                var bgM = Cluster(L, A, B, bgIdx, 5);
                var llr = new float[n];
                for (int i = 0; i < n; i++)
                    llr[i] = LogLik(fgM, L[i], A[i], B[i]) - LogLik(bgM, L[i], A[i], B[i]);
                // Smooth the evidence: each pixel votes with its neighbours (two rounds).
                for (int s = 0; s < 3; s++)
                {
                    var next = new float[n];
                    for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * w + x;
                        float sum = 0f;
                        int c = 0;
                        for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int xx = x + dx, yy = y + dy;
                            if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                            // Similar neighbours count more (edges stay sharp).
                            int j = yy * w + xx;
                            float dc = (L[i] - L[j]) * (L[i] - L[j]) + (A[i] - A[j]) * (A[i] - A[j]) + (B[i] - B[j]) * (B[i] - B[j]);
                            float wt = (float)Math.Exp(-dc / 200f);
                            sum += Clamp(llr[j], -6f, 6f) * wt;
                            c++;
                        }
                        next[i] = 0.5f * Clamp(llr[i], -6f, 6f) + 0.5f * sum / Math.Max(1, c);
                    }
                    llr = next;
                }
                for (int i = 0; i < n; i++) fg[i] = llr[i] > 0f;
                foreach (int i in seedBg) if (llr[i] < 2f) fg[i] = false;
            }

            fg = Open(fg, w, h);
            fg = KeepMain(fg, w, h, 0.12f);
            fg = FillHoles(fg, w, h, 0.03f);
            int count = 0;
            for (int i = 0; i < n; i++) if (fg[i]) count++;
            float frac = count / (float)n;
            if (frac < 0.04f || frac > 0.88f)
            {
                // No clear subject: the middle of the picture, by contrast with the average colour.
                fellBack = true;
                fg = Fallback(L, A, B, w, h);
            }
            return fg;
        }

        static bool[] Fallback(float[] L, float[] A, float[] B, int w, int h)
        {
            int n = w * h;
            float mL = 0, mA = 0, mB = 0;
            for (int i = 0; i < n; i++) { mL += L[i]; mA += A[i]; mB += B[i]; }
            mL /= n; mA /= n; mB /= n;
            var s = new float[n];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                float ex = (x + 0.5f) / w * 2f - 1f, ey = (y + 0.5f) / h * 2f - 1f;
                float c = Math.Max(0f, 1f - (ex * ex + ey * ey));
                float d = (float)Math.Sqrt((L[i] - mL) * (L[i] - mL) + (A[i] - mA) * (A[i] - mA) + (B[i] - mB) * (B[i] - mB));
                s[i] = d * c;
            }
            float t = Otsu(s);
            var fg = new bool[n];
            for (int i = 0; i < n; i++) fg[i] = s[i] > t;
            fg = Open(fg, w, h);
            fg = KeepMain(fg, w, h, 0.12f);
            return FillHoles(fg, w, h, 0.05f);
        }

        /// <summary>k-means in Lab over the given pixels, as diagonal Gaussians.</summary>
        static Gauss[] Cluster(float[] L, float[] A, float[] B, List<int> idx, int k)
        {
            k = Math.Max(1, Math.Min(k, idx.Count));
            var rng = new Random(1234 + idx.Count);
            // Sample at most 4000 pixels.
            var pick = idx;
            if (idx.Count > 4000)
            {
                pick = new List<int>(4000);
                int step = idx.Count / 4000;
                for (int i = 0; i < idx.Count; i += Math.Max(1, step)) pick.Add(idx[i]);
            }
            var cL = new float[k]; var cA = new float[k]; var cB = new float[k];
            // k-means++ seeding.
            int first = pick[rng.Next(pick.Count)];
            cL[0] = L[first]; cA[0] = A[first]; cB[0] = B[first];
            var d2 = new float[pick.Count];
            for (int c = 1; c < k; c++)
            {
                double total = 0;
                for (int i = 0; i < pick.Count; i++)
                {
                    int p = pick[i];
                    float best = float.MaxValue;
                    for (int j = 0; j < c; j++)
                    {
                        float dl = L[p] - cL[j], da = A[p] - cA[j], db = B[p] - cB[j];
                        best = Math.Min(best, dl * dl + da * da + db * db);
                    }
                    d2[i] = best;
                    total += best;
                }
                double r = rng.NextDouble() * total;
                int chosen = pick[pick.Count - 1];
                for (int i = 0; i < pick.Count; i++) { r -= d2[i]; if (r <= 0) { chosen = pick[i]; break; } }
                cL[c] = L[chosen]; cA[c] = A[chosen]; cB[c] = B[chosen];
            }
            var assign = new int[pick.Count];
            for (int it = 0; it < 8; it++)
            {
                var sL = new double[k]; var sA = new double[k]; var sB = new double[k]; var cnt = new int[k];
                for (int i = 0; i < pick.Count; i++)
                {
                    int p = pick[i];
                    int best = 0; float bd = float.MaxValue;
                    for (int j = 0; j < k; j++)
                    {
                        float dl = L[p] - cL[j], da = A[p] - cA[j], db = B[p] - cB[j];
                        float d = dl * dl + da * da + db * db;
                        if (d < bd) { bd = d; best = j; }
                    }
                    assign[i] = best;
                    sL[best] += L[p]; sA[best] += A[p]; sB[best] += B[p]; cnt[best]++;
                }
                for (int j = 0; j < k; j++)
                    if (cnt[j] > 0) { cL[j] = (float)(sL[j] / cnt[j]); cA[j] = (float)(sA[j] / cnt[j]); cB[j] = (float)(sB[j] / cnt[j]); }
            }
            var g = new Gauss[k];
            var vL = new double[k]; var vA = new double[k]; var vB = new double[k]; var nn = new int[k];
            for (int i = 0; i < pick.Count; i++)
            {
                int p = pick[i], j = assign[i];
                vL[j] += (L[p] - cL[j]) * (L[p] - cL[j]);
                vA[j] += (A[p] - cA[j]) * (A[p] - cA[j]);
                vB[j] += (B[p] - cB[j]) * (B[p] - cB[j]);
                nn[j]++;
            }
            for (int j = 0; j < k; j++)
            {
                float c = Math.Max(1, nn[j]);
                g[j].mL = cL[j]; g[j].mA = cA[j]; g[j].mB = cB[j];
                // Floors keep a flat colour from claiming everything near it.
                g[j].vL = (float)Math.Max(vL[j] / c, 16.0);
                g[j].vA = (float)Math.Max(vA[j] / c, 9.0);
                g[j].vB = (float)Math.Max(vB[j] / c, 9.0);
                g[j].w = nn[j] / (float)Math.Max(1, pick.Count);
                g[j].logNorm = -0.5f * (float)Math.Log(g[j].vL * g[j].vA * g[j].vB);
            }
            return g;
        }

        static int Nearest(Gauss[] m, float l, float a, float b)
        {
            int best = 0;
            float bd = float.MaxValue;
            for (int j = 0; j < m.Length; j++)
            {
                float dl = l - m[j].mL, da = a - m[j].mA, db = b - m[j].mB;
                float d = dl * dl + da * da + db * db;
                if (d < bd) { bd = d; best = j; }
            }
            return best;
        }

        static float MinDistance(Gauss[] m, float l, float a, float b)
        {
            float best = float.MaxValue;
            foreach (var g in m)
            {
                if (g.w < 0.02f) continue;
                float dl = l - g.mL, da = a - g.mA, db = b - g.mB;
                // Distance in (loosely) normalised units: a busy background tolerates more.
                float d = (float)Math.Sqrt(dl * dl / (g.vL + 40f) + da * da / (g.vA + 25f) + db * db / (g.vB + 25f));
                best = Math.Min(best, d);
            }
            return best == float.MaxValue ? 0f : best;
        }

        static float LogLik(Gauss[] m, float l, float a, float b)
        {
            double sum = 0;
            foreach (var g in m)
            {
                if (g.w <= 0f) continue;
                float dl = l - g.mL, da = a - g.mA, db = b - g.mB;
                double e = -0.5 * (dl * dl / g.vL + da * da / g.vA + db * db / g.vB) + g.logNorm;
                sum += g.w * Math.Exp(Math.Max(e, -60.0));
            }
            return (float)Math.Log(sum + 1e-30);
        }

        // ---- Designs ----------------------------------------------------------------------------------

        static float[] SilhouetteDepth(bool[] subject, int w, int h)
        {
            // Smooth the contour: blur the mask and cut where it's more than half subject.
            var m = new float[w * h];
            for (int i = 0; i < m.Length; i++) m[i] = subject[i] ? 1f : 0f;
            m = Blur(m, w, h, 2);
            var o = new float[m.Length];
            for (int i = 0; i < m.Length; i++) o[i] = m[i] > 0.5f ? 1f : 0f;
            return o;
        }

        static float[] GlowDepth(float[] L, bool[] subject, int w, int h)
        {
            int n = w * h;
            // Local contrast: the lightness, sharpened a little, stretched over the subject's own range.
            var soft = Blur(L, w, h, 2);
            var sharp = new float[n];
            for (int i = 0; i < n; i++) sharp[i] = L[i] + 0.6f * (L[i] - soft[i]);
            var inside = new List<float>();
            for (int i = 0; i < n; i++) if (subject[i]) inside.Add(sharp[i]);
            var o = new float[n];
            if (inside.Count < 16) return o;
            inside.Sort();
            float lo = inside[(int)(inside.Count * 0.03f)], hi = inside[(int)(inside.Count * 0.97f)];
            var t = new float[n];
            for (int i = 0; i < n; i++) t[i] = Clamp01((sharp[i] - lo) / Math.Max(hi - lo, 1f));
            t = Blur(t, w, h, 1);
            // Four tones at the subject's quartiles, so every tone is there whatever the photo.
            var vals = new List<float>();
            for (int i = 0; i < n; i++) if (subject[i]) vals.Add(t[i]);
            vals.Sort();
            float q1 = vals[(int)(vals.Count * 0.25f)], q2 = vals[(int)(vals.Count * 0.5f)], q3 = vals[(int)(vals.Count * 0.75f)];
            var level = new int[n];
            for (int i = 0; i < n; i++)
                level[i] = !subject[i] ? -1 : t[i] > q3 ? 3 : t[i] > q2 ? 2 : t[i] > q1 ? 1 : 0;
            level = Majority(level, w, h);
            for (int i = 0; i < n; i++) o[i] = level[i] < 0 ? 0f : k_GlowTones[level[i]];
            return o;
        }

        static float[] OutlineDepth(float[] L, bool[] subject, int w, int h)
        {
            int n = w * h;
            var o = new float[n];
            // The outer contour: one continuous line just inside the subject's smoothed edge.
            var m = new float[n];
            for (int i = 0; i < n; i++) m[i] = subject[i] ? 1f : 0f;
            m = Blur(m, w, h, 2);
            var sub = new bool[n];
            for (int i = 0; i < n; i++) sub[i] = m[i] > 0.5f;
            var shrunk = Erode(Erode(sub, w, h), w, h);
            for (int i = 0; i < n; i++) if (sub[i] && !shrunk[i]) o[i] = k_OutlineContour;

            // Inner lines: Canny on the lightness, inside the subject only.
            var edges = Canny(L, w, h, 1.2f, sub);
            var inner = Erode(Erode(shrunk, w, h), w, h);
            for (int i = 0; i < n; i++) if (!inner[i]) edges[i] = false;
            edges = RemoveSpecks(edges, w, h, Math.Max(10, (w + h) / 24));
            edges = Dilate(edges, w, h);
            for (int i = 0; i < n; i++) if (edges[i] && o[i] == 0f) o[i] = k_OutlineInner;
            return o;
        }

        static bool[] Canny(float[] L, int w, int h, float sigma, bool[] region)
        {
            int n = w * h;
            var s = Gaussian(L, w, h, sigma);
            var mag = new float[n];
            var dir = new byte[n];
            for (int y = 1; y < h - 1; y++)
            for (int x = 1; x < w - 1; x++)
            {
                int i = y * w + x;
                float gx = s[i - w + 1] + 2f * s[i + 1] + s[i + w + 1] - s[i - w - 1] - 2f * s[i - 1] - s[i + w - 1];
                float gy = s[i + w - 1] + 2f * s[i + w] + s[i + w + 1] - s[i - w - 1] - 2f * s[i - w] - s[i - w + 1];
                mag[i] = (float)Math.Sqrt(gx * gx + gy * gy);
                double a = Math.Atan2(gy, gx) * 180.0 / Math.PI;
                if (a < 0) a += 180.0;
                dir[i] = (byte)(a < 22.5 || a >= 157.5 ? 0 : a < 67.5 ? 1 : a < 112.5 ? 2 : 3);
            }
            // Thin to one-pixel ridges.
            var thin = new float[n];
            for (int y = 1; y < h - 1; y++)
            for (int x = 1; x < w - 1; x++)
            {
                int i = y * w + x;
                float m = mag[i];
                float a, b;
                switch (dir[i])
                {
                    case 0: a = mag[i - 1]; b = mag[i + 1]; break;
                    case 1: a = mag[i - w - 1]; b = mag[i + w + 1]; break;
                    case 2: a = mag[i - w]; b = mag[i + w]; break;
                    default: a = mag[i - w + 1]; b = mag[i + w - 1]; break;
                }
                thin[i] = m >= a && m >= b ? m : 0f;
            }
            // Hysteresis thresholds from the subject's own edge strengths.
            var vals = new List<float>();
            for (int i = 0; i < n; i++) if (thin[i] > 0f && (region == null || region[i])) vals.Add(thin[i]);
            var o = new bool[n];
            if (vals.Count < 8) return o;
            vals.Sort();
            float high = Math.Max(vals[(int)(vals.Count * 0.8f)], 8f), low = high * 0.45f;
            var q = new Queue<int>();
            for (int i = 0; i < n; i++)
                if (thin[i] >= high && (region == null || region[i])) { o[i] = true; q.Enqueue(i); }
            while (q.Count > 0)
            {
                int i = q.Dequeue();
                int y = i / w, x = i - y * w;
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int xx = x + dx, yy = y + dy;
                    if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                    int j = yy * w + xx;
                    if (o[j] || thin[j] < low || (region != null && !region[j])) continue;
                    o[j] = true;
                    q.Enqueue(j);
                }
            }
            return o;
        }

        // ---- Image helpers --------------------------------------------------------------------------------

        static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
        static float Clamp01(float v) => Clamp(v, 0f, 1f);

        static float Otsu(float[] a)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var v in a) { lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
            if (hi - lo < 1e-6f) return lo;
            const int bins = 128;
            var hist = new int[bins];
            foreach (var v in a) hist[Math.Min(bins - 1, (int)((v - lo) / (hi - lo) * (bins - 1)))]++;
            double total = a.Length, sum = 0;
            for (int i = 0; i < bins; i++) sum += i * (double)hist[i];
            double sumB = 0, wB = 0, best = -1;
            int thr = bins / 2;
            for (int i = 0; i < bins; i++)
            {
                wB += hist[i];
                if (wB <= 0) continue;
                double wF = total - wB;
                if (wF <= 0) break;
                sumB += i * (double)hist[i];
                double mB = sumB / wB, mF = (sum - sumB) / wF;
                double between = wB * wF * (mB - mF) * (mB - mF);
                if (between > best) { best = between; thr = i; }
            }
            return lo + (thr + 0.5f) / (bins - 1) * (hi - lo);
        }

        /// <summary>Box blur of radius r (separable).</summary>
        public static float[] Blur(float[] a, int w, int h, int r)
        {
            if (r <= 0) return (float[])a.Clone();
            var t = new float[a.Length];
            var o = new float[a.Length];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float s = 0; int c = 0;
                for (int k = -r; k <= r; k++) { int xx = x + k; if (xx < 0 || xx >= w) continue; s += a[y * w + xx]; c++; }
                t[y * w + x] = s / c;
            }
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float s = 0; int c = 0;
                for (int k = -r; k <= r; k++) { int yy = y + k; if (yy < 0 || yy >= h) continue; s += t[yy * w + x]; c++; }
                o[y * w + x] = s / c;
            }
            return o;
        }

        static float[] Gaussian(float[] a, int w, int h, float sigma)
        {
            int r = Math.Max(1, (int)Math.Ceiling(sigma * 2.5f));
            var k = new float[2 * r + 1];
            float sum = 0;
            for (int i = -r; i <= r; i++) { k[i + r] = (float)Math.Exp(-i * i / (2f * sigma * sigma)); sum += k[i + r]; }
            for (int i = 0; i < k.Length; i++) k[i] /= sum;
            var t = new float[a.Length];
            var o = new float[a.Length];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float s = 0;
                for (int j = -r; j <= r; j++) s += a[y * w + Math.Min(w - 1, Math.Max(0, x + j))] * k[j + r];
                t[y * w + x] = s;
            }
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float s = 0;
                for (int j = -r; j <= r; j++) s += t[Math.Min(h - 1, Math.Max(0, y + j)) * w + x] * k[j + r];
                o[y * w + x] = s;
            }
            return o;
        }

        static int[] Majority(int[] a, int w, int h)
        {
            var o = (int[])a.Clone();
            var count = new int[5];
            for (int y = 1; y < h - 1; y++)
            for (int x = 1; x < w - 1; x++)
            {
                int i = y * w + x;
                if (a[i] < 0) continue;
                Array.Clear(count, 0, count.Length);
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++) count[a[(y + dy) * w + x + dx] + 1]++;
                int best = 1;
                for (int c = 2; c < 5; c++) if (count[c] > count[best]) best = c;
                if (count[best] >= 6) o[i] = best - 1;
            }
            return o;
        }

        static bool[] Erode(bool[] a, int w, int h) => Morph(a, w, h, true);
        static bool[] Dilate(bool[] a, int w, int h) => Morph(a, w, h, false);
        static bool[] Open(bool[] a, int w, int h) => Dilate(Erode(a, w, h), w, h);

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
                    int xx = Math.Min(w - 1, Math.Max(0, x + dx)), yy = Math.Min(h - 1, Math.Max(0, y + dy));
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

        static bool[] KeepMain(bool[] a, int w, int h, float minFraction)
        {
            var label = Components(a, w, h, true, out var sizes);
            int max = 0;
            foreach (var s in sizes) max = Math.Max(max, s);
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
            var label = Components8(a, w, h, out var sizes);
            var o = new bool[a.Length];
            for (int i = 0; i < a.Length; i++) o[i] = label[i] != 0 && sizes[label[i]] >= min;
            return o;
        }

        static int[] Components8(bool[] a, int w, int h, out List<int> sizes)
        {
            var label = new int[a.Length];
            sizes = new List<int> { 0 };
            var q = new Queue<int>();
            int next = 1;
            for (int s = 0; s < a.Length; s++)
            {
                if (label[s] != 0 || !a[s]) continue;
                int id = next++, count = 0;
                label[s] = id;
                q.Enqueue(s);
                while (q.Count > 0)
                {
                    int i = q.Dequeue();
                    count++;
                    int y = i / w, x = i - y * w;
                    for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int xx = x + dx, yy = y + dy;
                        if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                        int j = yy * w + xx;
                        if (label[j] != 0 || !a[j]) continue;
                        label[j] = id;
                        q.Enqueue(j);
                    }
                }
                sizes.Add(count);
            }
            return label;
        }
    }
}
