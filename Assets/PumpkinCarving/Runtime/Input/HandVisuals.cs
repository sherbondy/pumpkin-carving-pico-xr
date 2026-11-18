using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PumpkinCarving
{
    /// <summary>
    /// Keeps your hands visible. Passthrough is the backdrop everything virtual is drawn over, so a
    /// real hand reaching round the pumpkin or holding a tool vanishes behind them. Each tracked hand
    /// is rebuilt every frame from its joints as capsules (fingers, a palm fanned from the wrist to
    /// the knuckles, the thumb web and a stretch of forearm) and drawn first as a cut-out: it writes
    /// depth and a see-through pixel, so wherever the hand is nearer than a virtual thing, the camera
    /// feed of the hand shows instead. In Spooky Hollow (no passthrough) the same shape is drawn as a
    /// soft moonlit glow. Hands are drawn on their own layer, which the export camera leaves out,
    /// so photos and GIFs never get hand-shaped holes.
    /// </summary>
    public sealed class HandVisuals : MonoBehaviour
    {
        /// <summary>Also draw the emulator's stand-in hands (tests only: their pose is static).</summary>
        public static bool IncludeSynthetic;
        /// <summary>The render layer hands are drawn on; the export camera leaves it out.</summary>
        public const int Layer = 30;

        public bool Visible = true;
        /// <summary>How many hands were drawn this frame.</summary>
        public int DrawnHands { get; private set; }

        PumpkinApp m_App;
        Mesh m_Sphere, m_Cylinder;
        Material m_Occluder, m_Ghost, m_GhostArm;
        readonly List<Matrix4x4> m_Spheres = new List<Matrix4x4>(96);
        readonly List<Matrix4x4> m_Cylinders = new List<Matrix4x4>(96);
        // The forearms: the glowing style fades them out up the arm (no end cap).
        readonly List<Matrix4x4> m_Arms = new List<Matrix4x4>(2);
        readonly List<Matrix4x4> m_ArmEnds = new List<Matrix4x4>(2);
        int m_LoggedHands = -1;

        // Tracking runs a little behind and joint radii are approximate: grow the shape slightly so
        // the edge of the real hand isn't clipped by the pumpkin in front of it.
        const float k_Grow = 1.12f, k_Pad = 0.0015f;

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
            return hv;
        }

        void LateUpdate()
        {
            DrawnHands = 0;
            m_Spheres.Clear();
            m_Cylinders.Clear();
            m_Arms.Clear();
            m_ArmEnds.Clear();
            var platform = m_App != null ? m_App.Platform : null;
            if (Visible && platform != null && m_App.Head != null)
            {
                var head = m_App.Head.transform.position;
                if (AddHand(platform.LeftHand, head)) DrawnHands++;
                if (AddHand(platform.RightHand, head)) DrawnHands++;
            }
            if (DrawnHands != m_LoggedHands)
            {
                m_LoggedHands = DrawnHands;
                Debug.Log($"[Hands] drawing {DrawnHands} hand(s)");
            }
            if (DrawnHands == 0) return;

            // The Editor's simulated room is ordinary geometry, not a passthrough backdrop, so a
            // cut-out would show black there: it gets the glowing hands too.
            bool immersive = m_App.Environment != null && m_App.Environment.Mode == WorldMode.Immersive;
            bool cutOut = !immersive && platform.IsDevice;
            var rp = Params(cutOut ? m_Occluder : m_Ghost);
            Graphics.RenderMeshInstanced(rp, m_Sphere, 0, m_Spheres);
            Graphics.RenderMeshInstanced(rp, m_Cylinder, 0, m_Cylinders);
            if (cutOut)
            {
                Graphics.RenderMeshInstanced(rp, m_Cylinder, 0, m_Arms);
                Graphics.RenderMeshInstanced(rp, m_Sphere, 0, m_ArmEnds);
            }
            else
            {
                Graphics.RenderMeshInstanced(Params(m_GhostArm), m_Cylinder, 0, m_Arms);
            }
        }

        RenderParams Params(Material m) => new RenderParams(m)
        {
            layer = Layer,
            shadowCastingMode = ShadowCastingMode.Off,
            receiveShadows = false,
            worldBounds = new Bounds(m_App.Head.transform.position, Vector3.one * 4f),
        };

        bool AddHand(HandState h, Vector3 head)
        {
            if (h == null || !h.Tracked || (h.Synthetic && !IncludeSynthetic)) return false;
            var j = h.Joints;
            var wrist = j[(int)HandJointId.Wrist];
            // A stand-in hand parked at the head (the emulator's spare) would blot out the view.
            if ((wrist - head).sqrMagnitude < 0.2f * 0.2f) return false;

            // Fingers, joint to joint.
            Chain(h, HandJointId.ThumbMeta, HandJointId.ThumbProx, HandJointId.ThumbDist, HandJointId.ThumbTip);
            Chain(h, HandJointId.IndexProx, HandJointId.IndexInter, HandJointId.IndexDist, HandJointId.IndexTip);
            Chain(h, HandJointId.MiddleProx, HandJointId.MiddleInter, HandJointId.MiddleDist, HandJointId.MiddleTip);
            Chain(h, HandJointId.RingProx, HandJointId.RingInter, HandJointId.RingDist, HandJointId.RingTip);
            Chain(h, HandJointId.LittleProx, HandJointId.LittleInter, HandJointId.LittleDist, HandJointId.LittleTip);

            // The palm: fat capsules fanned from the wrist to each knuckle, a bar across the knuckles,
            // the ball of the thumb and the web between thumb and index finger.
            Vector3 P(HandJointId id) => j[(int)id];
            Capsule(wrist, P(HandJointId.IndexProx), 0.017f, R(h, HandJointId.IndexProx) + 0.002f);
            Capsule(wrist, P(HandJointId.MiddleProx), 0.018f, R(h, HandJointId.MiddleProx) + 0.002f);
            Capsule(wrist, P(HandJointId.RingProx), 0.017f, R(h, HandJointId.RingProx) + 0.002f);
            Capsule(wrist, P(HandJointId.LittleProx), 0.016f, R(h, HandJointId.LittleProx) + 0.001f);
            Capsule(P(HandJointId.IndexProx), P(HandJointId.LittleProx), 0.011f, 0.010f);
            Capsule(wrist, P(HandJointId.ThumbMeta), 0.018f, 0.016f);
            Capsule(P(HandJointId.ThumbMeta), P(HandJointId.IndexProx), 0.013f, 0.010f);
            Capsule(P(HandJointId.ThumbProx), P(HandJointId.IndexProx), 0.007f, 0.008f);

            // A stretch of forearm, so the hand doesn't float cut off at the wrist.
            var arm = wrist - P(HandJointId.MiddleProx);
            if (arm.sqrMagnitude > 1e-6f)
            {
                var elbowward = wrist + arm.normalized * 0.24f;
                m_Spheres.Add(Matrix4x4.TRS(wrist, Quaternion.identity, Vector3.one * 0.024f));
                m_Arms.Add(Matrix4x4.TRS(wrist, Quaternion.FromToRotation(Vector3.up, arm.normalized), new Vector3(0.028f, 0.24f, 0.028f)));
                m_ArmEnds.Add(Matrix4x4.TRS(elbowward, Quaternion.identity, Vector3.one * 0.032f));
            }
            return true;
        }

        static float R(HandState h, HandJointId id)
        {
            float r = h.Radii[(int)id];
            return Mathf.Max(r > 0f ? r : 0.008f, 0.0055f) * k_Grow + k_Pad;
        }

        void Chain(HandState h, params HandJointId[] ids)
        {
            for (int i = 0; i + 1 < ids.Length; i++)
                Capsule(h.Joints[(int)ids[i]], h.Joints[(int)ids[i + 1]], R(h, ids[i]), R(h, ids[i + 1]));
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
                // Clockwise seen from outside.
                tris[t] = a; tris[t + 1] = a + 1; tris[t + 2] = a + 2;
                tris[t + 3] = a + 2; tris[t + 4] = a + 1; tris[t + 5] = a + 3;
            }
            var m = new Mesh { name = "HandCylinder", vertices = pos, normals = nrm, triangles = tris };
            m.bounds = new Bounds(new Vector3(0f, 0.5f, 0f), new Vector3(2f, 1f, 2f));
            return m;
        }
    }
}
