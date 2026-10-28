using System;
using System.Collections.Generic;
using System.IO;

namespace PumpkinCarving
{
    /// <summary>
    /// Animated GIF writer for the 360° spin. Pure C# with no Unity calls, so it runs on a worker
    /// thread: one 256-colour palette for the whole animation by median cut over a 15-bit histogram,
    /// a 4x4 ordered dither (smooth gradients that still compress well), and GIF LZW.
    /// </summary>
    public static class GifEncoder
    {
        /// <param name="frames">RGBA32 pixels, bottom row first (as read back from the GPU).</param>
        /// <param name="delayCs">Frame delay in hundredths of a second.</param>
        public static byte[] Encode(IList<byte[]> frames, int width, int height, int delayCs, Action<float> progress = null)
        {
            var palette = BuildPalette(frames, width, height, out var lookup);
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(new[] { (byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'9', (byte)'a' });
                w.Write((ushort)width);
                w.Write((ushort)height);
                w.Write((byte)0xF7);          // global colour table, 8 bits/colour, 256 entries
                w.Write((byte)0);             // background colour
                w.Write((byte)0);             // aspect
                for (int i = 0; i < 256; i++)
                {
                    w.Write(palette[i * 3]);
                    w.Write(palette[i * 3 + 1]);
                    w.Write(palette[i * 3 + 2]);
                }
                // Loop forever (NETSCAPE2.0 application extension).
                w.Write(new byte[] { 0x21, 0xFF, 0x0B });
                w.Write(System.Text.Encoding.ASCII.GetBytes("NETSCAPE2.0"));
                w.Write(new byte[] { 0x03, 0x01, 0x00, 0x00, 0x00 });

                var indices = new byte[width * height];
                var lzw = new Lzw();
                for (int f = 0; f < frames.Count; f++)
                {
                    Index(frames[f], width, height, palette, lookup, indices);
                    // Graphic control extension: delay, no transparency.
                    w.Write(new byte[] { 0x21, 0xF9, 0x04, 0x04 });
                    w.Write((ushort)delayCs);
                    w.Write(new byte[] { 0x00, 0x00 });
                    // Image descriptor: full frame, no local table.
                    w.Write((byte)0x2C);
                    w.Write((ushort)0);
                    w.Write((ushort)0);
                    w.Write((ushort)width);
                    w.Write((ushort)height);
                    w.Write((byte)0);
                    lzw.Write(w, indices);
                    progress?.Invoke((f + 1f) / frames.Count);
                }
                w.Write((byte)0x3B);
                w.Flush();
                return ms.ToArray();
            }
        }

        // ---- Palette ------------------------------------------------------------------------------

        sealed class Box { public int Lo, Hi; }

        /// <summary>
        /// Median cut over the occupied 5-5-5 bins of all frames. <paramref name="lookup"/> maps each
        /// bin to its palette entry (-1 for bins no pixel used, filled in lazily by nearest colour).
        /// </summary>
        static byte[] BuildPalette(IList<byte[]> frames, int width, int height, out int[] lookup)
        {
            var hist = new int[32768];
            foreach (var px in frames)
                for (int i = 0; i < width * height; i++)
                {
                    int o = i * 4;
                    hist[(px[o] >> 3) << 10 | (px[o + 1] >> 3) << 5 | (px[o + 2] >> 3)]++;
                }
            var bins = new List<int>();
            for (int i = 0; i < hist.Length; i++) if (hist[i] > 0) bins.Add(i);
            var arr = bins.ToArray();
            var boxes = new List<Box> { new Box { Lo = 0, Hi = arr.Length } };
            while (boxes.Count < 256)
            {
                // Split the box with the most pixels times the widest channel range.
                Box best = null;
                long bestScore = 0;
                int bestAxis = 0;
                foreach (var b in boxes)
                {
                    if (b.Hi - b.Lo < 2) continue;
                    Range(arr, b, out int axis, out int range);
                    long count = 0;
                    for (int i = b.Lo; i < b.Hi; i++) count += hist[arr[i]];
                    long score = count * range;
                    if (score > bestScore) { bestScore = score; best = b; bestAxis = axis; }
                }
                if (best == null) break;
                int shift = bestAxis == 0 ? 10 : bestAxis == 1 ? 5 : 0;
                Array.Sort(arr, best.Lo, best.Hi - best.Lo, Comparer<int>.Create((x, y) => ((x >> shift) & 31).CompareTo((y >> shift) & 31)));
                long total = 0, half;
                for (int i = best.Lo; i < best.Hi; i++) total += hist[arr[i]];
                half = total / 2;
                int split = best.Lo + 1;
                long acc = 0;
                for (int i = best.Lo; i < best.Hi - 1; i++)
                {
                    acc += hist[arr[i]];
                    if (acc >= half) { split = i + 1; break; }
                }
                boxes.Add(new Box { Lo = split, Hi = best.Hi });
                best.Hi = split;
            }

            var palette = new byte[256 * 3];
            lookup = new int[32768];
            for (int i = 0; i < lookup.Length; i++) lookup[i] = -1;
            for (int k = 0; k < boxes.Count; k++)
            {
                long r = 0, g = 0, bl = 0, n = 0;
                var b = boxes[k];
                for (int i = b.Lo; i < b.Hi; i++)
                {
                    int c = arr[i], h = hist[c];
                    r += ((c >> 10) & 31) * h;
                    g += ((c >> 5) & 31) * h;
                    bl += (c & 31) * h;
                    n += h;
                    lookup[c] = k;
                }
                if (n == 0) continue;
                palette[k * 3] = (byte)Math.Min(255, (r * 255 / (31 * n)));
                palette[k * 3 + 1] = (byte)Math.Min(255, (g * 255 / (31 * n)));
                palette[k * 3 + 2] = (byte)Math.Min(255, (bl * 255 / (31 * n)));
            }
            return palette;
        }

        static void Range(int[] arr, Box b, out int axis, out int range)
        {
            int rMin = 31, rMax = 0, gMin = 31, gMax = 0, bMin = 31, bMax = 0;
            for (int i = b.Lo; i < b.Hi; i++)
            {
                int c = arr[i];
                int r = (c >> 10) & 31, g = (c >> 5) & 31, bl = c & 31;
                if (r < rMin) rMin = r; if (r > rMax) rMax = r;
                if (g < gMin) gMin = g; if (g > gMax) gMax = g;
                if (bl < bMin) bMin = bl; if (bl > bMax) bMax = bl;
            }
            int rr = rMax - rMin, gg = gMax - gMin, bb = bMax - bMin;
            if (gg >= rr && gg >= bb) { axis = 1; range = gg; }
            else if (rr >= bb) { axis = 0; range = rr; }
            else { axis = 2; range = bb; }
        }

        static readonly int[] k_Bayer = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };

        /// <summary>Palette indices, top row first, with a 4x4 ordered dither.</summary>
        static void Index(byte[] px, int width, int height, byte[] palette, int[] lookup, byte[] indices)
        {
            for (int y = 0; y < height; y++)
            {
                int srcRow = (height - 1 - y) * width;
                for (int x = 0; x < width; x++)
                {
                    int o = (srcRow + x) * 4;
                    int d = (k_Bayer[(y & 3) * 4 + (x & 3)] - 8) / 2; // about ±4 of 255
                    int r = Clamp(px[o] + d), g = Clamp(px[o + 1] + d), b = Clamp(px[o + 2] + d);
                    int key = (r >> 3) << 10 | (g >> 3) << 5 | (b >> 3);
                    int idx = lookup[key];
                    if (idx < 0) lookup[key] = idx = Nearest(palette, (key >> 10) * 255 / 31, ((key >> 5) & 31) * 255 / 31, (key & 31) * 255 / 31);
                    indices[y * width + x] = (byte)idx;
                }
            }
        }

        static int Clamp(int v) => v < 0 ? 0 : v > 255 ? 255 : v;

        static int Nearest(byte[] palette, int r, int g, int b)
        {
            int best = 0, bestD = int.MaxValue;
            for (int i = 0; i < 256; i++)
            {
                int dr = palette[i * 3] - r, dg = palette[i * 3 + 1] - g, db = palette[i * 3 + 2] - b;
                int dd = dr * dr * 2 + dg * dg * 4 + db * db * 3;
                if (dd < bestD) { bestD = dd; best = i; }
            }
            return best;
        }

        // ---- LZW --------------------------------------------------------------------------------------

        /// <summary>GIF-flavoured LZW with variable code width (9-12 bits), 8-bit symbols.</summary>
        sealed class Lzw
        {
            const int MaxCode = 4096;
            readonly int[] m_Next = new int[MaxCode * 256];
            readonly List<int> m_Used = new List<int>();
            readonly byte[] m_Block = new byte[255];
            int m_BlockLen, m_Bits, m_BitCount;
            BinaryWriter m_Out;

            public void Write(BinaryWriter w, byte[] data)
            {
                const int minBits = 8, clear = 256, eoi = 257;
                m_Out = w;
                w.Write((byte)minBits);
                m_BlockLen = m_Bits = m_BitCount = 0;
                Reset();
                int codeSize = minBits + 1, nextCode = eoi + 1;
                Emit(clear, codeSize);
                int prefix = data[0];
                for (int i = 1; i < data.Length; i++)
                {
                    int k = data[i];
                    int slot = prefix * 256 + k;
                    int code = m_Next[slot];
                    if (code != 0)
                    {
                        prefix = code;
                        continue;
                    }
                    Emit(prefix, codeSize);
                    if (nextCode < MaxCode)
                    {
                        m_Next[slot] = nextCode;
                        m_Used.Add(slot);
                        if (nextCode == (1 << codeSize) && codeSize < 12) codeSize++;
                        nextCode++;
                    }
                    else
                    {
                        Emit(clear, codeSize);
                        Reset();
                        codeSize = minBits + 1;
                        nextCode = eoi + 1;
                    }
                    prefix = k;
                }
                Emit(prefix, codeSize);
                Emit(eoi, codeSize);
                if (m_BitCount > 0) Byte((byte)m_Bits);
                FlushBlock();
                w.Write((byte)0); // block terminator
            }

            void Reset()
            {
                foreach (int s in m_Used) m_Next[s] = 0;
                m_Used.Clear();
            }

            void Emit(int code, int size)
            {
                m_Bits |= code << m_BitCount;
                m_BitCount += size;
                while (m_BitCount >= 8)
                {
                    Byte((byte)(m_Bits & 0xFF));
                    m_Bits >>= 8;
                    m_BitCount -= 8;
                }
            }

            void Byte(byte b)
            {
                m_Block[m_BlockLen++] = b;
                if (m_BlockLen == 255) FlushBlock();
            }

            void FlushBlock()
            {
                if (m_BlockLen == 0) return;
                m_Out.Write((byte)m_BlockLen);
                m_Out.Write(m_Block, 0, m_BlockLen);
                m_BlockLen = 0;
            }
        }
    }
}
