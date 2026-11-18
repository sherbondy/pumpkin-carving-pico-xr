using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>
    /// The areas you've closed off with the marker. After every ink update the ink is read back,
    /// the skin that isn't inked is flood-filled on a worker thread, and every pocket enclosed by
    /// ink (not the big outside) becomes a numbered region: drawn with marching dotted borders, used
    /// to keep the gouge and etcher inside the region they start in, and its edge (the drawn line)
    /// becomes a guide the knife is drawn towards.
    /// </summary>
    public sealed class RegionMap : IDisposable
    {
        public const int W = CarveCanvas.MarksWidth, H = CarveCanvas.MarksHeight;
        const int GX = 96, GY = 48;
        const byte InkThreshold = 90;

        /// <summary>Region ids (R8, id / 255), point-sampled by the shell shader and the carve kernels.</summary>
        public Texture2D Texture { get; private set; }
        public int Count { get; private set; }
        public bool HasRegions => Count > 0;
        /// <summary>Bumps when a new map is in.</summary>
        public int Version { get; private set; }

        readonly PumpkinShape m_Shape;
        readonly ConcurrentQueue<Action> m_Main = new ConcurrentQueue<Action>();
        byte[] m_Ids = new byte[W * H];
        Vector2[] m_Points = Array.Empty<Vector2>();
        byte[] m_PointRegion = Array.Empty<byte>();
        List<int>[] m_Grid;
        bool m_InFlight, m_Pending;
        CarveCanvas m_Canvas;

        public RegionMap(PumpkinShape shape)
        {
            m_Shape = shape;
            Texture = new Texture2D(W, H, TextureFormat.R8, false, true)
            {
                name = "MarkedRegions", filterMode = FilterMode.Point, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp,
            };
            Texture.SetPixelData(m_Ids, 0);
            Texture.Apply(false, false);
        }

        /// <summary>Re-reads the ink and rebuilds the regions (coalesces while one is in flight).</summary>
        public void Request(CarveCanvas canvas)
        {
            m_Canvas = canvas;
            if (canvas == null) return;
            if (m_InFlight) { m_Pending = true; return; }
            m_InFlight = true;
            canvas.RequestInkReadback(ink =>
            {
                if (ink == null) { m_InFlight = false; return; }
                Task.Run(() =>
                {
                    try
                    {
                        var r = Compute(ink);
                        m_Main.Enqueue(() => Apply(r));
                    }
                    catch (Exception e)
                    {
                        m_Main.Enqueue(() => { Debug.LogException(e); m_InFlight = false; });
                    }
                });
            });
        }

        /// <summary>Applies finished work (main thread, once a frame).</summary>
        public void Poll()
        {
            while (m_Main.TryDequeue(out var a)) a();
        }

        sealed class Result
        {
            public byte[] Ids;
            public int Count;
            public Vector2[] Points;
            public byte[] PointRegion;
            public List<int>[] Grid;
        }

        static Result Compute(byte[] ink)
        {
            int n = W * H;
            var label = new int[n];
            var sizes = new List<int> { 0 };
            var queue = new Queue<int>(4096);
            int next = 1;
            for (int s = 0; s < n; s++)
            {
                if (label[s] != 0 || ink[s] >= InkThreshold) continue;
                int id = next++, count = 0;
                label[s] = id;
                queue.Enqueue(s);
                while (queue.Count > 0)
                {
                    int i = queue.Dequeue();
                    count++;
                    int y = i / W, x = i - y * W;
                    void Visit(int vx, int vy)
                    {
                        if (vy < 0 || vy >= H) return;
                        vx = (vx + W) % W;
                        int j = vy * W + vx;
                        if (label[j] != 0 || ink[j] >= InkThreshold) return;
                        label[j] = id;
                        queue.Enqueue(j);
                    }
                    Visit(x + 1, y); Visit(x - 1, y); Visit(x, y + 1); Visit(x, y - 1);
                    if (y == 0 || y == H - 1) for (int k = 0; k < W; k += 16) Visit(k, y);
                }
                sizes.Add(count);
            }
            var r = new Result { Ids = new byte[n] };
            if (next <= 2) { r.Points = Array.Empty<Vector2>(); r.PointRegion = Array.Empty<byte>(); r.Grid = NewGrid(); return r; }
            // The big outside isn't a region; nor are specks or something larger than half the skin.
            int outside = 1;
            for (int c = 2; c < next; c++) if (sizes[c] > sizes[outside]) outside = c;
            var map = new Dictionary<int, byte>();
            foreach (int c in Enumerable(next))
            {
                if (c == outside || sizes[c] < 40 || sizes[c] > n * 0.45f || map.Count >= 250) continue;
                map[c] = (byte)(map.Count + 1);
            }
            for (int i = 0; i < n; i++)
                if (label[i] != 0 && map.TryGetValue(label[i], out var id)) r.Ids[i] = id;
            r.Count = map.Count;

            // Guide points: ink texels touching a region (the drawn line, just inside its edge).
            var pts = new List<Vector2>();
            var reg = new List<byte>();
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int i = y * W + x;
                if (ink[i] < InkThreshold) continue;
                byte found = 0;
                for (int dy = -1; dy <= 1 && found == 0; dy++)
                for (int dx = -1; dx <= 1 && found == 0; dx++)
                {
                    int yy = y + dy;
                    if (yy < 0 || yy >= H) continue;
                    found = r.Ids[yy * W + (x + dx + W) % W];
                }
                if (found == 0) continue;
                pts.Add(new Vector2((x + 0.5f) / W, (y + 0.5f) / H));
                reg.Add(found);
            }
            r.Points = pts.ToArray();
            r.PointRegion = reg.ToArray();
            r.Grid = NewGrid();
            for (int k = 0; k < r.Points.Length; k++) r.Grid[Cell(r.Points[k])].Add(k);
            return r;
        }

        static IEnumerable<int> Enumerable(int next) { for (int c = 1; c < next; c++) yield return c; }

        static List<int>[] NewGrid()
        {
            var g = new List<int>[GX * GY];
            for (int i = 0; i < g.Length; i++) g[i] = new List<int>();
            return g;
        }

        static int Cell(Vector2 uv)
        {
            int cx = Mathf.Clamp((int)(Mathf.Repeat(uv.x, 1f) * GX), 0, GX - 1);
            int cy = Mathf.Clamp((int)(Mathf.Clamp01(uv.y) * GY), 0, GY - 1);
            return cy * GX + cx;
        }

        void Apply(Result r)
        {
            m_InFlight = false;
            m_Ids = r.Ids;
            m_Points = r.Points;
            m_PointRegion = r.PointRegion;
            m_Grid = r.Grid;
            Count = r.Count;
            Texture.SetPixelData(m_Ids, 0);
            Texture.Apply(false, false);
            Version++;
            if (m_Pending)
            {
                m_Pending = false;
                Request(m_Canvas);
            }
        }

        /// <summary>The region at a shell uv (0 = none).</summary>
        public int RegionAt(Vector2 uv)
        {
            int x = Mathf.Clamp((int)(Mathf.Repeat(uv.x, 1f) * W), 0, W - 1);
            int y = Mathf.Clamp((int)(Mathf.Clamp01(uv.y) * H), 0, H - 1);
            return m_Ids[y * W + x];
        }

        /// <summary>
        /// The nearest point of a drawn region edge within <paramref name="maxDist"/> metres (on the
        /// surface) of <paramref name="uv"/>, optionally only edges of region <paramref name="only"/>.
        /// The result's u is unwrapped next to the query's.
        /// </summary>
        public bool Nearest(Vector2 uv, float maxDist, int only, out Vector2 best, out int region, out float dist)
        {
            best = uv;
            region = 0;
            dist = float.MaxValue;
            if (m_Grid == null || m_Points.Length == 0) return false;
            var metric = m_Shape.Metric(Mathf.Repeat(uv.x, 1f), Mathf.Clamp(uv.y, 0.02f, 0.98f));
            float du = maxDist / Mathf.Max(metric.x, 1e-4f), dv = maxDist / Mathf.Max(metric.y, 1e-4f);
            int cx0 = Mathf.FloorToInt((uv.x - du) * GX), cx1 = Mathf.FloorToInt((uv.x + du) * GX);
            int cy0 = Mathf.Max(0, Mathf.FloorToInt((uv.y - dv) * GY)), cy1 = Mathf.Min(GY - 1, Mathf.FloorToInt((uv.y + dv) * GY));
            if (cx1 - cx0 >= GX) { cx0 = 0; cx1 = GX - 1; }
            float bestD2 = maxDist * maxDist;
            bool found = false;
            for (int cy = cy0; cy <= cy1; cy++)
            for (int cxu = cx0; cxu <= cx1; cxu++)
            {
                int cx = ((cxu % GX) + GX) % GX;
                foreach (int k in m_Grid[cy * GX + cx])
                {
                    if (only > 0 && m_PointRegion[k] != only) continue;
                    var p = m_Points[k];
                    float pu = uv.x + MathUtil.WrapDelta(p.x - uv.x);
                    float ex = (pu - uv.x) * metric.x, ey = (p.y - uv.y) * metric.y;
                    float d2 = ex * ex + ey * ey;
                    if (d2 >= bestD2) continue;
                    bestD2 = d2;
                    best = new Vector2(pu, p.y);
                    region = m_PointRegion[k];
                    found = true;
                }
            }
            if (found) dist = Mathf.Sqrt(bestD2);
            return found;
        }

        public void Dispose()
        {
            if (Texture != null) ObjectUtil.SafeDestroy(Texture);
            Texture = null;
        }
    }
}
