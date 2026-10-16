using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PumpkinCarving
{
    /// <summary>
    /// Procedural mesh construction helpers. Everything in the experience is generated at
    /// runtime from code, so the app ships with no imported models.
    /// </summary>
    public static class ProcMesh
    {
        public delegate Vector3 SurfaceFn(float u, float v);

        /// <summary>
        /// Builds a grid mesh from a parametric surface. Normals and tangents come from the
        /// surface function itself (central differences), so UV seams stay smooth.
        /// </summary>
        public static Mesh Parametric(string name, SurfaceFn f, int nu, int nv, bool wrapU, bool flip = false,
            Func<float, float, Color> color = null, Func<float, float, Vector2> uv = null,
            Func<float, float, Vector2> uv2 = null)
        {
            int cols = nu + 1, rows = nv + 1;
            var pos = new Vector3[cols * rows];
            var nrm = new Vector3[cols * rows];
            var tan = new Vector4[cols * rows];
            var uvs = new Vector2[cols * rows];
            var uvs2 = uv2 != null ? new Vector2[cols * rows] : null;
            var cols32 = color != null ? new Color[cols * rows] : null;
            const float e = 1e-3f;

            for (int j = 0; j < rows; j++)
            {
                float v = j / (float)nv;
                for (int i = 0; i < cols; i++)
                {
                    float u = i / (float)nu;
                    int k = j * cols + i;
                    var p = f(u, v);
                    pos[k] = p;
                    float ua = wrapU ? u - e : Mathf.Max(0f, u - e), ub = wrapU ? u + e : Mathf.Min(1f, u + e);
                    float va = Mathf.Max(0f, v - e), vb = Mathf.Min(1f, v + e);
                    var du = (f(ub, v) - f(ua, v)) / Mathf.Max(1e-6f, ub - ua);
                    var dv = (f(u, vb) - f(u, va)) / Mathf.Max(1e-6f, vb - va);
                    var n = Vector3.Cross(du, dv);
                    if (n.sqrMagnitude < 1e-12f)
                    {
                        // Degenerate (pole): sample a ring slightly away and average.
                        float vv = v < 0.5f ? 0.01f : 0.99f;
                        n = Vector3.zero;
                        for (int s = 0; s < 8; s++)
                        {
                            float us = s / 8f;
                            var a = f(us + e, vv) - f(us - e, vv);
                            var b = f(us, Mathf.Min(1f, vv + e)) - f(us, Mathf.Max(0f, vv - e));
                            n += Vector3.Cross(a, b).normalized;
                        }
                    }
                    n.Normalize();
                    if (flip) n = -n;
                    nrm[k] = n;
                    var t = du.sqrMagnitude > 1e-12f ? du.normalized : Vector3.Cross(n, Vector3.up).normalized;
                    float w = Vector3.Dot(Vector3.Cross(n, t), dv) >= 0f ? 1f : -1f;
                    tan[k] = new Vector4(t.x, t.y, t.z, w);
                    uvs[k] = uv != null ? uv(u, v) : new Vector2(u, v);
                    if (uvs2 != null) uvs2[k] = uv2(u, v);
                    if (cols32 != null) cols32[k] = color(u, v);
                }
            }

            var tris = new int[nu * nv * 6];
            int ti = 0;
            for (int j = 0; j < nv; j++)
            for (int i = 0; i < nu; i++)
            {
                int a = j * cols + i, b = a + 1, c = a + cols, d = c + 1;
                if (!flip)
                {
                    tris[ti++] = a; tris[ti++] = b; tris[ti++] = c;
                    tris[ti++] = b; tris[ti++] = d; tris[ti++] = c;
                }
                else
                {
                    tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
                    tris[ti++] = b; tris[ti++] = c; tris[ti++] = d;
                }
            }

            var mesh = new Mesh { name = name };
            if (pos.Length > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.vertices = pos;
            mesh.normals = nrm;
            mesh.tangents = tan;
            mesh.uv = uvs;
            if (uvs2 != null) mesh.uv2 = uvs2;
            if (cols32 != null) mesh.colors = cols32;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Lathe (surface of revolution) from a profile r(t), y(t), t in [0,1].</summary>
        /// <summary>
        /// Surface of revolution around Y. The profile (radius, height) runs from the bottom up, e.g.
        /// bottom centre → rim → top centre for a closed disc; faces and normals point outwards.
        /// </summary>
        public static Mesh Lathe(string name, Func<float, Vector2> profile, int segments, int rings,
            Func<float, float, Color> color = null, Func<float, float, float> radialScale = null)
        {
            // With u = angle and v = profile, du × dv points into the solid for an upward profile, so
            // flip winding and normals; otherwise the top cap is culled and you see the bottom cap's
            // inside, coplanar with whatever the object stands on (z-fighting).
            return Parametric(name, (u, v) =>
            {
                var p = profile(v);
                float a = u * MathUtil.TwoPi;
                float r = p.x * (radialScale?.Invoke(u, v) ?? 1f);
                return new Vector3(Mathf.Cos(a) * r, p.y, Mathf.Sin(a) * r);
            }, segments, rings, true, true, color);
        }

        /// <summary>A tube along a polyline with per-point radius. Ends are capped.</summary>
        public static Mesh Tube(string name, IList<Vector3> path, IList<float> radius, int sides, Color col, bool cap = true)
        {
            var b = new MeshBuilder();
            AddTube(b, path, radius, sides, col, cap);
            return b.ToMesh(name);
        }

        public static void AddTube(MeshBuilder b, IList<Vector3> path, IList<float> radius, int sides, Color col, bool cap = true)
        {
            int n = path.Count;
            if (n < 2) return;
            Vector3 prevNormal = Vector3.zero;
            int start = b.VertexCount;
            for (int i = 0; i < n; i++)
            {
                Vector3 fwd = i == 0 ? path[1] - path[0] : i == n - 1 ? path[n - 1] - path[n - 2] : path[i + 1] - path[i - 1];
                fwd.Normalize();
                Vector3 nrm = i == 0
                    ? Vector3.Cross(fwd, Mathf.Abs(fwd.y) < 0.95f ? Vector3.up : Vector3.right).normalized
                    : Vector3.ProjectOnPlane(prevNormal, fwd).normalized;
                if (nrm.sqrMagnitude < 1e-6f) nrm = Vector3.Cross(fwd, Vector3.right).normalized;
                prevNormal = nrm;
                Vector3 bin = Vector3.Cross(fwd, nrm);
                for (int s = 0; s <= sides; s++)
                {
                    float a = s / (float)sides * MathUtil.TwoPi;
                    Vector3 dir = nrm * Mathf.Cos(a) + bin * Mathf.Sin(a);
                    b.AddVertex(path[i] + dir * radius[i], dir, new Vector2(s / (float)sides, i / (float)(n - 1)), col);
                }
            }
            int ring = sides + 1;
            for (int i = 0; i < n - 1; i++)
            for (int s = 0; s < sides; s++)
            {
                int a = start + i * ring + s, c = a + ring;
                b.AddTriangle(a, a + 1, c);
                b.AddTriangle(a + 1, c + 1, c);
            }
            if (!cap) return;
            for (int end = 0; end < 2; end++)
            {
                int i = end == 0 ? 0 : n - 1;
                Vector3 fwd = end == 0 ? (path[0] - path[1]).normalized : (path[n - 1] - path[n - 2]).normalized;
                int center = b.AddVertex(path[i], fwd, new Vector2(0.5f, end), col);
                int first = b.VertexCount;
                for (int s = 0; s <= sides; s++)
                {
                    var src = b.Positions[start + i * ring + s];
                    b.AddVertex(src, fwd, new Vector2(s / (float)sides, end), col);
                }
                for (int s = 0; s < sides; s++)
                {
                    if (end == 0) b.AddTriangle(center, first + s + 1, first + s);
                    else b.AddTriangle(center, first + s, first + s + 1);
                }
            }
        }

        public static Mesh Quad(string name, float w, float h)
        {
            var b = new MeshBuilder();
            b.AddVertex(new Vector3(-w / 2, -h / 2, 0), Vector3.back, new Vector2(0, 0), Color.white);
            b.AddVertex(new Vector3(w / 2, -h / 2, 0), Vector3.back, new Vector2(1, 0), Color.white);
            b.AddVertex(new Vector3(-w / 2, h / 2, 0), Vector3.back, new Vector2(0, 1), Color.white);
            b.AddVertex(new Vector3(w / 2, h / 2, 0), Vector3.back, new Vector2(1, 1), Color.white);
            b.AddTriangle(0, 2, 1);
            b.AddTriangle(1, 2, 3);
            return b.ToMesh(name);
        }

        /// <summary>Unit quad in [0,1]^2 on the XY plane (used for UV-space brush draws).</summary>
        public static Mesh UnitQuad()
        {
            var b = new MeshBuilder();
            b.AddVertex(new Vector3(0, 0, 0), Vector3.back, new Vector2(0, 0), Color.white);
            b.AddVertex(new Vector3(1, 0, 0), Vector3.back, new Vector2(1, 0), Color.white);
            b.AddVertex(new Vector3(0, 1, 0), Vector3.back, new Vector2(0, 1), Color.white);
            b.AddVertex(new Vector3(1, 1, 0), Vector3.back, new Vector2(1, 1), Color.white);
            b.AddTriangle(0, 2, 1);
            b.AddTriangle(1, 2, 3);
            var m = b.ToMesh("UnitQuad");
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 1e4f);
            return m;
        }

        public static Mesh Disc(string name, float radius, int segments, Color col)
        {
            var b = new MeshBuilder();
            int c = b.AddVertex(Vector3.zero, Vector3.up, new Vector2(0.5f, 0.5f), col);
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * MathUtil.TwoPi;
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                b.AddVertex(d * radius, Vector3.up, new Vector2(0.5f + d.x * 0.5f, 0.5f + d.z * 0.5f), col);
            }
            for (int i = 0; i < segments; i++)
                b.AddTriangle(c, c + 2 + i, c + 1 + i);
            return b.ToMesh(name);
        }

        public static Mesh Sphere(string name, float radius, int seg, int rings, bool inward = false)
        {
            return Parametric(name, (u, v) =>
            {
                float th = v * Mathf.PI, ph = u * MathUtil.TwoPi;
                return new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph)) * radius;
            }, seg, rings, true, inward);
        }

        /// <summary>Rounded box centred at origin.</summary>
        public static void AddRoundedBox(MeshBuilder b, Vector3 center, Vector3 size, float round, Quaternion rot, Color col, int seg = 3)
        {
            // Superellipsoid-ish: a sphere grid pushed out to the box with rounded edges.
            int nu = 4 * (seg + 1) * 2, nv = 2 * (seg + 1) * 2;
            Vector3 half = size * 0.5f - Vector3.one * round;
            half = Vector3.Max(half, Vector3.zero);
            int start = b.VertexCount;
            for (int j = 0; j <= nv; j++)
            {
                float v = j / (float)nv;
                float th = v * Mathf.PI;
                for (int i = 0; i <= nu; i++)
                {
                    float u = i / (float)nu;
                    float ph = u * MathUtil.TwoPi;
                    var d = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                    var core = new Vector3(Mathf.Sign(d.x) * half.x, Mathf.Sign(d.y) * half.y, Mathf.Sign(d.z) * half.z);
                    // Snap direction to faces for flatter sides.
                    var p = core + d * round;
                    b.AddVertex(center + rot * p, rot * d, new Vector2(u, v), col);
                }
            }
            int cols = nu + 1;
            for (int j = 0; j < nv; j++)
            for (int i = 0; i < nu; i++)
            {
                int a = start + j * cols + i, bb = a + 1, c = a + cols, d = c + 1;
                b.AddTriangle(a, bb, c);
                b.AddTriangle(bb, d, c);
            }
        }

        /// <summary>Flat-shaded box (8 corners, 24 vertices).</summary>
        public static void AddBox(MeshBuilder b, Vector3 center, Vector3 size, Quaternion rot, Color col)
        {
            Vector3 h = size * 0.5f;
            Vector3[] n = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            foreach (var face in n)
            {
                Vector3 a = face;
                Vector3 t = Mathf.Abs(a.y) > 0.5f ? Vector3.right : Vector3.up;
                Vector3 bt = Vector3.Cross(a, t);
                t = Vector3.Cross(bt, a);
                int s = b.VertexCount;
                for (int k = 0; k < 4; k++)
                {
                    float x = (k & 1) == 0 ? -1 : 1, y = (k & 2) == 0 ? -1 : 1;
                    var p = Vector3.Scale(a + t * x + bt * y, h);
                    b.AddVertex(center + rot * p, rot * a, new Vector2((x + 1) * 0.5f, (y + 1) * 0.5f), col);
                }
                b.AddTriangle(s, s + 1, s + 2);
                b.AddTriangle(s + 1, s + 3, s + 2);
            }
        }
    }

    /// <summary>Simple growable mesh accumulator.</summary>
    public sealed class MeshBuilder
    {
        public readonly List<Vector3> Positions = new List<Vector3>();
        public readonly List<Vector3> Normals = new List<Vector3>();
        public readonly List<Vector2> UVs = new List<Vector2>();
        public readonly List<Vector2> UV2 = new List<Vector2>();
        public readonly List<Color> Colors = new List<Color>();
        readonly List<List<int>> m_Submeshes = new List<List<int>> { new List<int>() };
        int m_Sub;

        public int VertexCount => Positions.Count;

        public void SetSubmesh(int index)
        {
            while (m_Submeshes.Count <= index) m_Submeshes.Add(new List<int>());
            m_Sub = index;
        }

        public int AddVertex(Vector3 p, Vector3 n, Vector2 uv, Color c, Vector2 uv2 = default)
        {
            Positions.Add(p);
            Normals.Add(n);
            UVs.Add(uv);
            UV2.Add(uv2);
            Colors.Add(c);
            return Positions.Count - 1;
        }

        public void AddTriangle(int a, int b, int c)
        {
            var l = m_Submeshes[m_Sub];
            l.Add(a); l.Add(b); l.Add(c);
        }

        public void Append(Mesh mesh, Matrix4x4 m, Color tint)
        {
            int start = VertexCount;
            var v = mesh.vertices; var n = mesh.normals; var uv = mesh.uv; var c = mesh.colors;
            var nm = m.inverse.transpose;
            for (int i = 0; i < v.Length; i++)
            {
                var col = c.Length == v.Length ? c[i] * tint : tint;
                AddVertex(m.MultiplyPoint3x4(v[i]), nm.MultiplyVector(n.Length == v.Length ? n[i] : Vector3.up).normalized,
                    uv.Length == v.Length ? uv[i] : Vector2.zero, col);
            }
            var t = mesh.triangles;
            bool mirrored = m.determinant < 0f;
            for (int i = 0; i < t.Length; i += 3)
            {
                if (mirrored) AddTriangle(start + t[i], start + t[i + 2], start + t[i + 1]);
                else AddTriangle(start + t[i], start + t[i + 1], start + t[i + 2]);
            }
        }

        public Mesh ToMesh(string name, bool tangents = false)
        {
            var mesh = new Mesh { name = name };
            if (Positions.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(Positions);
            mesh.SetNormals(Normals);
            mesh.SetUVs(0, UVs);
            mesh.SetUVs(1, UV2);
            mesh.SetColors(Colors);
            mesh.subMeshCount = m_Submeshes.Count;
            for (int i = 0; i < m_Submeshes.Count; i++)
                mesh.SetTriangles(m_Submeshes[i], i);
            if (tangents) mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
