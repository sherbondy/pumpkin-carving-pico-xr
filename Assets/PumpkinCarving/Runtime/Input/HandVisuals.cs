using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PumpkinCarving
{
    /// <summary>
    /// Keeps your hands visible. Passthrough is the backdrop everything virtual is drawn over, so a
    /// real hand reaching round the pumpkin or holding a tool vanishes behind them. Each tracked
    /// hand is drawn with the PICO SDK's own hand model (the skinned HandLeft / HandRight from
    /// com.bytedance.pico.xr), its bones posed from the joints as the SDK's PXR_Hand does and
    /// scaled to your hand, plus a flattened oval forearm so the hand doesn't end at the wrist. (If
    /// the SDK model can't be loaded, a hand built from capsules and a rounded palm stands in.)
    /// In your room it's drawn as a soft cut-out (see HandOccluder.shader): wherever the hand is
    /// nearer than a virtual thing, the camera feed of the hand shows instead, feathered over the
    /// last few millimetres, and moved back by the system's passthrough offset so it lines up with
    /// the camera image (as PXR_VstModelPosCheck does). On a headset the joints are read again just
    /// before rendering. In Spooky Hollow (no passthrough) the hand alone (no forearm) is a soft
    /// moonlit glow.
    /// Hands are drawn on their own layer, which the export camera leaves out, so photos and GIFs
    /// never get hand-shaped holes.
    /// </summary>
    public sealed class HandVisuals : MonoBehaviour
    {
        /// <summary>Also draw the emulator's stand-in hands (tests only: their pose is static).</summary>
        public static bool IncludeSynthetic;
        /// <summary>Tests and the film pose hands themselves (in the HandStates), each frame before LateUpdate.</summary>
        public static bool UseTestPoses;
        /// <summary>The render layer hands are drawn on; the export camera leaves it out.</summary>
        public const int Layer = 30;

        public bool Visible = true;
        /// <summary>How many hands were drawn this frame.</summary>
        public int DrawnHands { get; private set; }
        /// <summary>Whether the PICO SDK's hand model is in use (else the capsule hand).</summary>
        public bool UsingSdkModel => m_Sdk[0] != null && m_Sdk[1] != null;

        PumpkinApp m_App;
        Mesh m_Sphere, m_Cylinder;
        Material m_Occluder, m_Ghost, m_GhostArm;
        readonly List<Matrix4x4> m_Spheres = new List<Matrix4x4>(96);
        readonly List<Matrix4x4> m_Cylinders = new List<Matrix4x4>(96);
        // Forearm (and, for the capsule hand, the palm): one mesh per hand, rebuilt every frame.
        readonly Mesh[] m_HandMesh = new Mesh[2];
        readonly bool[] m_HandDrawn = new bool[2];
        readonly MeshParts m_Parts = new MeshParts();
        readonly SdkHand[] m_Sdk = new SdkHand[2];
        readonly MeshRenderer[] m_Forearm = new MeshRenderer[2];
        static readonly Matrix4x4[] s_Identity = { Matrix4x4.identity };
        readonly Vector3[] m_Pos = new Vector3[(int)HandJointId.Count];
        readonly Quaternion[] m_Rot = new Quaternion[(int)HandJointId.Count];
        int m_LoggedHands = -1;

        // Joint radii are approximate: grow the capsule fingers a touch. (The cut-out also grows
        // the whole shape a few millimetres and feathers it; see HandOccluder.shader.)
        const float k_Grow = 1.05f, k_Pad = 0.001f;
        const float k_PalmHalfThickness = 0.0125f;
        const float k_ForearmLength = 0.24f;

        public static HandVisuals Create(PumpkinApp app)
        {
            var hv = app.gameObject.AddComponent<HandVisuals>();
            hv.m_App = app;
            hv.m_Sphere = ProcMesh.Sphere("HandSphere", 1f, 14, 10);
            hv.m_Cylinder = UnitCylinder(14);
            hv.m_Occluder = PumpkinAssets.NewMaterial("PumpkinCarving/HandOccluder", "HandOccluder");
            hv.m_Ghost = PumpkinAssets.NewMaterial("PumpkinCarving/HandGhost", "HandGhost");
            hv.m_GhostArm = PumpkinAssets.NewMaterial("PumpkinCarving/HandGhost", "HandGhostArm");
            hv.m_GhostArm.SetFloat("_FadeY", 1f);
            for (int i = 0; i < 2; i++)
            {
                hv.m_HandMesh[i] = new Mesh { name = i == 0 ? "LeftForearm" : "RightForearm" };
                hv.m_HandMesh[i].MarkDynamic();
                hv.m_Sdk[i] = SdkHand.Load(i == 0);
            }
            if (!hv.UsingSdkModel) { hv.m_Sdk[0]?.Destroy(); hv.m_Sdk[1]?.Destroy(); hv.m_Sdk[0] = hv.m_Sdk[1] = null; }
            else
            {
                // Ordinary renderers for the SDK hands and their forearms (as the SDK draws its own
                // hands): drawing them with Graphics.RenderMesh* left stale per-draw state that turned
                // other renderers (the turntable, the tray) black in the Editor.
                for (int i = 0; i < 2; i++)
                {
                    var go = new GameObject(i == 0 ? "LeftForearm" : "RightForearm") { layer = Layer };
                    go.AddComponent<MeshFilter>().sharedMesh = hv.m_HandMesh[i];
                    hv.m_Forearm[i] = go.AddComponent<MeshRenderer>();
                    Quiet(hv.m_Forearm[i]);
                    hv.m_Forearm[i].enabled = false;
                }
            }
            Debug.Log($"[Hands] model: {(hv.UsingSdkModel ? $"PICO SDK hand ({hv.m_Sdk[0].Skin.sharedMesh.vertexCount} vertices)" : "capsule hand")}");
            return hv;
        }

        void OnEnable() => Application.onBeforeRender += OnBeforeRender;
        void OnDisable() => Application.onBeforeRender -= OnBeforeRender;

        // A real headset hand is posed and drawn at the last moment from fresh joints; test poses
        // (and the Editor) are drawn in LateUpdate, where captures and the film recorder see them.
        bool LatePose => m_App != null && m_App.Platform != null && m_App.Platform.IsDevice && !UseTestPoses;

        void LateUpdate() { if (!LatePose) Draw(); }
        void OnBeforeRender() { if (LatePose) Draw(); }

        void Draw()
        {
            DrawnHands = 0;
            m_Spheres.Clear();
            m_Cylinders.Clear();
            var platform = m_App != null ? m_App.Platform : null;
            if (platform == null || m_App.Head == null) return;
            var head = m_App.Head.transform;
            // The Editor's simulated room is ordinary geometry, not a passthrough backdrop, so a
            // cut-out would show black there: it gets the glowing hands too.
            bool immersive = m_App.Environment != null && m_App.Environment.Mode == WorldMode.Immersive;
            bool cutOut = !immersive && platform.IsDevice;
            // Passthrough shows near things a little towards you: line the cut-out up with it.
            var shift = cutOut ? -head.forward * platform.PassthroughNearOffset : Vector3.zero;
            for (int side = 0; side < 2; side++)
                m_HandDrawn[side] = Visible && AddHand(platform, side == 0, head, shift, cutOut);
            DrawnHands = (m_HandDrawn[0] ? 1 : 0) + (m_HandDrawn[1] ? 1 : 0);
            if (DrawnHands != m_LoggedHands)
            {
                m_LoggedHands = DrawnHands;
                Debug.Log($"[Hands] drawing {DrawnHands} hand(s)");
            }

            var hand = cutOut ? m_Occluder : m_Ghost;
            var arm = cutOut ? m_Occluder : m_GhostArm;
            if (UsingSdkModel)
            {
                for (int i = 0; i < 2; i++)
                {
                    m_Sdk[i].Show(m_HandDrawn[i], hand);
                    // The forearm is only part of the cut-out (it reveals your real arm); in the
                    // Hollow the glowing hand stands alone.
                    m_Forearm[i].enabled = m_HandDrawn[i] && cutOut;
                    if (m_Forearm[i].sharedMaterial != arm) m_Forearm[i].sharedMaterial = arm;
                }
                return;
            }

            // The capsule hand (no SDK model): instanced spheres and cylinders, and the palm and
            // forearm mesh as one instance each.
            if (DrawnHands == 0) return;
            var rp = Params(hand);
            if (m_Spheres.Count > 0) Graphics.RenderMeshInstanced(rp, m_Sphere, 0, m_Spheres);
            if (m_Cylinders.Count > 0) Graphics.RenderMeshInstanced(rp, m_Cylinder, 0, m_Cylinders);
            var rpArm = Params(arm);
            for (int i = 0; i < 2; i++)
                if (m_HandDrawn[i] && m_HandMesh[i].vertexCount > 0) Graphics.RenderMeshInstanced(rpArm, m_HandMesh[i], 0, s_Identity);
        }

        static void Quiet(Renderer r)
        {
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.allowOcclusionWhenDynamic = false;
        }

        RenderParams Params(Material m) => new RenderParams(m)
        {
            layer = Layer,
            shadowCastingMode = ShadowCastingMode.Off,
            receiveShadows = false,
            worldBounds = new Bounds(m_App.Head.transform.position, Vector3.one * 4f),
        };

        bool AddHand(IXRPlatform platform, bool left, Transform head, Vector3 shift, bool withArm)
        {
            var h = left ? platform.LeftHand : platform.RightHand;
            bool fresh = LatePose && platform.LatestHandJoints(left, m_Pos, m_Rot);
            if (!fresh)
            {
                if (h == null || !h.Tracked || (h.Synthetic && !IncludeSynthetic)) return false;
                System.Array.Copy(h.Joints, m_Pos, m_Pos.Length);
                System.Array.Copy(h.Rotations, m_Rot, m_Rot.Length);
            }
            // A stand-in hand parked at the head (the emulator's spare) would blot out the view.
            if ((m_Pos[(int)HandJointId.Wrist] - head.position).sqrMagnitude < 0.2f * 0.2f) return false;
            for (int i = 0; i < m_Pos.Length; i++) m_Pos[i] += shift;

            var j = m_Pos;
            var mesh = m_HandMesh[left ? 0 : 1];
            m_Parts.Clear();
            var sdk = m_Sdk[left ? 0 : 1];
            if (sdk != null)
            {
                sdk.Pose(m_Pos, m_Rot, platform.HandScale(left));
            }
            else
            {
                // Fingers, joint to joint (the thumb from its metacarpal: the ball of the thumb).
                var radii = h.Radii;
                Chain(j, radii, HandJointId.ThumbMeta, HandJointId.ThumbProx, HandJointId.ThumbDist, HandJointId.ThumbTip);
                Chain(j, radii, HandJointId.IndexProx, HandJointId.IndexInter, HandJointId.IndexDist, HandJointId.IndexTip);
                Chain(j, radii, HandJointId.MiddleProx, HandJointId.MiddleInter, HandJointId.MiddleDist, HandJointId.MiddleTip);
                Chain(j, radii, HandJointId.RingProx, HandJointId.RingInter, HandJointId.RingDist, HandJointId.RingTip);
                Chain(j, radii, HandJointId.LittleProx, HandJointId.LittleInter, HandJointId.LittleDist, HandJointId.LittleTip);
            }
            if (!Frame(j, out var frame))
            {
                mesh.Clear(); // degenerate joints this frame
                return true;
            }
            if (sdk == null) BuildPalm(j, frame, m_Parts);
            if (withArm) BuildForearm(j, left, head, frame, m_Parts);
            m_Parts.Apply(mesh);
            return true;
        }

        // ---- The PICO SDK's hand model ---------------------------------------------------------------

        /// <summary>
        /// The SDK's skinned hand (Resources/Prefabs/HandLeft|HandRight in com.bytedance.pico.xr),
        /// with its own driver and ray removed: we pose its bones each frame and draw its skinned
        /// mesh with our materials.
        /// </summary>
        sealed class SdkHand
        {
            public SkinnedMeshRenderer Skin;
            readonly Transform[] m_Bones = new Transform[(int)HandJointId.Count];
            GameObject m_Root;

            public static SdkHand Load(bool left)
            {
#if ENABLE_PICO_XR_SDK
                var prefab = Resources.Load<GameObject>(left ? "Prefabs/HandLeft" : "Prefabs/HandRight");
                if (prefab == null) return null;
                // Instantiated inactive, so the SDK's PXR_Hand never wakes up to drive it itself.
                var root = new GameObject(left ? "SdkHandLeft" : "SdkHandRight");
                root.SetActive(false);
                var inst = Object.Instantiate(prefab, root.transform);
                var driver = inst.GetComponent<ByteDance.PICO.XR.PXR_Hand>();
                if (driver == null || driver.handJoints == null || driver.handJoints.Count < (int)HandJointId.Count)
                {
                    Object.Destroy(root);
                    return null;
                }
                var hand = new SdkHand { m_Root = root };
                for (int i = 0; i < (int)HandJointId.Count; i++) hand.m_Bones[i] = driver.handJoints[i];
                foreach (var t in inst.GetComponentsInChildren<Transform>(true))
                    if (t != null && t.name == "RayPose") Object.DestroyImmediate(t.gameObject);
                foreach (var c in inst.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(c);
                foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (smr.sharedMesh != null && (hand.Skin == null || smr.sharedMesh.vertexCount > hand.Skin.sharedMesh.vertexCount))
                        hand.Skin = smr;
                if (hand.Skin == null || hand.m_Bones[(int)HandJointId.Wrist] == null)
                {
                    Object.Destroy(root);
                    return null;
                }
                foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.enabled = false;
                foreach (var t in inst.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
                hand.Skin.updateWhenOffscreen = true;
                Quiet(hand.Skin);
                root.SetActive(true);
                return hand;
#else
                return null;
#endif
            }

            public void Destroy() { if (m_Root != null) Object.Destroy(m_Root); }

            public void Show(bool on, Material m)
            {
                if (Skin.enabled != on) Skin.enabled = on;
                if (on && Skin.sharedMaterial != m) Skin.sharedMaterials = new[] { m };
            }

            static bool FromWrist(int i) =>
                i == (int)HandJointId.Palm || i == (int)HandJointId.ThumbMeta || i == (int)HandJointId.IndexMeta ||
                i == (int)HandJointId.MiddleMeta || i == (int)HandJointId.RingMeta || i == (int)HandJointId.LittleMeta;

            /// <summary>Poses the bones as PXR_Hand does (the wrist placed and scaled, the rest rotated from their parent joint).</summary>
            public void Pose(Vector3[] pos, Quaternion[] rot, float scale)
            {
                int w = (int)HandJointId.Wrist;
                var wrist = m_Bones[w];
                wrist.SetPositionAndRotation(pos[w], rot[w]);
                wrist.localScale = Vector3.one * (scale > 0f ? scale : 1f);
                for (int i = 0; i < m_Bones.Length; i++)
                {
                    if (i == w || m_Bones[i] == null) continue;
                    int parent = FromWrist(i) ? w : i - 1;
                    m_Bones[i].localRotation = Quaternion.Inverse(rot[parent]) * rot[i];
                }
            }
        }

        // ---- Palm frame -----------------------------------------------------------------------------

        struct PalmFrame { public Vector3 Origin, Across, Fingers, Normal; }

        static bool Frame(Vector3[] j, out PalmFrame f)
        {
            f = default;
            var wrist = j[(int)HandJointId.Wrist];
            var fingers = j[(int)HandJointId.MiddleProx] - wrist;
            if (fingers.sqrMagnitude < 1e-6f) return false;
            fingers.Normalize();
            var across = j[(int)HandJointId.IndexProx] - j[(int)HandJointId.LittleProx];
            across -= fingers * Vector3.Dot(across, fingers);
            if (across.sqrMagnitude < 1e-6f) return false;
            across.Normalize();
            f = new PalmFrame { Origin = wrist, Across = across, Fingers = fingers, Normal = Vector3.Cross(fingers, across) };
            return true;
        }

        // ---- Capsule hand's palm (when the SDK model isn't available) ------------------------------

        readonly List<Vector2> m_PalmPts = new List<Vector2>(12);
        readonly List<Vector2> m_Hull = new List<Vector2>(12);

        /// <summary>
        /// The palm as a rounded slab: the convex outline of the knuckles, the outer palm edge, the
        /// ball of the thumb and the heel of the hand, swept by a sphere of half the palm's
        /// thickness (so every edge is round and the surface is smooth).
        /// </summary>
        bool BuildPalm(Vector3[] j, PalmFrame f, MeshParts mp)
        {
            Vector3 P(HandJointId id) => j[(int)id];
            var index = P(HandJointId.IndexProx);
            var middle = P(HandJointId.MiddleProx);
            var ring = P(HandJointId.RingProx);
            var little = P(HandJointId.LittleProx);
            var frame = f;
            Vector2 To2(Vector3 p) { var d = p - frame.Origin; return new Vector2(Vector3.Dot(d, frame.Across), Vector3.Dot(d, frame.Fingers)); }

            // The outline's skeleton; the slab reaches k_PalmHalfThickness beyond it all round.
            float R = k_PalmHalfThickness;
            m_PalmPts.Clear();
            m_PalmPts.Add(To2(index));
            m_PalmPts.Add(To2(middle) + new Vector2(0f, 0.002f));
            m_PalmPts.Add(To2(ring) + new Vector2(0f, 0.001f));
            m_PalmPts.Add(To2(little));
            // The outer (little-finger) edge bulges out a little between knuckle and wrist.
            m_PalmPts.Add(To2(P(HandJointId.LittleMeta)) + new Vector2(-0.006f, 0.012f));
            // The heel of the hand, as wide as the wrist.
            m_PalmPts.Add(new Vector2(-(0.027f - R), -0.002f));
            m_PalmPts.Add(new Vector2(0.025f - R, -0.002f));
            // The ball of the thumb, out to halfway along its first bone.
            m_PalmPts.Add(To2(Vector3.Lerp(P(HandJointId.ThumbMeta), P(HandJointId.ThumbProx), 0.5f)));
            m_PalmPts.Add(To2(P(HandJointId.IndexMeta)) + new Vector2(0.004f, 0f));
            ConvexHull(m_PalmPts, m_Hull);
            if (m_Hull.Count < 3) return false;

            // Outline samples: each hull corner swept round between its edges' outward normals.
            int n = m_Hull.Count;
            var outline = m_Outline;
            outline.Clear();
            for (int i = 0; i < n; i++)
            {
                var prev = m_Hull[(i + n - 1) % n];
                var cur = m_Hull[i];
                var next = m_Hull[(i + 1) % n];
                float a0 = EdgeNormalAngle(prev, cur), a1 = EdgeNormalAngle(cur, next);
                while (a1 < a0) a1 += Mathf.PI * 2f;
                int steps = Mathf.Max(1, Mathf.CeilToInt((a1 - a0) / (Mathf.PI / 9f)));
                for (int s = 0; s <= steps; s++)
                {
                    float a = Mathf.Lerp(a0, a1, s / (float)steps);
                    outline.Add(new OutlinePt { P = cur, N = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) });
                }
            }

            // Rings from the back of the hand round the edge to the palm (θ = -90° … 90°).
            const int rings = 7;
            int start = mp.Count, count = outline.Count;
            for (int k = 0; k < rings; k++)
            {
                float th = Mathf.Lerp(-90f, 90f, k / (rings - 1f)) * Mathf.Deg2Rad;
                float c = Mathf.Cos(th), sn = Mathf.Sin(th);
                for (int i = 0; i < count; i++)
                {
                    var o = outline[i];
                    var p2 = o.P + o.N * (R * c);
                    var pos = f.Origin + f.Across * p2.x + f.Fingers * p2.y + f.Normal * (R * sn);
                    var nrm = f.Across * (o.N.x * c) + f.Fingers * (o.N.y * c) + f.Normal * sn;
                    mp.Add(pos, nrm, 0f);
                }
            }
            for (int k = 0; k < rings - 1; k++)
                for (int i = 0; i < count; i++)
                {
                    int a = start + k * count + i, b = start + k * count + (i + 1) % count;
                    mp.Quad(a, b, b + count, a + count);
                }
            // Flat faces: fans from the middle of the skeleton.
            var mid = Vector2.zero;
            foreach (var p in m_Hull) mid += p;
            mid /= m_Hull.Count;
            for (int side = 0; side < 2; side++)
            {
                float s = side == 0 ? -1f : 1f;
                int edge = side == 0 ? 0 : rings - 1;
                int centre = mp.Add(f.Origin + f.Across * mid.x + f.Fingers * mid.y + f.Normal * (R * s), f.Normal * s, 0f);
                for (int i = 0; i < count; i++)
                    mp.Tri(centre, start + edge * count + i, start + edge * count + (i + 1) % count);
            }
            return true;
        }

        struct OutlinePt { public Vector2 P, N; }
        readonly List<OutlinePt> m_Outline = new List<OutlinePt>(64);

        /// <summary>Angle of the outward normal of the edge a → b of a counter-clockwise polygon.</summary>
        static float EdgeNormalAngle(Vector2 a, Vector2 b)
        {
            var d = b - a;
            return Mathf.Atan2(-d.x, d.y);
        }

        /// <summary>Andrew's monotone chain; the hull comes out counter-clockwise.</summary>
        static void ConvexHull(List<Vector2> pts, List<Vector2> hull)
        {
            hull.Clear();
            pts.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            float Cross(Vector2 o, Vector2 a, Vector2 b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);
            for (int i = 0; i < pts.Count; i++)
            {
                while (hull.Count >= 2 && Cross(hull[hull.Count - 2], hull[hull.Count - 1], pts[i]) <= 0f) hull.RemoveAt(hull.Count - 1);
                hull.Add(pts[i]);
            }
            int lower = hull.Count + 1;
            for (int i = pts.Count - 2; i >= 0; i--)
            {
                while (hull.Count >= lower && Cross(hull[hull.Count - 2], hull[hull.Count - 1], pts[i]) <= 0f) hull.RemoveAt(hull.Count - 1);
                hull.Add(pts[i]);
            }
            if (hull.Count > 1) hull.RemoveAt(hull.Count - 1);
        }

        // ---- Wrist and forearm -------------------------------------------------------------------------

        /// <summary>
        /// A flattened oval tube from inside the heel of the hand down the forearm: wider than it is
        /// thick, like a real wrist, widening up the arm. It points away from the fingers, bent a
        /// little towards where the elbow probably is (below and beside your shoulder).
        /// </summary>
        void BuildForearm(Vector3[] j, bool left, Transform head, PalmFrame f, MeshParts mp)
        {
            var wrist = j[(int)HandJointId.Wrist];
            var headRight = head.right;
            headRight.y = 0f;
            headRight = headRight.sqrMagnitude > 1e-4f ? headRight.normalized : Vector3.right;
            var elbow = head.position + Vector3.down * 0.55f + headRight * (left ? -0.2f : 0.2f);
            var toElbow = elbow - wrist;
            var dir = -f.Fingers;
            if (toElbow.sqrMagnitude > 1e-4f) dir = (dir * 0.7f + toElbow.normalized * 0.3f).normalized;
            var across = f.Across - dir * Vector3.Dot(f.Across, dir);
            across = across.sqrMagnitude > 1e-6f ? across.normalized : f.Across;
            var thick = Vector3.Cross(dir, across);

            var start = wrist + f.Fingers * 0.012f; // starts inside the heel, so the two run together
            const int segs = 18, rings = 4;
            const float ra0 = 0.026f, rb0 = 0.018f;
            // A rounded end tucked into the heel of the hand, so no open rim shows at the wrist.
            int dome = mp.Count;
            for (int s = 0; s < segs; s++)
            {
                float a = s / (float)segs * Mathf.PI * 2f;
                float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                var pos = start - dir * 0.009f + across * (ca * ra0 * 0.62f) + thick * (sa * rb0 * 0.62f);
                var nrm = ((across * (ca / ra0) + thick * (sa / rb0)).normalized * 0.62f - dir * 0.78f).normalized;
                mp.Add(pos, nrm, 0f);
            }
            int tip = mp.Add(start - dir * 0.014f, -dir, 0f);
            for (int s = 0; s < segs; s++) mp.Tri(tip, dome + (s + 1) % segs, dome + s);
            int first = mp.Count;
            for (int s = 0; s < segs; s++) mp.Quad(dome + s, dome + (s + 1) % segs, first + (s + 1) % segs, first + s);
            for (int k = 0; k < rings; k++)
            {
                float t = k / (rings - 1f);
                float ra = Mathf.Lerp(ra0, 0.034f, t), rb = Mathf.Lerp(rb0, 0.026f, t);
                var c = start + dir * ((k_ForearmLength + 0.012f) * t);
                for (int s = 0; s < segs; s++)
                {
                    float a = s / (float)segs * Mathf.PI * 2f;
                    float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                    var pos = c + across * (ca * ra) + thick * (sa * rb);
                    var nrm = (across * (ca / ra) + thick * (sa / rb)).normalized;
                    mp.Add(pos, nrm, t);
                }
            }
            for (int k = 0; k < rings - 1; k++)
                for (int s = 0; s < segs; s++)
                {
                    int a = first + k * segs + s, b = first + k * segs + (s + 1) % segs;
                    mp.Quad(a, b, b + segs, a + segs);
                }
            // Closed at the elbow end.
            var endC = start + dir * (k_ForearmLength + 0.012f);
            int cap = mp.Add(endC, dir, 1f);
            for (int s = 0; s < segs; s++)
                mp.Tri(cap, first + (rings - 1) * segs + s, first + (rings - 1) * segs + (s + 1) % segs);
        }

        /// <summary>Reused vertex/index buffers for the per-frame palm and forearm mesh.</summary>
        sealed class MeshParts
        {
            readonly List<Vector3> m_Pos = new List<Vector3>(512);
            readonly List<Vector3> m_Nrm = new List<Vector3>(512);
            readonly List<Vector2> m_Uv = new List<Vector2>(512);
            readonly List<int> m_Tri = new List<int>(2048);
            public int Count => m_Pos.Count;

            public void Clear() { m_Pos.Clear(); m_Nrm.Clear(); m_Uv.Clear(); m_Tri.Clear(); }

            public int Add(Vector3 p, Vector3 n, float v)
            {
                m_Pos.Add(p);
                m_Nrm.Add(n);
                m_Uv.Add(new Vector2(0f, v));
                return m_Pos.Count - 1;
            }

            public void Tri(int a, int b, int c) { m_Tri.Add(a); m_Tri.Add(b); m_Tri.Add(c); }
            public void Quad(int a, int b, int c, int d) { Tri(a, b, c); Tri(a, c, d); }

            public void Apply(Mesh m)
            {
                m.Clear();
                m.SetVertices(m_Pos);
                m.SetNormals(m_Nrm);
                m.SetUVs(0, m_Uv);
                m.SetTriangles(m_Tri, 0, true);
            }
        }

        // ---- Fingers --------------------------------------------------------------------------------

        static float R(float[] radii, HandJointId id)
        {
            float r = radii[(int)id];
            return Mathf.Max(r > 0f ? r : 0.008f, 0.0055f) * k_Grow + k_Pad;
        }

        void Chain(Vector3[] j, float[] radii, params HandJointId[] ids)
        {
            for (int i = 0; i + 1 < ids.Length; i++)
                Capsule(j[(int)ids[i]], j[(int)ids[i + 1]], R(radii, ids[i]), R(radii, ids[i + 1]));
        }

        void Capsule(Vector3 a, Vector3 b, float ra, float rb)
        {
            m_Spheres.Add(Matrix4x4.TRS(a, Quaternion.identity, Vector3.one * ra));
            m_Spheres.Add(Matrix4x4.TRS(b, Quaternion.identity, Vector3.one * rb));
            var d = b - a;
            float len = d.magnitude;
            if (len < 1e-4f) return;
            float r = (ra + rb) * 0.5f;
            m_Cylinders.Add(Matrix4x4.TRS(a, Quaternion.FromToRotation(Vector3.up, d / len), new Vector3(r, len, r)));
        }

        /// <summary>An open cylinder of radius 1 from y = 0 to y = 1.</summary>
        static Mesh UnitCylinder(int sides)
        {
            var pos = new Vector3[(sides + 1) * 2];
            var nrm = new Vector3[pos.Length];
            var tris = new int[sides * 6];
            for (int i = 0; i <= sides; i++)
            {
                float a = i / (float)sides * MathUtil.TwoPi;
                var n = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                pos[i * 2] = n;
                pos[i * 2 + 1] = n + Vector3.up;
                nrm[i * 2] = nrm[i * 2 + 1] = n;
            }
            for (int i = 0; i < sides; i++)
            {
                int a = i * 2, t = i * 6;
                tris[t] = a; tris[t + 1] = a + 1; tris[t + 2] = a + 2;
                tris[t + 3] = a + 2; tris[t + 4] = a + 1; tris[t + 5] = a + 3;
            }
            var m = new Mesh { name = "HandCylinder", vertices = pos, normals = nrm, triangles = tris };
            m.bounds = new Bounds(new Vector3(0f, 0.5f, 0f), new Vector3(2f, 1f, 2f));
            return m;
        }
    }
}
