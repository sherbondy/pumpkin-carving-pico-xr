using System.Collections.Generic;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>Plain mesh arrays (built off the main thread, turned into a Mesh on it).</summary>
    public sealed class ChunkData
    {
        public List<Vector3> Positions = new List<Vector3>();
        public List<Vector3> Normals = new List<Vector3>();
        public List<Vector4> Tangents = new List<Vector4>();
        public List<Vector2> UVs = new List<Vector2>();
        public List<Color> Colors = new List<Color>();
        public List<int> Skin = new List<int>();
        public List<int> Flesh = new List<int>();
        public Vector3 Centroid;
        public Vector3 OutwardNormal;
        public bool IsLid;
        public float Area;

        public Mesh ToMesh()
        {
            var m = new Mesh { name = "PumpkinChunk" };
            if (Positions.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(Positions);
            m.SetNormals(Normals);
            m.SetTangents(Tangents);
            m.SetUVs(0, UVs);
            m.SetColors(Colors);
            m.subMeshCount = 2;
            m.SetTriangles(Skin, 0);
            m.SetTriangles(Flesh, 1);
            m.RecalculateBounds();
            return m;
        }
    }

    /// <summary>
    /// Turns a cut-free island of the carve mask into a solid piece of pumpkin: outer skin,
    /// inner flesh and cut walls, via marching squares on the island's texels (shared vertices
    /// on the surfaces, flat-shaded walls). Thread-safe (pure math, no Unity objects).
    /// </summary>
    public static class ChunkBuilder
    {
        const int TargetCells = 1400;

        public static ChunkData Build(PumpkinShape shape, Island isl, int texW, int texH)
        {
            int stride = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(isl.Count / (float)TargetCells)));
            // Islands that go all the way round (the lid) wrap across the u seam.
            bool fullRing = isl.MaxX - isl.MinX >= texW - 3 * stride;
            int x0 = fullRing ? 0 : isl.MinX - stride;
            int y0 = Mathf.Max(0, isl.MinY - stride);
            int gw = fullRing ? texW / stride + 2 : (isl.MaxX + stride - x0) / stride + 2;
            int gh = (Mathf.Min(texH - 1, isl.MaxY + stride) - y0) / stride + 2;

            // Bin island texels into stride x stride blocks (coverage fraction per block).
            var counts = new float[gw * gh];
            int packW = texW * 2;
            foreach (int packed in isl.Pixels)
            {
                int x = packed % packW, y = packed / packW;
                int gy = (y - y0) / stride;
                if (gy < 0 || gy >= gh) continue;
                int gx = (x - x0) / stride;
                if (gx >= 0 && gx < gw) counts[gy * gw + gx] += 1f;
                if (fullRing)
                {
                    int gx2 = (x + texW - x0) / stride;
                    if (gx2 >= 0 && gx2 < gw) counts[gy * gw + gx2] += 1f;
                }
            }
            float full = stride * stride;
            var field = new float[gw * gh];
            for (int i = 0; i < field.Length; i++) field[i] = Mathf.Clamp01(counts[i] / full);
            // Smooth the coverage so the outline follows the cut rather than the grid's staircase.
            if (stride <= 2)
            {
                field = Smooth(field, gw, gh, fullRing);
                field = Smooth(field, gw, gh, fullRing);
            }

            var data = new ChunkData { IsLid = isl.TouchesTop };
            float T = shape.Thickness;
            float half = stride * 0.5f;
            Vector2 UVAt(float gx, float gy) => new Vector2((x0 + gx * stride + half) / texW, Mathf.Clamp01((y0 + gy * stride + half) / texH));

            Vector3 ApproxNormal(Vector3 p)
            {
                var n = new Vector3(p.x / (shape.Rxz * shape.Rxz), p.y / (shape.Ry * shape.Ry), p.z / (shape.Rxz * shape.Rxz));
                return n.sqrMagnitude > 1e-12f ? n.normalized : Vector3.up;
            }

            int AddVertex(Vector3 p, Vector3 n, Vector2 uv, float depth, Vector4 tangent)
            {
                data.Positions.Add(p);
                data.Normals.Add(n);
                data.UVs.Add(uv);
                data.Colors.Add(new Color(depth, 0f, 0f, 1f));
                data.Tangents.Add(tangent);
                return data.Positions.Count - 1;
            }

            // Shared surface vertices: corners keyed by grid point, crossings keyed by grid edge.
            var outerMap = new Dictionary<long, int>();
            var innerMap = new Dictionary<long, int>();
            Vector3 centroid = Vector3.zero;
            int centroidN = 0;

            (int outer, int inner) Shared(long key, Vector2 g)
            {
                if (outerMap.TryGetValue(key, out int o)) return (o, innerMap[key]);
                var uv = UVAt(g.x, g.y);
                var po = shape.Evaluate(uv.x, uv.y, 0f);
                var n = ApproxNormal(po);
                var tan = Vector3.Cross(Vector3.up, n);
                if (tan.sqrMagnitude < 1e-8f) tan = Vector3.right;
                tan.Normalize();
                o = AddVertex(po, n, uv, 0f, new Vector4(tan.x, tan.y, tan.z, 1f));
                var pi = shape.Evaluate(uv.x, uv.y, T);
                int ii = AddVertex(pi, -ApproxNormal(pi), uv, 1f, new Vector4(1, 0, 0, 1));
                outerMap[key] = o;
                innerMap[key] = ii;
                centroid += po;
                centroidN++;
                return (o, ii);
            }

            long CornerKey(int gx, int gy) => ((long)gy * (gw + 1) + gx) * 3;
            long HEdgeKey(int gx, int gy) => ((long)gy * (gw + 1) + gx) * 3 + 1;   // (gx,gy)-(gx+1,gy)
            long VEdgeKey(int gx, int gy) => ((long)gy * (gw + 1) + gx) * 3 + 2;   // (gx,gy)-(gx,gy+1)

            float F(int gx, int gy) => field[gy * gw + gx];

            var polyKeys = new List<long>(8);
            var polyPts = new List<Vector2>(8);
            var polyCross = new List<bool>(8);
            float area = 0f;

            for (int gy = 0; gy < gh - 1; gy++)
            for (int gx = 0; gx < gw - 1; gx++)
            {
                float f0 = F(gx, gy), f1 = F(gx + 1, gy), f2 = F(gx + 1, gy + 1), f3 = F(gx, gy + 1);
                bool i0 = f0 >= 0.5f, i1 = f1 >= 0.5f, i2 = f2 >= 0.5f, i3 = f3 >= 0.5f;
                if (!i0 && !i1 && !i2 && !i3) continue;

                polyKeys.Clear();
                polyPts.Clear();
                polyCross.Clear();

                void Corner(bool inside, int cx, int cy)
                {
                    if (!inside) return;
                    polyKeys.Add(CornerKey(cx, cy));
                    polyPts.Add(new Vector2(cx, cy));
                    polyCross.Add(false);
                }

                // Crossing on an edge, interpolated from its canonical (left/bottom) end so both
                // neighbouring cells agree exactly.
                void Cross(bool a, bool b, long key, Vector2 pa, Vector2 pb, float fa, float fb)
                {
                    if (a == b) return;
                    float t = Mathf.Clamp(Mathf.Abs(fb - fa) > 1e-6f ? (0.5f - fa) / (fb - fa) : 0.5f, 0.02f, 0.98f);
                    polyKeys.Add(key);
                    polyPts.Add(Vector2.Lerp(pa, pb, t));
                    polyCross.Add(true);
                }

                Corner(i0, gx, gy);
                Cross(i0, i1, HEdgeKey(gx, gy), new Vector2(gx, gy), new Vector2(gx + 1, gy), f0, f1);
                Corner(i1, gx + 1, gy);
                Cross(i1, i2, VEdgeKey(gx + 1, gy), new Vector2(gx + 1, gy), new Vector2(gx + 1, gy + 1), f1, f2);
                Corner(i2, gx + 1, gy + 1);
                Cross(i3, i2, HEdgeKey(gx, gy + 1), new Vector2(gx, gy + 1), new Vector2(gx + 1, gy + 1), f3, f2);
                Corner(i3, gx, gy + 1);
                Cross(i0, i3, VEdgeKey(gx, gy), new Vector2(gx, gy), new Vector2(gx, gy + 1), f0, f3);
                if (polyKeys.Count < 3) continue;

                var outerIdx = new int[polyKeys.Count];
                var innerIdx = new int[polyKeys.Count];
                for (int i = 0; i < polyKeys.Count; i++)
                {
                    var (o, n) = Shared(polyKeys[i], polyPts[i]);
                    outerIdx[i] = o;
                    innerIdx[i] = n;
                }
                for (int i = 1; i < polyKeys.Count - 1; i++)
                {
                    AddOriented(data.Skin, data, outerIdx[0], outerIdx[i], outerIdx[i + 1], data.Normals[outerIdx[0]]);
                    AddOriented(data.Flesh, data, innerIdx[0], innerIdx[i], innerIdx[i + 1], data.Normals[innerIdx[0]]);
                    area += 0.5f * Vector3.Cross(data.Positions[outerIdx[i]] - data.Positions[outerIdx[0]],
                        data.Positions[outerIdx[i + 1]] - data.Positions[outerIdx[0]]).magnitude;
                }

                // Walls along the contour: consecutive crossing points within the cell walk.
                for (int i = 0; i < polyKeys.Count; i++)
                {
                    int j = (i + 1) % polyKeys.Count;
                    if (!polyCross[i] || !polyCross[j]) continue;
                    var pa = polyPts[i];
                    var pb = polyPts[j];
                    var uvA = UVAt(pa.x, pa.y);
                    var uvB = UVAt(pb.x, pb.y);
                    var ao = data.Positions[outerIdx[i]];
                    var bo = data.Positions[outerIdx[j]];
                    var ai = data.Positions[innerIdx[i]];
                    var bi = data.Positions[innerIdx[j]];
                    // The wall faces away from the island interior.
                    var mid = (pa + pb) * 0.5f;
                    // Point slightly outside the island along the segment normal.
                    var dir = pb - pa;
                    var perp = new Vector2(dir.y, -dir.x).normalized * 0.25f;
                    float fMid = SampleField(field, gw, gh, mid + perp);
                    if (fMid >= 0.5f) perp = -perp;
                    var uvM = UVAt(mid.x, mid.y);
                    var uvR = UVAt(mid.x + perp.x, mid.y + perp.y);
                    var wallN = (shape.Evaluate(uvR.x, uvR.y) - shape.Evaluate(uvM.x, uvM.y)).normalized;
                    int a0 = AddVertex(ao, wallN, uvA, 0f, new Vector4(1, 0, 0, 1));
                    int b0 = AddVertex(bo, wallN, uvB, 0f, new Vector4(1, 0, 0, 1));
                    int b1 = AddVertex(bi, wallN, uvB, 1f, new Vector4(1, 0, 0, 1));
                    int a1 = AddVertex(ai, wallN, uvA, 1f, new Vector4(1, 0, 0, 1));
                    AddOriented(data.Flesh, data, a0, b0, b1, wallN);
                    AddOriented(data.Flesh, data, a0, b1, a1, wallN);
                }
            }

            data.Area = area;
            if (centroidN > 0)
            {
                data.Centroid = centroid / centroidN;
                data.OutwardNormal = ApproxNormal(data.Centroid);
            }
            return data;
        }

        /// <summary>One [1 2 1] binomial pass in each direction (wrapping round for a full ring).</summary>
        static float[] Smooth(float[] f, int w, int h, bool wrap)
        {
            var tmp = new float[f.Length];
            var outF = new float[f.Length];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int xl = x - 1, xr = x + 1;
                if (wrap) { xl = (xl + w) % w; xr %= w; } else { xl = Mathf.Max(xl, 0); xr = Mathf.Min(xr, w - 1); }
                tmp[y * w + x] = (f[y * w + xl] + 2f * f[y * w + x] + f[y * w + xr]) * 0.25f;
            }
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int yd = Mathf.Max(y - 1, 0), yu = Mathf.Min(y + 1, h - 1);
                outF[y * w + x] = (tmp[yd * w + x] + 2f * tmp[y * w + x] + tmp[yu * w + x]) * 0.25f;
            }
            return outF;
        }

        static float SampleField(float[] field, int gw, int gh, Vector2 g)
        {
            int x = Mathf.Clamp(Mathf.FloorToInt(g.x), 0, gw - 2);
            int y = Mathf.Clamp(Mathf.FloorToInt(g.y), 0, gh - 2);
            float fx = Mathf.Clamp01(g.x - x), fy = Mathf.Clamp01(g.y - y);
            float a = Mathf.Lerp(field[y * gw + x], field[y * gw + x + 1], fx);
            float b = Mathf.Lerp(field[(y + 1) * gw + x], field[(y + 1) * gw + x + 1], fx);
            return Mathf.Lerp(a, b, fy);
        }

        static void AddOriented(List<int> tris, ChunkData d, int a, int b, int c, Vector3 desired)
        {
            var n = Vector3.Cross(d.Positions[b] - d.Positions[a], d.Positions[c] - d.Positions[a]);
            if (Vector3.Dot(n, desired) >= 0f) { tris.Add(a); tris.Add(b); tris.Add(c); }
            else { tris.Add(a); tris.Add(c); tris.Add(b); }
        }
    }
}
