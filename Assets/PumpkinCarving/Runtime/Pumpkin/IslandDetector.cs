using System.Collections.Generic;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>A piece of shell that has been cut free from the rest of the pumpkin.</summary>
    public sealed class Island
    {
        public int Id;
        public int Count;
        public int MinX, MaxX, MinY, MaxY;  // unwrapped x (may exceed width when crossing the seam)
        public bool TouchesTop, TouchesBottom;
        public List<int> Pixels;            // packed (y * width + x), x already unwrapped modulo width
        public bool CrossesSeam;
        public Vector2 CenterUV;
    }

    /// <summary>
    /// Finds regions of uncut shell that are no longer connected to the main body, which is what
    /// happens physically when you finish cutting around a shape: the piece falls out.
    /// Works on a downsampled max-filtered cut mask (CarveCanvas.RequestCutReadback).
    /// 4-connectivity, wraps horizontally, and treats each pole row as one connected point.
    /// </summary>
    public static class IslandDetector
    {
        public const byte CutThreshold = 110;

        public static List<Island> Find(byte[] data, int w, int h, int minPixels = 6)
        {
            var labels = new int[w * h];
            var islands = new List<Island>();
            var queue = new Queue<int>(4096);
            int next = 1;

            bool Uncut(int idx) => data[idx] < CutThreshold;

            Island Flood(IEnumerable<int> seeds)
            {
                var isl = new Island { Id = next, Pixels = new List<int>(), MinX = int.MaxValue, MinY = int.MaxValue, MaxX = int.MinValue, MaxY = int.MinValue };
                foreach (var s in seeds)
                {
                    if (labels[s] != 0 || !Uncut(s)) continue;
                    labels[s] = next;
                    queue.Enqueue(s);
                }
                while (queue.Count > 0)
                {
                    int idx = queue.Dequeue();
                    int x = idx % w, y = idx / w;
                    isl.Pixels.Add(idx);
                    if (y == 0) isl.TouchesTop = true;
                    if (y == h - 1) isl.TouchesBottom = true;
                    Visit((x + 1) % w, y);
                    Visit((x - 1 + w) % w, y);
                    if (y > 0) Visit(x, y - 1);
                    if (y < h - 1) Visit(x, y + 1);
                    // Pole rows: every texel in the first/last row is the same physical point.
                    if (y == 0 || y == h - 1)
                    {
                        for (int k = 0; k < w; k += 8) Visit(k, y);
                    }
                }
                isl.Count = isl.Pixels.Count;
                next++;
                return isl;

                void Visit(int vx, int vy)
                {
                    int j = vy * w + vx;
                    if (labels[j] != 0 || !Uncut(j)) return;
                    labels[j] = next;
                    queue.Enqueue(j);
                }
            }

            for (int i = 0; i < w * h; i++)
            {
                if (labels[i] != 0 || !Uncut(i)) continue;
                var isl = Flood(new[] { i });
                if (isl.Count > 0) islands.Add(isl);
            }
            if (islands.Count <= 1) return new List<Island>();

            // The largest connected region is the pumpkin itself; everything else falls out.
            Island main = islands[0];
            foreach (var isl in islands) if (isl.Count > main.Count) main = isl;
            var result = new List<Island>();
            foreach (var isl in islands)
            {
                if (isl == main) continue;
                if (isl.Count < minPixels) { isl.Count = -isl.Count; result.Add(isl); continue; } // crumbs
                Finalise(isl, w, h);
                result.Add(isl);
            }
            return result;
        }

        public static void Finalise(Island isl, int w, int h)
        {
            // Detect seam crossing: pixels near both ends of the row range.
            bool left = false, right = false;
            foreach (int idx in isl.Pixels)
            {
                int x = idx % w;
                if (x < w / 8) left = true;
                if (x > w - w / 8) right = true;
            }
            isl.CrossesSeam = left && right && !isl.TouchesTop && !isl.TouchesBottom;
            double sx = 0, sy = 0;
            for (int i = 0; i < isl.Pixels.Count; i++)
            {
                int idx = isl.Pixels[i];
                int x = idx % w, y = idx / w;
                if (isl.CrossesSeam && x < w / 2) x += w;
                isl.Pixels[i] = y * (w * 2) + x;   // re-pack with doubled stride so unwrapped x fits
                isl.MinX = Mathf.Min(isl.MinX, x); isl.MaxX = Mathf.Max(isl.MaxX, x);
                isl.MinY = Mathf.Min(isl.MinY, y); isl.MaxY = Mathf.Max(isl.MaxY, y);
                sx += x; sy += y;
            }
            isl.CenterUV = new Vector2((float)(sx / isl.Pixels.Count + 0.5) / w, (float)(sy / isl.Pixels.Count + 0.5) / h);
        }

        /// <summary>Result of a 3D search: per-cell labels (0 open, 1 body, 2 cut free) and the pieces.</summary>
        public sealed class VolumeResult
        {
            public byte[] Labels;
            /// <summary>Each cut-free piece projected onto the shell (for building its chunk).</summary>
            public readonly List<Island> Pieces = new List<Island>();
            public int Components;
        }

        /// <summary>
        /// Finds pieces of the wall that cuts have separated from the pumpkin, in 3D, so a slanted cut
        /// frees a piece just as well as a straight one. <paramref name="cells"/> holds w x h x d solid
        /// flags (x fastest). 6-connected; wraps around u; each pole row is one point.
        /// </summary>
        public static VolumeResult FindInVolume(float[] cells, int w, int h, int d, int minCells = 6)
        {
            int n = w * h * d, plane = w * h;
            var comp = new int[n];
            var sizes = new List<int> { 0 };
            var queue = new Queue<int>(8192);
            int next = 1;
            bool Solid(int i) => cells[i] > 0.5f;
            for (int start = 0; start < n; start++)
            {
                if (comp[start] != 0 || !Solid(start)) continue;
                int id = next++;
                int count = 0;
                comp[start] = id;
                queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    int i = queue.Dequeue();
                    count++;
                    int z = i / plane, r = i - z * plane, y = r / w, x = r - y * w;
                    void Visit(int vx, int vy, int vz)
                    {
                        if (vy < 0 || vy >= h || vz < 0 || vz >= d) return;
                        vx = (vx % w + w) % w;
                        int j = vz * plane + vy * w + vx;
                        if (comp[j] != 0 || !Solid(j)) return;
                        comp[j] = id;
                        queue.Enqueue(j);
                    }
                    Visit(x + 1, y, z); Visit(x - 1, y, z);
                    Visit(x, y + 1, z); Visit(x, y - 1, z);
                    Visit(x, y, z + 1); Visit(x, y, z - 1);
                    if (y == 0 || y == h - 1)
                        for (int k = 0; k < w; k += 8) Visit(k, y, z);
                }
                sizes.Add(count);
            }
            var result = new VolumeResult { Labels = new byte[n], Components = next - 1 };
            if (next <= 2)
            {
                for (int i = 0; i < n; i++) result.Labels[i] = (byte)(comp[i] != 0 ? 1 : 0);
                return result;
            }
            int main = 1;
            for (int c = 2; c < next; c++) if (sizes[c] > sizes[main]) main = c;
            var projections = new Dictionary<int, HashSet<int>>();
            for (int i = 0; i < n; i++)
            {
                int c = comp[i];
                if (c == 0) continue;
                if (c == main) { result.Labels[i] = 1; continue; }
                result.Labels[i] = 2;
                if (sizes[c] < minCells) continue; // crumbs just vanish
                if (!projections.TryGetValue(c, out var set)) projections[c] = set = new HashSet<int>();
                set.Add(i % plane);
            }
            foreach (var kv in projections)
            {
                var isl = new Island { Id = kv.Key, Pixels = new List<int>(kv.Value), MinX = int.MaxValue, MinY = int.MaxValue, MaxX = int.MinValue, MaxY = int.MinValue };
                foreach (int px in isl.Pixels)
                {
                    int y = px / w;
                    if (y == 0) isl.TouchesTop = true;
                    if (y == h - 1) isl.TouchesBottom = true;
                }
                isl.Count = isl.Pixels.Count;
                Finalise(isl, w, h);
                result.Pieces.Add(isl);
            }
            return result;
        }

        /// <summary>Rasterises islands into a full-size R8 texture for stamping into the cut channel.</summary>
        public static Texture2D ToTexture(List<Island> islands, int w, int h)
        {
            var bytes = new byte[w * h];
            foreach (var isl in islands)
            {
                foreach (int packed in isl.Pixels)
                {
                    if (isl.Count < 0)
                    {
                        bytes[packed] = 255; // crumbs keep the original stride
                        continue;
                    }
                    int x = packed % (w * 2), y = packed / (w * 2);
                    bytes[y * w + (x % w)] = 255;
                }
            }
            var tex = new Texture2D(w, h, TextureFormat.R8, false, true) { filterMode = FilterMode.Bilinear, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp };
            tex.SetPixelData(bytes, 0);
            tex.Apply(false, false);
            return tex;
        }
    }
}
