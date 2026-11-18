using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PumpkinCarving
{
    /// <summary>
    /// The fully immersive environment: a moonlit pumpkin patch in a misty hollow with dead trees,
    /// a crooked graveyard, a picket fence, glowing jack-o'-lanterns, fireflies and a haunted
    /// house on the hill, silhouetted beside the moon. Entirely procedural; static geometry is
    /// merged per material.
    /// </summary>
    public sealed class SpookyHollow : MonoBehaviour
    {
        /// <summary>Direction to the moon in the sky dome; the moonlight shines from here too.</summary>
        public static readonly Vector3 MoonDirection = new Vector3(-0.4f, 0.42f, 0.8f).normalized;
        /// <summary>Where the haunted house stands (xz), on a levelled shoulder of the hill.</summary>
        public static readonly Vector2 HouseSite = new Vector2(-34f, 40f);

        public Transform SkyDome { get; private set; }
        /// <summary>Middle of the haunted house (world), and the direction its front faces.</summary>
        public Vector3 HouseCenter { get; private set; }
        public Vector3 HouseFront { get; private set; }
        /// <summary>The window where a figure sometimes appears.</summary>
        public Vector3 ApparitionWindow => m_Apparition != null ? m_Apparition.transform.position : HouseCenter;
        /// <summary>The owl's head and the way it faces (for the autopilot's close-ups).</summary>
        public Vector3 OwlPosition => m_OwlHead != null ? m_OwlHead.position : Vector3.zero;
        public Vector3 OwlForward => m_OwlForward;

        readonly List<Pumpkin> m_PatchLanterns = new List<Pumpkin>();
        Vector3 m_ClearCenter;

        /// <summary>A lantern spot in the patch, showing either its own lantern or one of yours.</summary>
        sealed class Slot
        {
            public Pumpkin Original;
            public Pumpkin Yours;
            public string Id;
            public Vector3 Ground;
        }
        readonly List<Slot> m_Slots = new List<Slot>();
        readonly List<(Material mat, float baseLight, float phase)> m_Windows = new List<(Material, float, float)>();
        Transform m_Owl, m_OwlHead;
        Vector3 m_OwlForward = Vector3.back;
        Renderer[] m_OwlEyes;
        float m_NextHoot = 6f, m_NextBlink = 2f, m_NextGlance = 4f, m_OwlYaw, m_OwlYawTarget;
        Vector3 m_LanternPos;
        Vector3 m_SpiderAnchorLocal;
        /// <summary>Where the spider hangs from: the lantern post's arm (world).</summary>
        public Vector3 SpiderAnchor => transform.TransformPoint(m_SpiderAnchorLocal);
        System.Random m_Rng;
        ParticleSystem m_Mist;
        float m_MistDue;
        Renderer m_Apparition;
        Material m_ApparitionMat;
        Texture2D[] m_Figures;
        int m_NextFigure;
        float m_ApparitionAt = -1f, m_NextApparition;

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

        const float k_PadRadius = 10.5f, k_PadBlend = 7f;
        static float s_PadHeight = float.NaN;

        /// <summary>Terrain height, levelled into a flat pad where the haunted house stands.</summary>
        public static float GroundHeight(float x, float z)
        {
            float h = NaturalGround(x, z);
            float dx = x - HouseSite.x, dz = z - HouseSite.y;
            float d2 = dx * dx + dz * dz;
            const float outer = k_PadRadius + k_PadBlend;
            if (d2 < outer * outer)
            {
                if (float.IsNaN(s_PadHeight)) s_PadHeight = NaturalGround(HouseSite.x, HouseSite.y) - 0.3f;
                h = Mathf.Lerp(s_PadHeight, h, MathUtil.Smooth01((Mathf.Sqrt(d2) - k_PadRadius) / k_PadBlend));
            }
            return h;
        }

        static float NaturalGround(float x, float z)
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

        // Baked ground and cloud patterns (see ProceduralBake).
        const float k_GroundExtent = 192f, k_GroundTile = 4f;
        RenderTexture m_GroundMacro, m_GroundDetail, m_Clouds;

        void Generate(Vector3 clearCenter)
        {
            m_Rng = new System.Random(1031);
            m_GroundMacro = ProceduralBake.GroundMacro(k_GroundExtent, 1024);
            m_GroundDetail = ProceduralBake.GroundDetail(k_GroundTile, 512);
            m_Clouds = ProceduralBake.Clouds(1024);
            Shader.SetGlobalTexture("_PC_GroundMacro", m_GroundMacro);
            Shader.SetGlobalTexture("_PC_GroundDetail", m_GroundDetail);
            Shader.SetGlobalVector("_PC_GroundParams", new Vector4(1f / k_GroundExtent, 1f / k_GroundTile, 0f, 0f));
            BuildSky();
            BuildGround();
            BuildTrees();
            BuildGraveyard();
            BuildFence();
            BuildHouse();
            BuildPatch(clearCenter);
            BuildLanternPost();
            BuildParticles(clearCenter);
        }

        // ---- Sky ---------------------------------------------------------------------------------------

        void BuildSky()
        {
            var mat = PumpkinAssets.NewMaterial("PumpkinCarving/NightSky", "NightSky");
            mat.SetVector("_MoonDir", MoonDirection);
            mat.SetTexture("_CloudTex", m_Clouds);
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
            var trunk = Tree(b, new Vector3(-3.4f, 0, 4.2f), 6.5f, 0.32f, 5, 3);
            Tree(b, new Vector3(4.6f, 0, 6.5f), 4.2f, 0.18f, 4, 5);
            for (int i = 0; i < 14; i++)
            {
                float a = R(0, MathUtil.TwoPi);
                float r = R(10f, 34f);
                var p = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                p.y = GroundHeight(p.x, p.z) - 0.2f;
                Tree(b, p, R(3.5f, 7.5f), R(0.12f, 0.28f), 4, 100 + i);
            }
            // A sturdy branch off the big tree's trunk for the owl to perch on.
            var perch = OwlPerch(b, trunk.path, trunk.radii, out var perchAxis);
            AddMesh("DeadTrees", b.ToMesh("DeadTrees"), bark);
            BuildOwl(perch, perchAxis);
        }

        (List<Vector3> path, List<float> radii) Tree(MeshBuilder b, Vector3 root, float height, float radius, int depth, int seed)
        {
            var rng = new System.Random(seed);
            float Rr(float a, float c) => a + (float)rng.NextDouble() * (c - a);
            List<Vector3> trunkPath = null;
            List<float> trunkRadii = null;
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
                if (level == 0) { trunkPath = path; trunkRadii = radii; }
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
            return (trunkPath, trunkRadii);
        }

        /// <summary>
        /// Grows a branch from high on the trunk, reaching sideways (so the owl sits across it facing
        /// the hollow) and levelling out where the owl perches. Returns the perch point on top of the
        /// branch and the branch's direction there.
        /// </summary>
        Vector3 OwlPerch(MeshBuilder b, List<Vector3> trunk, List<float> trunkRadii, out Vector3 axis)
        {
            int i = Mathf.Clamp(Mathf.RoundToInt((trunk.Count - 1) * 0.82f), 1, trunk.Count - 1);
            var start = trunk[i];
            float r0 = trunkRadii[i];
            var toCenter = new Vector3(-start.x, 0f, -start.z).normalized;
            var side = Vector3.Cross(Vector3.up, toCenter);
            axis = (side * 0.94f + toCenter * 0.34f).normalized;
            var up = Vector3.up;
            var path = new List<Vector3>
            {
                start - axis * r0 * 0.5f,
                start + axis * 0.35f + up * 0.14f,
                start + axis * 0.8f + up * 0.24f,
                start + axis * 1.2f + up * 0.25f,
                start + axis * 1.55f + up * 0.22f,
                start + axis * 1.85f + up * 0.3f,
                start + axis * 2.05f + up * 0.48f,
            };
            var radii = new List<float> { r0 * 0.6f, 0.075f, 0.062f, 0.056f, 0.045f, 0.028f, 0.012f };
            ProcMesh.AddTube(b, path, radii, 8, Color.white);
            // A couple of twigs so it reads as part of the tree.
            ProcMesh.AddTube(b, new[] { path[4], path[4] + (up * 0.35f + toCenter * 0.1f - axis * 0.05f), path[4] + up * 0.55f + toCenter * 0.06f },
                new[] { 0.022f, 0.012f, 0.004f }, 5, Color.white);
            ProcMesh.AddTube(b, new[] { path[2], path[2] + (up * 0.2f - toCenter * 0.3f), path[2] + up * 0.42f - toCenter * 0.45f },
                new[] { 0.025f, 0.014f, 0.005f }, 5, Color.white);
            // The owl sits where the branch is level; the perch point is the top of the bark.
            var mid = (path[2] + path[3]) * 0.5f;
            return mid + up * ((radii[2] + radii[3]) * 0.5f - 0.004f);
        }

        const float k_PerchRadius = 0.059f;

        /// <summary>
        /// A great horned owl perched across a branch: body resting on the bark, short feathered legs,
        /// three toes curled over the front of the branch and one behind, black talons. The head is
        /// separate so it can turn now and then.
        /// </summary>
        void BuildOwl(Vector3 perch, Vector3 branchAxis)
        {
            var feathers = Env("Owl", new Color(0.22f, 0.17f, 0.13f), 8, 0.95f, 2f);
            var talon = Env("OwlTalons", new Color(0.05f, 0.045f, 0.04f), 0, 0.35f, 1f);
            talon.SetFloat("_F0", 0.08f);
            var toCenter = new Vector3(-perch.x, 0f, -perch.z).normalized;
            // Face the hollow, across the branch.
            var forward = Vector3.ProjectOnPlane(toCenter, Vector3.ProjectOnPlane(branchAxis, Vector3.up).normalized).normalized;
            if (forward.sqrMagnitude < 0.1f) forward = toCenter;
            m_OwlForward = forward;
            var frame = Matrix4x4.TRS(perch, Quaternion.LookRotation(forward, Vector3.up), Vector3.one);

            // Owl space: origin on top of the bark, +z forward, the branch runs along x, centred at
            // (0, -R, 0).
            var body = new MeshBuilder();
            body.Append(ProcMesh.Sphere("OwlBody", 1f, 18, 12), frame * Matrix4x4.TRS(new Vector3(0f, 0.165f, 0.005f), Quaternion.Euler(-8f, 0, 0), new Vector3(0.118f, 0.165f, 0.108f)), Color.white);
            foreach (float s in new[] { -1f, 1f })
            {
                // Folded wings along the flanks, tips crossing over the tail.
                body.Append(ProcMesh.Sphere("Wing", 1f, 12, 8), frame * Matrix4x4.TRS(new Vector3(s * 0.098f, 0.15f, -0.03f), Quaternion.Euler(-14f, s * 8f, s * 6f), new Vector3(0.04f, 0.14f, 0.095f)), Color.white);
                // Feathered legs down to the branch.
                ProcMesh.AddTube(body, new[] { frame.MultiplyPoint3x4(new Vector3(s * 0.04f, 0.045f, 0.035f)), frame.MultiplyPoint3x4(new Vector3(s * 0.042f, 0.004f, 0.045f)) },
                    new[] { 0.02f, 0.016f }, 6, Color.white);
            }
            // Tail hanging down behind the branch.
            body.Append(ProcMesh.Sphere("Tail", 1f, 10, 6), frame * Matrix4x4.TRS(new Vector3(0f, -0.035f, -0.085f), Quaternion.Euler(28f, 0, 0), new Vector3(0.05f, 0.085f, 0.022f)), Color.white);
            var owl = AddMesh("Owl", body.ToMesh("Owl"), feathers);
            m_Owl = owl.transform;

            // Toes: three wrap over the front of the branch, one behind; each ends in a talon.
            var feet = new MeshBuilder();
            Vector3 OnBranch(float x, float angleDeg, float lift)
            {
                float a = angleDeg * Mathf.Deg2Rad; // 0 = top of the branch, + towards the front
                return new Vector3(x, -k_PerchRadius + Mathf.Cos(a) * (k_PerchRadius + lift), Mathf.Sin(a) * (k_PerchRadius + lift));
            }
            foreach (float s in new[] { -1f, 1f })
            {
                float fx = s * 0.042f;
                for (int t = -1; t <= 1; t++)
                {
                    float x = fx + t * 0.012f;
                    var pts = new[] { OnBranch(fx, 35f, 0.006f), OnBranch(x + t * 0.004f, 60f, 0.006f), OnBranch(x + t * 0.006f, 95f, 0.005f), OnBranch(x + t * 0.007f, 125f, 0.004f) };
                    ProcMesh.AddTube(feet, ToWorld(frame, pts), new[] { 0.0065f, 0.0058f, 0.005f, 0.0035f }, 5, Color.white);
                    var claw = new[] { pts[3], OnBranch(x + t * 0.007f, 148f, 0.001f), OnBranch(x + t * 0.007f, 162f, -0.004f) };
                    ProcMesh.AddTube(feet, ToWorld(frame, claw), new[] { 0.0035f, 0.0025f, 0.0006f }, 4, Color.white);
                }
                var back = new[] { OnBranch(fx, 25f, 0.006f), OnBranch(fx, -20f, 0.006f), OnBranch(fx, -60f, 0.005f), OnBranch(fx, -92f, 0.003f), OnBranch(fx, -112f, -0.003f) };
                ProcMesh.AddTube(feet, ToWorld(frame, back), new[] { 0.006f, 0.0055f, 0.0045f, 0.003f, 0.0006f }, 4, Color.white);
            }
            AddMesh("OwlTalons", feet.ToMesh("OwlTalons"), talon, false);

            // Head on a neck pivot, with ear tufts, beak and glowing eyes.
            var head = new GameObject("OwlHead");
            head.transform.SetParent(transform, false);
            head.transform.SetPositionAndRotation(frame.MultiplyPoint3x4(new Vector3(0f, 0.3f, 0.01f)), Quaternion.LookRotation(forward, Vector3.up));
            m_OwlHead = head.transform;
            var hb = new MeshBuilder();
            hb.Append(ProcMesh.Sphere("OwlHead", 1f, 16, 10), Matrix4x4.TRS(new Vector3(0f, 0.065f, 0f), Quaternion.identity, new Vector3(0.1f, 0.085f, 0.092f)), Color.white);
            foreach (float s in new[] { -1f, 1f })
                ProcMesh.AddTube(hb, new[] { new Vector3(s * 0.055f, 0.125f, -0.005f), new Vector3(s * 0.08f, 0.2f, 0.005f) }, new[] { 0.022f, 0.003f }, 5, Color.white);
            ProcMesh.AddTube(hb, new[] { new Vector3(0f, 0.065f, 0.085f), new Vector3(0f, 0.04f, 0.104f) }, new[] { 0.011f, 0.001f }, 5, Color.white);
            var headGo = new GameObject("OwlHeadMesh");
            headGo.transform.SetParent(head.transform, false);
            headGo.AddComponent<MeshFilter>().sharedMesh = hb.ToMesh("OwlHead");
            var hmr = headGo.AddComponent<MeshRenderer>();
            hmr.sharedMaterial = feathers;
            hmr.lightProbeUsage = LightProbeUsage.Off;

            m_OwlEyes = new Renderer[2];
            var quad = ProcMesh.Quad("EyeQuad", 1f, 1f);
            for (int i = 0; i < 2; i++)
            {
                var eye = new GameObject("OwlEye");
                eye.transform.SetParent(head.transform, false);
                eye.transform.localPosition = new Vector3(i == 0 ? -0.037f : 0.037f, 0.075f, 0.082f);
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

        static Vector3[] ToWorld(Matrix4x4 m, Vector3[] pts)
        {
            var r = new Vector3[pts.Length];
            for (int i = 0; i < pts.Length; i++) r[i] = m.MultiplyPoint3x4(pts[i]);
            return r;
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

        /// <summary>
        /// A gothic manor with a round tower, built from closed solids that overlap where they meet
        /// (no gaps for the sky to show through) and standing on a stone plinth sunk into a levelled
        /// pad, so it sits on the hill rather than floating over it. +z faces the hollow.
        /// </summary>
        void BuildHouse()
        {
            float padY = GroundHeight(HouseSite.x, HouseSite.y);
            var basePos = new Vector3(HouseSite.x, padY, HouseSite.y);
            var front = new Vector3(-HouseSite.x, 0f, -HouseSite.y).normalized;
            var rot = Quaternion.LookRotation(front, Vector3.up);
            HouseFront = front;
            HouseCenter = basePos + Vector3.up * 7f;
            Matrix4x4 M(Vector3 p, Quaternion r, Vector3 sc) => Matrix4x4.TRS(basePos + rot * p, rot * r, sc);

            var stone = Env("HouseStone", new Color(0.3f, 0.29f, 0.33f), 2, 0.95f, 0.35f);
            var slate = Env("HouseSlate", new Color(0.11f, 0.11f, 0.14f), 2, 0.7f, 1.2f);
            var walls = new MeshBuilder();
            var roofs = new MeshBuilder();
            var cubeB = new MeshBuilder();
            ProcMesh.AddBox(cubeB, Vector3.zero, Vector3.one, Quaternion.identity, Color.white);
            var cube = cubeB.ToMesh("Cube");
            // Gable: a closed triangular prism, base on y = 0, apex at y = 0.5, extruded along z.
            var gable = Extrude(new List<Vector2> { new Vector2(-0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 0.5f) }, 1f);

            void Box(MeshBuilder b, Vector3 center, Vector3 size) => b.Append(cube, M(center, Quaternion.identity, size), Color.white);
            // Ridge along x when alongX, else along z. Eaves at y, ridge at y + height.
            void Roof(Vector3 center, float width, float length, float height, bool alongX) =>
                roofs.Append(gable, M(center, Quaternion.Euler(0f, alongX ? 90f : 0f, 0f), new Vector3(width, height * 2f, length)), Color.white);
            void Cylinder(MeshBuilder b, Vector3 center, float radius, float y0, float y1, int segs = 16)
            {
                b.Append(ProcMesh.Lathe("Cyl", t => new Vector2(radius, Mathf.Lerp(y0, y1, t)), segs, 1), M(center, Quaternion.identity, Vector3.one), Color.white);
                b.Append(ProcMesh.Disc("Cap", radius, segs, Color.white), M(center + Vector3.up * y1, Quaternion.identity, Vector3.one), Color.white);
                b.Append(ProcMesh.Disc("Cap", radius, segs, Color.white), M(center + Vector3.up * y0, Quaternion.Euler(180f, 0f, 0f), Vector3.one), Color.white);
            }
            void Spire(Vector3 center, float radius, float y0, float height, int segs = 16)
            {
                roofs.Append(ProcMesh.Lathe("Spire", t => new Vector2(Mathf.Lerp(radius, 0f, t), y0 + t * height), segs, 3), M(center, Quaternion.identity, Vector3.one), Color.white);
                roofs.Append(ProcMesh.Disc("SpireBase", radius, segs, Color.white), M(center + Vector3.up * y0, Quaternion.Euler(180f, 0f, 0f), Vector3.one), Color.white);
                ProcMesh.AddTube(roofs, new[] { basePos + rot * (center + Vector3.up * (y0 + height - 0.4f)), basePos + rot * (center + Vector3.up * (y0 + height + 1.4f)) }, new[] { 0.09f, 0.02f }, 5, Color.white);
            }

            // Plinth: runs two metres into the pad and stands just proud of it.
            Box(walls, new Vector3(0f, -0.7f, 0.6f), new Vector3(12.6f, 2.6f, 10.6f));
            // Main hall, its steep roof bedded 10 cm into the wall tops, with eaves overhanging.
            Box(walls, new Vector3(0f, 3.55f, 0f), new Vector3(11f, 6f, 8f));
            Roof(new Vector3(0f, 6.45f, 0f), 9.4f, 12f, 5.2f, true);
            // Entrance bay in front with a cross gable; its roof runs back into the main roof.
            Box(walls, new Vector3(0f, 4.05f, 4.6f), new Vector3(3.6f, 7f, 1.6f));
            Roof(new Vector3(0f, 7.45f, 3.3f), 4.4f, 4.8f, 2.7f, false);
            Box(walls, new Vector3(0f, 0.05f, 6.4f), new Vector3(3.2f, 0.7f, 1.2f));   // steps
            Box(roofs, new Vector3(0f, 1.85f, 5.38f), new Vector3(1.5f, 2.5f, 0.12f)); // door
            // Round tower at the front left corner, overlapping the hall, with a cornice and spire.
            var tower = new Vector3(-6.1f, 0f, 3.2f);
            Cylinder(walls, tower, 2.1f, -2f, 13.6f, 20);
            Cylinder(walls, tower, 2.45f, 13.3f, 14f, 20);
            Spire(tower, 2.75f, 13.95f, 7.8f, 20);
            // Slender turret at the back right, tall enough to show over the ridge.
            var turret = new Vector3(5.5f, 0f, -3.1f);
            Cylinder(walls, turret, 1.3f, -2f, 14.6f);
            Cylinder(walls, turret, 1.55f, 14.4f, 14.9f);
            Spire(turret, 1.8f, 14.85f, 5.5f);
            // Chimneys rising through the roof.
            Box(walls, new Vector3(3.2f, 10f, -1.2f), new Vector3(0.9f, 4f, 0.9f));
            Box(walls, new Vector3(3.2f, 12.1f, -1.2f), new Vector3(1.15f, 0.25f, 1.15f));
            Box(walls, new Vector3(-2.6f, 10.5f, 1.5f), new Vector3(0.9f, 4f, 0.9f));
            Box(walls, new Vector3(-2.6f, 12.6f, 1.5f), new Vector3(1.15f, 0.25f, 1.15f));
            AddMesh("HauntedHouse", walls.ToMesh("HouseWalls"), stone, false);
            AddMesh("HauntedHouseRoofs", roofs.ToMesh("HouseRoofs"), slate, false);

            // Windows on the faces towards the hollow. Some glow with candlelight, some are dark.
            var quad = ProcMesh.Quad("Window", 1f, 1f);
            var facing = rot * Quaternion.Euler(0f, 180f, 0f); // the quad's face points down -z
            Renderer Window(Vector3 local, float w, float h, float light, float phase)
            {
                var go = new GameObject("Window");
                go.transform.SetParent(transform, false);
                go.transform.SetPositionAndRotation(basePos + rot * (local + new Vector3(0f, h * 0.5f, 0f)), facing);
                go.transform.localScale = new Vector3(w, h, 1f);
                go.AddComponent<MeshFilter>().sharedMesh = quad;
                var mr = go.AddComponent<MeshRenderer>();
                var mat = PumpkinAssets.NewMaterial("PumpkinCarving/HauntedWindow", "HouseWindow");
                mat.SetVector("_Size", new Vector4(w, h, 0f, 0f));
                mat.SetFloat("_Light", light);
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                m_Windows.Add((mat, light, phase));
                return mr;
            }
            const float hallFront = 4.03f, bayFront = 5.43f;
            Window(new Vector3(-3.6f, 1.4f, hallFront), 1.0f, 2.0f, 0.9f, 0.3f);
            Window(new Vector3(3.6f, 1.4f, hallFront), 1.0f, 2.0f, 0f, 0f);
            Window(new Vector3(-3.6f, 4.0f, hallFront), 1.0f, 2.0f, 0f, 0f);
            Window(new Vector3(3.6f, 4.0f, hallFront), 1.0f, 2.0f, 0.75f, 2.1f);
            for (int i = 0; i < 3; i++)
            {
                var dir = Quaternion.Euler(0f, i == 1 ? -28f : 0f, 0f) * Vector3.forward;
                var p = tower + dir * 2.14f + Vector3.up * (3.0f + i * 3.6f);
                var go = Window(p, 0.55f, 1.4f, i == 2 ? 1f : i == 0 ? 0.6f : 0f, 1.3f * i);
                go.transform.rotation = rot * Quaternion.LookRotation(-dir, Vector3.up);
            }
            Window(turret + Vector3.forward * 1.34f + Vector3.up * 12.3f, 0.5f, 1.2f, 0.85f, 4.2f);
            // The big window over the entrance stays dark... until it doesn't.
            m_Apparition = Window(new Vector3(0f, 3.7f, bayFront), 1.5f, 2.7f, 0f, 0f);
            m_ApparitionMat = m_Apparition.sharedMaterial;
            m_Figures = new[] { Silhouette(k_Witch, k_WitchEye), Silhouette(k_Vampire, k_VampireEyes) };
            m_NextApparition = 14f;

            // Two dead trees on the shoulder of the hill frame it.
            var bark = Env("HouseBark", new Color(0.09f, 0.075f, 0.07f), 3, 0.95f, 1.2f);
            var tb = new MeshBuilder();
            foreach (var off in new[] { new Vector3(-11.5f, 0f, -1.5f), new Vector3(10.5f, 0f, 3.5f) })
            {
                var tp = basePos + rot * off;
                tp.y = GroundHeight(tp.x, tp.z) - 0.2f;
                Tree(tb, tp, 9f, 0.35f, 4, off.x < 0 ? 401 : 402);
            }
            AddMesh("HouseTrees", tb.ToMesh("HouseTrees"), bark, false);
        }

        // Figures for the apparition, drawn in a 100 x 160 box (y up) that fills the window.
        static readonly Vector2[][] k_Witch =
        {
            // Hunched shoulders and cloak
            new[] { V(6, 0), V(94, 0), V(90, 30), V(80, 46), V(66, 56), V(54, 60), V(44, 60), V(33, 56), V(22, 46), V(13, 30) },
            new[] { V(43, 57), V(57, 57), V(56, 70), V(44, 70) },                       // neck
            Ellipse(50, 80, 12.5f, 13f),                                                    // head
            new[] { V(40, 85), V(27, 80), V(23, 74), V(29, 76), V(39, 79) },               // hooked nose
            new[] { V(41, 74), V(33, 66), V(45, 70) },                                     // chin
            new[] { V(60, 92), V(72, 72), V(69, 64), V(63, 80) },                          // straggly hair
            Ellipse(50, 92.5f, 31f, 3.6f),                                                  // hat brim
            new[] { V(36, 93), V(64, 93), V(60, 111), V(59, 123), V(64, 133), V(72, 140), V(79, 141), V(69, 135), V(57, 127), V(48, 113) }, // crooked hat
            new[] { V(13, 34), V(25, 42), V(18, 93), V(9, 93) },                           // raised arm
            new[] { V(5, 90), V(21, 90), V(22, 101), V(6, 102) },                          // hand
            new[] { V(6, 98), V(1, 115), V(4, 116), V(10, 100) },                          // clawed fingers
            new[] { V(10, 100), V(8, 120), V(11, 121), V(14, 101) },
            new[] { V(14, 100), V(16, 119), V(19, 118), V(18, 99) },
            new[] { V(18, 97), V(25, 109), V(27, 107), V(21, 95) },
        };
        static readonly Vector2[][] k_WitchEye = { Ellipse(43, 84, 1.8f, 1.5f) };

        static readonly Vector2[][] k_Vampire =
        {
            // Cape spread wide, high pointed collar
            new[] { V(0, 0), V(100, 0), V(100, 24), V(94, 42), V(82, 53), V(66, 60), V(34, 60), V(18, 53), V(6, 42), V(0, 24) },
            new[] { V(24, 52), V(29, 98), V(43, 62) },
            new[] { V(76, 52), V(71, 98), V(57, 62) },
            new[] { V(44, 57), V(56, 57), V(55, 70), V(45, 70) },                          // neck
            Ellipse(50, 83, 11.5f, 15f),                                                    // head
            new[] { V(40, 87), V(31, 100), V(41, 93) },                                    // pointed ears
            new[] { V(60, 87), V(69, 100), V(59, 93) },
            new[] { V(39, 92), V(50, 89), V(61, 92), V(58, 100), V(50, 104), V(42, 100) }, // slicked hair
            // Clawed hands gripping the cape
            new[] { V(14, 40), V(24, 42), V(22, 52), V(12, 50) },
            new[] { V(12, 50), V(9, 60), V(12, 61), V(15, 51) },
            new[] { V(16, 51), V(16, 62), V(19, 62), V(19, 51) },
            new[] { V(76, 42), V(86, 40), V(88, 50), V(78, 52) },
            new[] { V(85, 51), V(88, 61), V(91, 60), V(88, 50) },
            new[] { V(81, 51), V(81, 62), V(84, 62), V(84, 51) },
        };
        static readonly Vector2[][] k_VampireEyes = { Ellipse(45.5f, 85, 2f, 1.3f), Ellipse(54.5f, 85, 2f, 1.3f) };

        static Vector2 V(float x, float y) => new Vector2(x / 100f, y / 160f);

        static Vector2[] Ellipse(float cx, float cy, float rx, float ry, int n = 18)
        {
            var pts = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                float a = i / (float)n * MathUtil.TwoPi;
                pts[i] = V(cx + Mathf.Cos(a) * rx, cy + Mathf.Sin(a) * ry);
            }
            return pts;
        }

        /// <summary>Rasterises a figure (R) and its eyes (G) with 3x3 supersampling.</summary>
        static Texture2D Silhouette(Vector2[][] body, Vector2[][] eyes)
        {
            const int w = 96, h = 154, ss = 3;
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int hb = 0, he = 0;
                for (int sy = 0; sy < ss; sy++)
                for (int sx = 0; sx < ss; sx++)
                {
                    var p = new Vector2((x + (sx + 0.5f) / ss) / w, (y + (sy + 0.5f) / ss) / h);
                    if (Inside(body, p)) hb++;
                    if (Inside(eyes, p)) he++;
                }
                px[y * w + x] = new Color32((byte)(hb * 255 / (ss * ss)), (byte)(he * 255 / (ss * ss)), 0, 255);
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "Apparition", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        static bool Inside(Vector2[][] polys, Vector2 p)
        {
            foreach (var poly in polys)
            {
                bool inside = false;
                for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                    if ((poly[i].y > p.y) != (poly[j].y > p.y) && p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                        inside = !inside;
                if (inside) return true;
            }
            return false;
        }

        /// <summary>Starts the window apparition now (also used by the autopilot).</summary>
        public void TriggerWindowApparition()
        {
            m_ApparitionAt = Time.time;
            if (m_ApparitionMat != null && m_Figures != null)
            {
                m_ApparitionMat.SetTexture("_Sil", m_Figures[m_NextFigure % m_Figures.Length]);
                m_ApparitionMat.SetColor("_EyeColor", m_NextFigure % 2 == 0 ? new Color(1f, 0.85f, 0.4f) : new Color(1f, 0.1f, 0.04f));
            }
            m_NextFigure++;
        }

        /// <summary>
        /// The light flickers on behind the dark window, a figure slides into view and lingers,
        /// then the light gutters out. Every half minute or so.
        /// </summary>
        void UpdateApparition()
        {
            if (m_ApparitionMat == null) return;
            if (m_ApparitionAt < 0f && Time.timeSinceLevelLoad > m_NextApparition && isActiveAndEnabled) TriggerWindowApparition();
            if (m_ApparitionAt < 0f) return;
            float t = Time.time - m_ApparitionAt;
            const float flickerIn = 1.1f, slideIn = 0.9f, hold = 3.6f, flickerOut = 0.9f;
            float light, reveal = 0f, offset = 0f;
            if (t < flickerIn)
            {
                // Sputtering to life.
                float n = MathUtil.ValueNoise(t * 18f, 3.7f);
                light = (n > 0.55f - t * 0.3f ? 1f : 0.08f) * Mathf.Clamp01(t * 2f);
            }
            else if (t < flickerIn + slideIn + hold)
            {
                light = 0.92f + 0.08f * MathUtil.ValueNoise(t * 9f, 1.3f);
                float k = MathUtil.EaseOutCubic((t - flickerIn) / slideIn);
                reveal = 1f;
                offset = (1f - k) * 0.75f;
            }
            else if (t < flickerIn + slideIn + hold + flickerOut)
            {
                float u = (t - flickerIn - slideIn - hold) / flickerOut;
                float n = MathUtil.ValueNoise(t * 22f, 9.1f);
                light = (n > 0.25f + u * 0.7f ? 0.9f : 0.05f) * (1f - u);
                reveal = 1f;
            }
            else
            {
                light = 0f;
                m_ApparitionAt = -1f;
                m_NextApparition = Time.timeSinceLevelLoad + Random.Range(28f, 48f);
            }
            float bob = Mathf.Sin(t * 2.2f) * 0.008f;
            m_ApparitionMat.SetFloat("_Light", light);
            m_ApparitionMat.SetFloat("_Reveal", reveal);
            m_ApparitionMat.SetVector("_SilOffset", new Vector4(offset, bob, 0f, 0f));
        }

        // ---- Pumpkin patch ----------------------------------------------------------------------------------

        /// <summary>
        /// Your saved pumpkins take the lantern spots nearest the clearing (most recent first), lit,
        /// carving turned towards the middle; the rest keep the hollow's own lanterns.
        /// </summary>
        public void ApplyLibrary(PumpkinLibrary lib, string skipId)
        {
            var entries = new List<LibraryEntry>();
            if (lib != null) foreach (var e in lib.Entries) if (e.Id != skipId) entries.Add(e);
            m_Slots.Sort((a, b) => (a.Ground - m_ClearCenter).sqrMagnitude.CompareTo((b.Ground - m_ClearCenter).sqrMagnitude));
            for (int i = 0; i < m_Slots.Count; i++)
            {
                var slot = m_Slots[i];
                var e = i < entries.Count ? entries[i] : null;
                if (e != null && slot.Id == e.Id && slot.Yours != null) continue;
                if (slot.Yours != null) { m_PatchLanterns.Remove(slot.Yours); Destroy(slot.Yours.gameObject); slot.Yours = null; slot.Id = null; }
                if (e != null)
                {
                    var pk = DisplayShelf.Build(e, transform, 1);
                    if (pk != null)
                    {
                        pk.RevealAffected = true;
                        pk.Candle.SetLit(true, true);
                        pk.Candle.gameObject.SetActive(true);
                        var pos = slot.Ground + Vector3.up * (pk.BottomOffset - 0.01f);
                        pk.transform.SetPositionAndRotation(pos, DisplayShelf.Facing(e.FrontU, m_ClearCenter - pos));
                        slot.Yours = pk;
                        slot.Id = e.Id;
                        m_PatchLanterns.Insert(0, pk);
                    }
                }
                bool yours = slot.Yours != null;
                slot.Original.gameObject.SetActive(!yours);
                if (yours) m_PatchLanterns.Remove(slot.Original);
                else if (!m_PatchLanterns.Contains(slot.Original)) m_PatchLanterns.Add(slot.Original);
            }
        }

        void BuildPatch(Vector3 clearCenter)
        {
            m_ClearCenter = clearCenter;
            var presets = new[] { "classic", "fright", "skull", "ghost", "bats" };
            var masks = new List<RenderTexture>();
            foreach (var id in presets)
            {
                // Bake a preset carving once and share its mask between patch lanterns.
                var temp = new PumpkinShape(PumpkinParams.Hero(3));
                // (A carve volume is big; keep only its baked summary.)
                var canvas = new CarveCanvas(temp, PumpkinAssets.FindShader("Hidden/PumpkinCarving/CarveBrush"));
                StencilCarver.ApplyInstant(canvas, StencilLibrary.Get(id), new Vector2(0.75f, 0.52f));
                masks.Add(canvas.BakeSummary());
                m_Baked.Add(masks[masks.Count - 1]);
                canvas.Dispose();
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
                bool lantern = lit < 10 && size > 0.1f && i % 2 == 0;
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
                    m_Slots.Add(new Slot { Original = pk, Ground = new Vector3(p.x, GroundHeight(p.x, p.z), p.z) });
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

        readonly List<RenderTexture> m_Baked = new List<RenderTexture>();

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
            // The spider's thread hangs from the underside of the arm, between the post and the lantern.
            m_SpiderAnchorLocal = basePos + new Vector3(-0.26f, 2.148f, -0.025f);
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

        void BuildParticles(Vector3 clearCenter)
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

            // Low-lying mist banks. Emitted by script so each bank floats at the same height over the
            // terrain beneath it, and drawn as upright billboards: view-aligned ones rolled with your
            // head and cut hard lines where they dipped into the ground.
            var mist = new GameObject("GroundMist");
            mist.transform.SetParent(transform, false);
            var mps = mist.AddComponent<ParticleSystem>();
            mps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var mm = mps.main;
            mm.loop = true;
            mm.startSpeed = 0f;
            mm.maxParticles = 60;
            mm.simulationSpace = ParticleSystemSimulationSpace.World;
            mm.startSize3D = true;
            var mem = mps.emission;
            mem.enabled = false;
            var msh = mps.shape;
            msh.enabled = false;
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
            mr.renderMode = ParticleSystemRenderMode.VerticalBillboard;
            mps.Play();
            m_Mist = mps;
            m_MistClear = clearCenter;
            for (int i = 0; i < 40; i++) EmitMist(R(3f, 20f));
        }

        Vector3 m_MistClear;

        /// <summary>One bank of mist, well clear of the station and floating over the ground beneath it.</summary>
        void EmitMist(float lifetime)
        {
            Vector3 p = default;
            for (int tries = 0; tries < 6; tries++)
            {
                float a = R(0f, MathUtil.TwoPi), r = R(3.5f, 14f);
                p = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                if ((new Vector2(p.x - m_MistClear.x, p.z - m_MistClear.z)).magnitude > 3.2f) break;
            }
            float height = R(0.7f, 1.2f);
            p.y = GroundHeight(p.x, p.z) + height * 0.55f + 0.05f;
            var ep = new ParticleSystem.EmitParams
            {
                position = p,
                velocity = new Vector3(R(-0.03f, 0.03f), 0f, R(-0.03f, 0.03f)),
                startSize3D = new Vector3(R(3f, 5.5f), height, 1f),
                startLifetime = lifetime,
                startColor = Color.Lerp(new Color(0.55f, 0.6f, 0.8f, 0.05f), new Color(0.6f, 0.55f, 0.75f, 0.08f), R(0f, 1f)),
                applyShapeToPosition = false,
            };
            m_Mist.Emit(ep, 1);
        }

        void Update()
        {
            var cam = Camera.main;
            if (SkyDome != null && cam != null) SkyDome.position = cam.transform.position;
            // Candlelit windows flicker; dark ones stay dark.
            float time = Time.time;
            foreach (var (mat, baseLight, phase) in m_Windows)
            {
                if (baseLight <= 0f) continue;
                float f = 0.8f + 0.2f * MathUtil.ValueNoise(time * 2.3f + phase * 7f, phase);
                if (phase > 4f) f *= Mathf.PingPong(time * 0.3f, 1f) > 0.85f ? 0.15f : 1f;
                mat.SetFloat("_Light", baseLight * f);
            }
            UpdateApparition();
            if (m_Mist != null)
            {
                m_MistDue += Time.deltaTime * 2.6f;
                for (; m_MistDue >= 1f; m_MistDue -= 1f) EmitMist(R(14f, 20f));
            }
            var rig = LightingRig.Instance;
            if (rig != null && isActiveAndEnabled)
            {
                rig.AddPointGlow(m_LanternPos, 3.5f, new Color(1f, 0.55f, 0.18f) * (0.9f + 0.1f * Mathf.Sin(Time.time * 9f)));
                for (int i = 0; i < m_PatchLanterns.Count && i < 3; i++)
                    rig.AddPointGlow(m_PatchLanterns[i].FlameWorldPosition, 1.4f, m_PatchLanterns[i].Candle.LightColor * 0.6f * m_PatchLanterns[i].Candle.Intensity);
            }
            // Owl: blink, hoot, and now and then turn its head to look around (often at you).
            if (Time.time > m_NextBlink && m_OwlEyes != null)
            {
                bool closed = m_OwlEyes[0].enabled;
                foreach (var e in m_OwlEyes) e.enabled = !closed;
                m_NextBlink = Time.time + (closed ? 0.12f : Random.Range(2f, 5f));
            }
            if (m_OwlHead != null)
            {
                if (Time.time > m_NextGlance)
                {
                    if (cam != null && Random.value < 0.6f)
                    {
                        var to = Vector3.ProjectOnPlane(cam.transform.position - m_OwlHead.position, Vector3.up);
                        var fwd = m_OwlForward;
                        m_OwlYawTarget = Mathf.Clamp(Vector3.SignedAngle(fwd, to, Vector3.up), -110f, 110f);
                    }
                    else m_OwlYawTarget = Random.Range(-100f, 100f);
                    m_NextGlance = Time.time + Random.Range(2.5f, 6f);
                }
                // Owls turn their heads in quick snaps.
                m_OwlYaw = Mathf.MoveTowards(m_OwlYaw, m_OwlYawTarget, Time.deltaTime * 260f);
                m_OwlHead.rotation = Quaternion.AngleAxis(m_OwlYaw, Vector3.up) * Quaternion.LookRotation(m_OwlForward, Vector3.up);
            }
            if (Time.time > m_NextHoot && m_Owl != null)
            {
                AudioDirector.Instance?.Play(Sfx.Owl, m_OwlHead != null ? m_OwlHead.position : m_Owl.position, Random.Range(0.95f, 1.05f), 0.8f);
                m_NextHoot = Time.time + Random.Range(14f, 26f);
            }
        }

        void OnDestroy()
        {
            foreach (var rt in m_Baked) if (rt != null) { rt.Release(); ObjectUtil.SafeDestroy(rt); }
            ProceduralBake.Release(m_GroundMacro);
            ProceduralBake.Release(m_GroundDetail);
            ProceduralBake.Release(m_Clouds);
        }
    }
}
