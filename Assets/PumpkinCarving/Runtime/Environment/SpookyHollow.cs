using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PumpkinCarving
{
    /// <summary>
    /// The fully immersive environment: a moonlit pumpkin patch in a misty hollow with dead trees,
    /// a crooked graveyard, a picket fence, glowing jack-o'-lanterns, fireflies and a haunted
    /// house on the hill. Entirely procedural; static geometry is merged per material.
    /// </summary>
    public sealed class SpookyHollow : MonoBehaviour
    {
        public Transform SkyDome { get; private set; }
        readonly List<Pumpkin> m_PatchLanterns = new List<Pumpkin>();
        readonly List<Renderer> m_Windows = new List<Renderer>();
        Transform m_Owl;
        Renderer[] m_OwlEyes;
        float m_NextHoot = 6f, m_NextBlink = 2f;
        Material m_WindowMat;
        Vector3 m_LanternPos;
        System.Random m_Rng;

        float R(float a, float b) => a + (float)m_Rng.NextDouble() * (b - a);

        public static SpookyHollow Build(Transform parent, Vector3 clearCenter)
        {
            var go = new GameObject("SpookyHollow");
            go.transform.SetParent(parent, false);
            var h = go.AddComponent<SpookyHollow>();
            h.Generate(clearCenter);
            return h;
        }

        static Material Env(string name, Color c, int pattern, float rough = 0.85f, float scale = 1f)
        {
            var m = PumpkinAssets.NewMaterial("PumpkinCarving/EnvLit", name);
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Pattern", pattern);
            m.SetFloat("_PatternScale", scale);
            m.SetFloat("_Rough", rough);
            m.SetFloat("_RevealAffected", 1f);
            return m;
        }

        GameObject AddMesh(string name, Mesh mesh, Material mat, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            mr.lightProbeUsage = LightProbeUsage.Off;
            return go;
        }

        public static float GroundHeight(float x, float z)
        {
            float r = Mathf.Sqrt(x * x + z * z);
            float flat = MathUtil.Smooth01((r - 3.5f) / 14f);
            float n = MathUtil.Fbm(x * 0.06f, z * 0.06f, 4, 17) * 2.2f + MathUtil.Fbm(x * 0.2f, z * 0.2f, 3, 5) * 0.35f;
            float rim = MathUtil.Smooth01((r - 28f) / 30f) * 10f;
            // A hill for the haunted house to the north-west.
            float hx = x + 34f, hz = z - 40f;
            float hill = Mathf.Exp(-(hx * hx + hz * hz) / 260f) * 9f;
            return flat * (n + rim) + hill * MathUtil.Smooth01((r - 10f) / 20f);
        }

        void Generate(Vector3 clearCenter)
        {
            m_Rng = new System.Random(1031);
            BuildSky();
            BuildGround();
            BuildTrees();
            BuildGraveyard();
            BuildFence();
            BuildHouse();
            BuildPatch(clearCenter);
            BuildLanternPost();
            BuildParticles();
        }

        // ---- Sky ---------------------------------------------------------------------------------------

        void BuildSky()
        {
            var mat = PumpkinAssets.NewMaterial("PumpkinCarving/NightSky", "NightSky");
            var go = AddMesh("SkyDome", ProcMesh.Sphere("SkyDome", 1f, 64, 32), mat, false);
            go.transform.localScale = Vector3.one * 400f;
            SkyDome = go.transform;
            var mf = go.GetComponent<MeshFilter>().sharedMesh;
            mf.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
        }

        // ---- Ground ------------------------------------------------------------------------------------

        void BuildGround()
        {
            var mat = Env("Ground", Color.white, 4, 0.95f, 1f);
            const int rings = 60, segs = 120;
            var mesh = ProcMesh.Parametric("Ground", (u, v) =>
            {
                float r = Mathf.Lerp(0f, 95f, v * v);
                float a = u * MathUtil.TwoPi;
                float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
                return new Vector3(x, GroundHeight(x, z), z);
            }, segs, rings, true, false, (u, v) => new Color(1f, 1f, 1f, 1f));
            var go = AddMesh("Ground", mesh, mat, false);
            go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            var col = go.AddComponent<MeshCollider>();
            col.sharedMesh = mesh;
            go.layer = 2;
        }

        // ---- Trees ---------------------------------------------------------------------------------------

        void BuildTrees()
        {
            var bark = Env("Bark", new Color(0.13f, 0.10f, 0.09f), 3, 0.95f, 1.2f);
            var b = new MeshBuilder();
            // One huge gnarled tree framing the scene, and a ring of smaller ones.
            Tree(b, new Vector3(-3.4f, 0, 4.2f), 6.5f, 0.32f, 5, 3);
            Tree(b, new Vector3(4.6f, 0, 6.5f), 4.2f, 0.18f, 4, 5);
            for (int i = 0; i < 14; i++)
            {
                float a = R(0, MathUtil.TwoPi);
                float r = R(10f, 34f);
                var p = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                p.y = GroundHeight(p.x, p.z) - 0.2f;
                Tree(b, p, R(3.5f, 7.5f), R(0.12f, 0.28f), 4, 100 + i);
            }
            AddMesh("DeadTrees", b.ToMesh("DeadTrees"), bark);
            // Owl perched on the big tree.
            BuildOwl(new Vector3(-2.6f, 4.15f, 3.7f));
        }

        void Tree(MeshBuilder b, Vector3 root, float height, float radius, int depth, int seed)
        {
            var rng = new System.Random(seed);
            float Rr(float a, float c) => a + (float)rng.NextDouble() * (c - a);
            void Branch(Vector3 start, Vector3 dir, float len, float rad, int level)
            {
                var path = new List<Vector3>();
                var radii = new List<float>();
                int steps = Mathf.Max(3, (int)(len * 4f));
                var p = start;
                var d = dir;
                for (int i = 0; i <= steps; i++)
                {
                    path.Add(p);
                    radii.Add(Mathf.Lerp(rad, rad * 0.55f, i / (float)steps));
                    d = (d + new Vector3(Rr(-0.25f, 0.25f), Rr(-0.08f, 0.15f), Rr(-0.25f, 0.25f)) * 0.5f).normalized;
                    p += d * (len / steps);
                }
                ProcMesh.AddTube(b, path, radii, level >= depth - 1 ? 5 : 8, Color.white);
                if (level >= depth || rad < 0.015f) return;
                int kids = level == 0 ? 3 : 2 + (rng.NextDouble() < 0.4 ? 1 : 0);
                for (int k = 0; k < kids; k++)
                {
                    var side = Quaternion.AngleAxis(Rr(0, 360), Vector3.up) * Vector3.right;
                    var nd = (d + side * Rr(0.5f, 1.1f) + Vector3.up * Rr(-0.1f, 0.3f)).normalized;
                    var from = path[Mathf.Clamp((int)(path.Count * Rr(0.55f, 0.95f)), 1, path.Count - 1)];
                    Branch(from, nd, len * Rr(0.5f, 0.75f), rad * 0.55f, level + 1);
                }
            }
            // Root flare.
            for (int i = 0; i < 5; i++)
            {
                float a = i / 5f * MathUtil.TwoPi + Rr(-0.3f, 0.3f);
                var dir = new Vector3(Mathf.Cos(a), -0.35f, Mathf.Sin(a)).normalized;
                ProcMesh.AddTube(b, new[] { root + Vector3.up * 0.3f, root + dir * radius * 3f + Vector3.up * 0.05f, root + dir * radius * 5f - Vector3.up * 0.1f },
                    new[] { radius * 0.6f, radius * 0.35f, radius * 0.1f }, 6, Color.white);
            }
            Branch(root, (Vector3.up + new Vector3(Rr(-0.15f, 0.15f), 0, Rr(-0.15f, 0.15f))).normalized, height * 0.45f, radius, 0);
        }

        void BuildOwl(Vector3 pos)
        {
            var feathers = Env("Owl", new Color(0.22f, 0.17f, 0.13f), 8, 0.95f, 2f);
            var b = new MeshBuilder();
            b.Append(ProcMesh.Sphere("OwlBody", 1f, 16, 10), Matrix4x4.TRS(pos, Quaternion.identity, new Vector3(0.13f, 0.17f, 0.12f)), Color.white);
            b.Append(ProcMesh.Sphere("OwlHead", 1f, 16, 10), Matrix4x4.TRS(pos + Vector3.up * 0.17f, Quaternion.identity, new Vector3(0.11f, 0.09f, 0.1f)), Color.white);
            foreach (var s in new[] { -1f, 1f })
                ProcMesh.AddTube(b, new[] { pos + new Vector3(s * 0.06f, 0.22f, 0), pos + new Vector3(s * 0.085f, 0.3f, 0.01f) }, new[] { 0.025f, 0.003f }, 5, Color.white);
            var owl = AddMesh("Owl", b.ToMesh("Owl"), feathers);
            m_Owl = owl.transform;
            m_OwlEyes = new Renderer[2];
            var quad = ProcMesh.Quad("EyeQuad", 1f, 1f);
            for (int i = 0; i < 2; i++)
            {
                var eye = new GameObject("OwlEye");
                eye.transform.SetParent(transform, false);
                eye.transform.position = pos + new Vector3(i == 0 ? -0.04f : 0.04f, 0.18f, -0.095f);
                eye.AddComponent<MeshFilter>().sharedMesh = quad;
                var mat = PumpkinAssets.NewMaterial("PumpkinCarving/Glow", "OwlEye");
                mat.SetColor("_Color", new Color(1f, 0.8f, 0.2f, 1f));
                mat.SetFloat("_Size", 0.05f);
                mat.SetFloat("_Falloff", 10f);
                mat.SetFloat("_Core", 1.5f);
                mat.SetFloat("_RevealAffected", 1f);
                var mr = eye.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                m_OwlEyes[i] = mr;
            }
        }

        // ---- Graveyard ---------------------------------------------------------------------------------

        void BuildGraveyard()
        {
            var stone = Env("Gravestone", new Color(0.42f, 0.42f, 0.45f), 2, 0.9f, 1f);
            var b = new MeshBuilder();
            var spots = new[]
            {
                new Vector3(3.2f, 0, 2.6f), new Vector3(4.1f, 0, 3.4f), new Vector3(2.4f, 0, 3.9f), new Vector3(5.0f, 0, 2.2f),
                new Vector3(3.5f, 0, 4.9f), new Vector3(-4.6f, 0, -2.5f), new Vector3(-5.2f, 0, -1.2f), new Vector3(-3.9f, 0, -3.6f),
                new Vector3(5.6f, 0, 4.4f), new Vector3(2.8f, 0, 5.8f),
            };
            for (int i = 0; i < spots.Length; i++)
            {
                var p = spots[i];
                p.y = GroundHeight(p.x, p.z) - 0.05f;
                var face = Quaternion.LookRotation(new Vector3(-p.x, 0, -p.z).normalized) * Quaternion.Euler(R(-9, 9), R(-20, 20), R(-8, 8));
                int kind = i % 3;
                if (kind == 2)
                {
                    // Cross
                    ProcMesh.AddBox(b, p + face * new Vector3(0, 0.45f, 0), new Vector3(0.1f, 0.9f, 0.1f), face, Color.white);
                    ProcMesh.AddBox(b, p + face * new Vector3(0, 0.62f, 0), new Vector3(0.45f, 0.1f, 0.1f), face, Color.white);
                }
                else
                {
                    float w = R(0.38f, 0.55f), h = R(0.55f, 0.85f);
                    b.Append(Tombstone(w, h, 0.12f), Matrix4x4.TRS(p, face, Vector3.one), Color.white);
                }
            }
            AddMesh("Graveyard", b.ToMesh("Graveyard"), stone);
        }

        static Mesh Tombstone(float w, float h, float depth)
        {
            var outline = new List<Vector2>
            {
                new Vector2(-w / 2f, 0f), new Vector2(w / 2f, 0f), new Vector2(w / 2f, h - w / 2f),
            };
            for (int i = 1; i < 12; i++)
            {
                float a = i / 12f * Mathf.PI;
                outline.Add(new Vector2(Mathf.Cos(a) * w / 2f, h - w / 2f + Mathf.Sin(a) * w / 2f));
            }
            outline.Add(new Vector2(-w / 2f, h - w / 2f));
            return Extrude(outline, depth);
        }

        /// <summary>Extrudes a convex polygon (XY) along Z, centred on z = 0.</summary>
        public static Mesh Extrude(IList<Vector2> poly, float depth)
        {
            var b = new MeshBuilder();
            int n = poly.Count;
            for (int side = 0; side < 2; side++)
            {
                float z = side == 0 ? -depth / 2f : depth / 2f;
                var nrm = side == 0 ? Vector3.back : Vector3.forward;
                int start = b.VertexCount;
                foreach (var p in poly) b.AddVertex(new Vector3(p.x, p.y, z), nrm, p, Color.white);
                for (int i = 1; i < n - 1; i++)
                {
                    if (side == 0) b.AddTriangle(start, start + i + 1, start + i);
                    else b.AddTriangle(start, start + i, start + i + 1);
                }
            }
            for (int i = 0; i < n; i++)
            {
                var a = poly[i];
                var c = poly[(i + 1) % n];
                var e = (c - a).normalized;
                var nrm = new Vector3(e.y, -e.x, 0f);
                int s = b.VertexCount;
                b.AddVertex(new Vector3(a.x, a.y, -depth / 2f), nrm, Vector2.zero, Color.white);
                b.AddVertex(new Vector3(c.x, c.y, -depth / 2f), nrm, Vector2.zero, Color.white);
                b.AddVertex(new Vector3(c.x, c.y, depth / 2f), nrm, Vector2.zero, Color.white);
                b.AddVertex(new Vector3(a.x, a.y, depth / 2f), nrm, Vector2.zero, Color.white);
                var fn = Vector3.Cross(b.Positions[s + 1] - b.Positions[s], b.Positions[s + 2] - b.Positions[s]);
                if (Vector3.Dot(fn, nrm) >= 0f) { b.AddTriangle(s, s + 1, s + 2); b.AddTriangle(s, s + 2, s + 3); }
                else { b.AddTriangle(s, s + 2, s + 1); b.AddTriangle(s, s + 3, s + 2); }
            }
            return b.ToMesh("Extrusion");
        }

        // ---- Fence ---------------------------------------------------------------------------------------

        void BuildFence()
        {
            var wood = Env("FenceWood", new Color(0.30f, 0.25f, 0.21f), 1, 0.9f, 3f);
            var b = new MeshBuilder();
            float radius = 7.5f;
            int posts = 22;
            for (int i = 0; i < posts; i++)
            {
                if (i % 7 == 3) continue; // broken gaps
                float a0 = Mathf.Lerp(0.25f * Mathf.PI, 1.05f * Mathf.PI, i / (float)posts) + 0.3f;
                float a1 = Mathf.Lerp(0.25f * Mathf.PI, 1.05f * Mathf.PI, (i + 1) / (float)posts) + 0.3f;
                var p0 = new Vector3(Mathf.Cos(a0) * radius, 0, Mathf.Sin(a0) * radius);
                var p1 = new Vector3(Mathf.Cos(a1) * radius, 0, Mathf.Sin(a1) * radius);
                p0.y = GroundHeight(p0.x, p0.z);
                p1.y = GroundHeight(p1.x, p1.z);
                var tilt = Quaternion.Euler(R(-6, 6), R(0, 360), R(-6, 6));
                ProcMesh.AddBox(b, p0 + Vector3.up * 0.5f, new Vector3(0.09f, 1.0f, 0.09f), tilt, Color.white);
                if (i % 7 == 2) continue;
                var mid = (p0 + p1) * 0.5f;
                var dir = p1 - p0;
                var rot = Quaternion.LookRotation(dir.normalized) * Quaternion.Euler(R(-3, 3), 0, R(-2, 2));
                ProcMesh.AddBox(b, mid + Vector3.up * 0.75f, new Vector3(0.05f, 0.08f, dir.magnitude + 0.08f), rot, Color.white);
                ProcMesh.AddBox(b, mid + Vector3.up * 0.32f, new Vector3(0.05f, 0.08f, dir.magnitude + 0.08f), rot * Quaternion.Euler(R(-4, 4), 0, 0), Color.white);
                // Pickets
                for (int k = 1; k < 4; k++)
                {
                    var pk = Vector3.Lerp(p0, p1, k / 4f);
                    pk.y = Mathf.Lerp(p0.y, p1.y, k / 4f);
                    float ph = R(0.85f, 1.05f);
                    var prot = Quaternion.LookRotation(dir.normalized) * Quaternion.Euler(R(-5, 5), 0, R(-5, 5));
                    ProcMesh.AddBox(b, pk + Vector3.up * ph * 0.5f, new Vector3(0.08f, ph, 0.025f), prot * Quaternion.Euler(0, 90, 0), Color.white);
                }
            }
            AddMesh("Fence", b.ToMesh("Fence"), wood);
        }

        // ---- Haunted house -------------------------------------------------------------------------------

        void BuildHouse()
        {
            var basePos = new Vector3(-34f, 0, 40f);
            basePos.y = GroundHeight(basePos.x, basePos.z) - 0.5f;
            var rot = Quaternion.LookRotation(new Vector3(34f, 0, -40f).normalized);
            var wall = Env("HouseWall", new Color(0.10f, 0.09f, 0.11f), 1, 0.95f, 0.3f);
            var b = new MeshBuilder();
            Matrix4x4 M(Vector3 p, Quaternion r, Vector3 s) => Matrix4x4.TRS(basePos + rot * p, rot * r, s);
            var cube = new MeshBuilder();
            ProcMesh.AddBox(cube, Vector3.zero, Vector3.one, Quaternion.identity, Color.white);
            var cubeMesh = cube.ToMesh("Cube");
            var prism = Extrude(new List<Vector2> { new Vector2(-0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 0.5f) }, 1f);
            b.Append(cubeMesh, M(new Vector3(0, 3f, 0), Quaternion.identity, new Vector3(10f, 6f, 7f)), Color.white);
            b.Append(prism, M(new Vector3(0, 6f, 0), Quaternion.Euler(0, 90, 0), new Vector3(7.6f, 7f, 10.6f)), Color.white);
            b.Append(cubeMesh, M(new Vector3(4.5f, 5f, 2f), Quaternion.identity, new Vector3(3f, 10f, 3f)), Color.white);
            b.Append(ProcMesh.Lathe("Spire", t => new Vector2(Mathf.Lerp(2.4f, 0f, t), t * 5f), 8, 2), M(new Vector3(4.5f, 10f, 2f), Quaternion.Euler(0, 22, 0), Vector3.one), Color.white);
            b.Append(cubeMesh, M(new Vector3(-3f, 8.5f, 1f), Quaternion.Euler(0, 0, 4), new Vector3(1f, 3f, 1f)), Color.white);
            AddMesh("HauntedHouse", b.ToMesh("House"), wall, false);

            m_WindowMat = PumpkinAssets.NewMaterial("PumpkinCarving/Unlit", "HouseWindow");
            m_WindowMat.SetColor("_Color", new Color(1f, 0.6f, 0.15f, 1f));
            m_WindowMat.SetFloat("_Src", (float)BlendMode.One);
            m_WindowMat.SetFloat("_Dst", (float)BlendMode.Zero);
            m_WindowMat.SetFloat("_SrcA", (float)BlendMode.One);
            m_WindowMat.SetFloat("_DstA", (float)BlendMode.Zero);
            m_WindowMat.SetFloat("_ZWrite", 1f);
            m_WindowMat.renderQueue = 2450;
            var quad = ProcMesh.Quad("Window", 1f, 1f);
            var wins = new[] { new Vector3(-2.5f, 2.3f), new Vector3(0f, 2.3f), new Vector3(2.5f, 4.4f), new Vector3(-2.5f, 4.4f), new Vector3(4.5f, 7.5f) };
            foreach (var w in wins)
            {
                bool tower = w.x > 4f;
                var go = new GameObject("Window");
                go.transform.SetParent(transform, false);
                go.transform.SetPositionAndRotation(basePos + rot * new Vector3(w.x, w.y, tower ? 2f - 1.52f : -3.52f), rot);
                go.transform.localScale = new Vector3(1.0f, 1.4f, 1f);
                go.AddComponent<MeshFilter>().sharedMesh = quad;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = new Material(m_WindowMat);
                m_Windows.Add(mr);
            }
        }

        // ---- Pumpkin patch ----------------------------------------------------------------------------------

        void BuildPatch(Vector3 clearCenter)
        {
            var presets = new[] { "classic", "fright", "skull", "ghost", "bats" };
            var masks = new List<RenderTexture>();
            foreach (var id in presets)
            {
                // Bake a preset carving once and share its mask between patch lanterns.
                var temp = new PumpkinShape(PumpkinParams.Hero(3));
                var canvas = new CarveCanvas(temp, PumpkinAssets.FindShader("Hidden/PumpkinCarving/CarveBrush"));
                StencilCarver.ApplyInstant(canvas, StencilLibrary.Get(id), new Vector2(0.75f, 0.52f));
                canvas.Flush();
                masks.Add(canvas.Mask);
                m_Canvases.Add(canvas);
            }

            var vines = new MeshBuilder();
            var leaves = new MeshBuilder();
            var placed = new List<Vector3>();
            int lit = 0;
            for (int i = 0; i < 26; i++)
            {
                Vector3 p = default;
                for (int tries = 0; tries < 20; tries++)
                {
                    float a = R(0, MathUtil.TwoPi);
                    float r = R(2.0f, 9.5f);
                    p = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                    if ((new Vector2(p.x, p.z) - new Vector2(clearCenter.x, clearCenter.z)).magnitude < 2.0f) continue;
                    bool clash = false;
                    foreach (var q in placed) if ((q - p).sqrMagnitude < 0.8f) clash = true;
                    if (!clash) break;
                }
                placed.Add(p);
                float size = R(0.08f, 0.2f);
                bool lantern = lit < 7 && size > 0.11f && i % 2 == 0;
                var prm = PumpkinParams.Variety(200 + i, size);
                var pk = Pumpkin.Create("PatchPumpkin", prm, false, lantern ? 1 : 0, transform);
                pk.RevealAffected = true;
                p.y = GroundHeight(p.x, p.z) + pk.BottomOffset - 0.01f;
                pk.transform.position = p;
                // Lanterns face the middle of the hollow.
                var toCenter = new Vector3(-p.x, 0, -p.z);
                pk.transform.rotation = Quaternion.LookRotation(-toCenter.normalized) * Quaternion.Euler(0, R(-25, 25), R(-6, 6));
                if (lantern)
                {
                    pk.StaticMask = masks[lit % masks.Count];
                    pk.Candle.SetLit(true, true);
                    pk.Candle.SetStyle(lit % 5 == 3 ? FlameStyle.Ghostly : FlameStyle.Classic);
                    m_PatchLanterns.Add(pk);
                    lit++;
                }
                else
                {
                    pk.Candle.gameObject.SetActive(false);
                }
                // Curly vine from the stem towards the next pumpkin.
                var stemTop = p + Vector3.up * size * 0.7f;
                var path = new List<Vector3>();
                var radii = new List<float>();
                float ang = R(0, MathUtil.TwoPi);
                var cur = stemTop;
                for (int k = 0; k < 14; k++)
                {
                    path.Add(cur);
                    radii.Add(0.006f);
                    ang += R(-0.6f, 0.6f);
                    cur += new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)) * 0.12f;
                    cur.y = GroundHeight(cur.x, cur.z) + 0.01f;
                    if (k % 3 == 1) AddLeaf(leaves, cur, R(0.08f, 0.15f), R(0, 360));
                }
                ProcMesh.AddTube(vines, path, radii, 5, Color.white);
            }
            var vineMat = Env("Vine", new Color(0.12f, 0.16f, 0.06f), 7, 0.8f, 1f);
            AddMesh("Vines", vines.ToMesh("Vines"), vineMat, false);
            var leafMat = Env("Leaves", new Color(0.12f, 0.20f, 0.06f), 7, 0.75f, 1f);
            leafMat.SetFloat("_Cull", 0f);
            leafMat.SetFloat("_Translucency", 0.6f);
            AddMesh("Leaves", leaves.ToMesh("Leaves"), leafMat, false);
        }

        readonly List<CarveCanvas> m_Canvases = new List<CarveCanvas>();

        void AddLeaf(MeshBuilder b, Vector3 pos, float size, float yaw)
        {
            var rot = Quaternion.Euler(R(-15, 15), yaw, R(-15, 15));
            int c = b.AddVertex(pos + Vector3.up * 0.01f, rot * Vector3.up, new Vector2(0.5f, 0.5f), Color.white);
            int n = 14;
            for (int i = 0; i <= n; i++)
            {
                float a = i / (float)n * MathUtil.TwoPi;
                float lobe = 0.75f + 0.25f * Mathf.Abs(Mathf.Sin(a * 2.5f));
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * size * lobe;
                d.y = -0.02f * (d.magnitude / size);
                b.AddVertex(pos + rot * d + Vector3.up * 0.01f, rot * Vector3.up, new Vector2(i / (float)n, 1f), Color.white);
            }
            for (int i = 0; i < n; i++) b.AddTriangle(c, c + 2 + i, c + 1 + i);
        }

        // ---- Lantern post --------------------------------------------------------------------------------

        void BuildLanternPost()
        {
            var wood = Env("PostWood", new Color(0.25f, 0.18f, 0.12f), 3, 0.9f, 2f);
            var iron = Env("Iron", new Color(0.1f, 0.1f, 0.11f), 6, 0.5f, 1f);
            var basePos = new Vector3(1.6f, 0, 2.2f);
            var b = new MeshBuilder();
            ProcMesh.AddTube(b, new[] { basePos, basePos + new Vector3(0.05f, 1.2f, 0), basePos + new Vector3(0.0f, 2.3f, 0.02f) }, new[] { 0.06f, 0.05f, 0.045f }, 8, Color.white);
            ProcMesh.AddTube(b, new[] { basePos + new Vector3(0, 2.15f, 0), basePos + new Vector3(-0.55f, 2.2f, -0.05f) }, new[] { 0.03f, 0.025f }, 6, Color.white);
            AddMesh("LanternPost", b.ToMesh("Post"), wood);
            m_LanternPos = basePos + new Vector3(-0.5f, 1.88f, -0.05f);
            var lb = new MeshBuilder();
            ProcMesh.AddBox(lb, m_LanternPos + Vector3.up * 0.13f, new Vector3(0.16f, 0.02f, 0.16f), Quaternion.identity, Color.white);
            ProcMesh.AddBox(lb, m_LanternPos - Vector3.up * 0.13f, new Vector3(0.16f, 0.02f, 0.16f), Quaternion.identity, Color.white);
            foreach (var c in new[] { new Vector3(-1, 0, -1), new Vector3(1, 0, -1), new Vector3(1, 0, 1), new Vector3(-1, 0, 1) })
                ProcMesh.AddBox(lb, m_LanternPos + c * 0.07f, new Vector3(0.012f, 0.26f, 0.012f), Quaternion.identity, Color.white);
            ProcMesh.AddTube(lb, new[] { m_LanternPos + Vector3.up * 0.14f, m_LanternPos + Vector3.up * 0.3f }, new[] { 0.004f, 0.004f }, 4, Color.white);
            AddMesh("Lantern", lb.ToMesh("Lantern"), iron, false);
            var glow = new GameObject("LanternGlow");
            glow.transform.SetParent(transform, false);
            glow.transform.position = m_LanternPos;
            glow.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Quad("LanternGlow", 1f, 1f);
            var gm = PumpkinAssets.NewMaterial("PumpkinCarving/Glow", "LanternGlow");
            gm.SetColor("_Color", new Color(1f, 0.6f, 0.2f, 0.9f));
            gm.SetFloat("_Size", 0.55f);
            gm.SetFloat("_Falloff", 4f);
            gm.SetFloat("_Core", 2.5f);
            gm.SetFloat("_RevealAffected", 1f);
            glow.AddComponent<MeshRenderer>().sharedMaterial = gm;
        }

        // ---- Particles -------------------------------------------------------------------------------------

        void BuildParticles()
        {
            // Fireflies / will-o'-wisps.
            var ff = new GameObject("Fireflies");
            ff.transform.SetParent(transform, false);
            ff.transform.localPosition = new Vector3(0, 1.0f, 0);
            var ps = ff.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 9f);
            main.startSpeed = 0.05f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.07f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.8f, 1f, 0.35f), new Color(1f, 0.85f, 0.3f));
            main.maxParticles = 120;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission;
            em.rateOverTime = 12f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(18f, 1.6f, 18f);
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.4f;
            noise.frequency = 0.3f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.2f), new GradientAlphaKey(0.2f, 0.5f), new GradientAlphaKey(1, 0.7f), new GradientAlphaKey(0, 1) });
            col.color = g;
            var r = ff.GetComponent<ParticleSystemRenderer>();
            var m = PumpkinAssets.NewMaterial("PumpkinCarving/Particle", "Firefly");
            m.SetFloat("_Mode", 0);
            m.SetFloat("_Src", (float)BlendMode.One); m.SetFloat("_Dst", (float)BlendMode.One);
            m.SetFloat("_SrcA", (float)BlendMode.Zero); m.SetFloat("_DstA", (float)BlendMode.One);
            m.SetFloat("_Softness", 4f);
            m.SetFloat("_Intensity", 1.6f);
            m.SetFloat("_RevealAffected", 1f);
            r.sharedMaterial = m;
            ps.Play();

            // Low-lying mist banks.
            var mist = new GameObject("GroundMist");
            mist.transform.SetParent(transform, false);
            mist.transform.localPosition = new Vector3(0, 0.25f, 0);
            var mps = mist.AddComponent<ParticleSystem>();
            mps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var mm = mps.main;
            mm.loop = true;
            mm.startLifetime = new ParticleSystem.MinMaxCurve(14f, 20f);
            mm.startSpeed = 0.03f;
            mm.startSize = new ParticleSystem.MinMaxCurve(2.5f, 5f);
            mm.startColor = new ParticleSystem.MinMaxGradient(new Color(0.55f, 0.6f, 0.8f, 0.05f), new Color(0.6f, 0.55f, 0.75f, 0.08f));
            mm.maxParticles = 60;
            mm.prewarm = true;
            mm.simulationSpace = ParticleSystemSimulationSpace.World;
            var mem = mps.emission;
            mem.rateOverTime = 3.5f;
            var msh = mps.shape;
            msh.shapeType = ParticleSystemShapeType.Box;
            msh.scale = new Vector3(26f, 0.3f, 26f);
            var mcol = mps.colorOverLifetime;
            mcol.enabled = true;
            var mg = new Gradient();
            mg.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.3f), new GradientAlphaKey(1, 0.7f), new GradientAlphaKey(0, 1) });
            mcol.color = mg;
            var mr = mist.GetComponent<ParticleSystemRenderer>();
            var mmat = PumpkinAssets.NewMaterial("PumpkinCarving/Particle", "Mist");
            mmat.SetFloat("_Mode", 1);
            mmat.SetFloat("_Src", (float)BlendMode.One); mmat.SetFloat("_Dst", (float)BlendMode.OneMinusSrcAlpha);
            mmat.SetFloat("_SrcA", (float)BlendMode.One); mmat.SetFloat("_DstA", (float)BlendMode.OneMinusSrcAlpha);
            mmat.SetFloat("_Softness", 1.5f);
            mmat.SetFloat("_RevealAffected", 1f);
            mr.sharedMaterial = mmat;
            mr.alignment = ParticleSystemRenderSpace.View;
            mps.Play();
        }

        void Update()
        {
            var cam = Camera.main;
            if (SkyDome != null && cam != null) SkyDome.position = cam.transform.position;
            // Flickering windows and lantern glow.
            for (int i = 0; i < m_Windows.Count; i++)
            {
                float f = 0.75f + 0.25f * MathUtil.ValueNoise(Time.time * 2.3f + i * 7f, i);
                if (i == 4) f *= Mathf.PingPong(Time.time * 0.3f, 1f) > 0.85f ? 0.15f : 1f;
                m_Windows[i].sharedMaterial.SetColor("_Color", new Color(1f, 0.58f, 0.16f, 1f) * f);
            }
            var rig = LightingRig.Instance;
            if (rig != null && isActiveAndEnabled)
            {
                rig.AddPointGlow(m_LanternPos, 3.5f, new Color(1f, 0.55f, 0.18f) * (0.9f + 0.1f * Mathf.Sin(Time.time * 9f)));
                for (int i = 0; i < m_PatchLanterns.Count && i < 3; i++)
                    rig.AddPointGlow(m_PatchLanterns[i].FlameWorldPosition, 1.4f, m_PatchLanterns[i].Candle.LightColor * 0.6f * m_PatchLanterns[i].Candle.Intensity);
            }
            // Owl: blink and hoot now and then.
            if (Time.time > m_NextBlink && m_OwlEyes != null)
            {
                bool closed = m_OwlEyes[0].enabled;
                foreach (var e in m_OwlEyes) e.enabled = !closed;
                m_NextBlink = Time.time + (closed ? 0.12f : Random.Range(2f, 5f));
            }
            if (Time.time > m_NextHoot && m_Owl != null)
            {
                AudioDirector.Instance?.Play(Sfx.Owl, m_Owl.position, Random.Range(0.95f, 1.05f), 0.8f);
                m_NextHoot = Time.time + Random.Range(14f, 26f);
            }
        }

        void OnDestroy()
        {
            foreach (var c in m_Canvases) c.Dispose();
        }
    }
}
