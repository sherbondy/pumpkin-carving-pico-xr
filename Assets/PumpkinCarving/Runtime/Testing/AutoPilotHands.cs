using System.Collections;
using UnityEngine;

namespace PumpkinCarving
{
    public sealed partial class AutoPilot
    {
        /// <summary>
        /// Hand visuals: eight seconds in the room (on a headset, the see-through cut-out), then
        /// eight in Spooky Hollow (the glowing hand). Without tracked hands (the Editor, or the
        /// emulator in controller mode) a posed pair reaches towards the pumpkin instead. Only the
        /// headset camera draws hands, so on a device check with adb screenshots taken during the
        /// waits rather than the in-app captures.
        /// </summary>
        IEnumerator HandsCheck()
        {
            HandVisuals.IncludeSynthetic = true;
            HandVisuals.UseTestPoses = true;
            Debug.Log($"[HandsCheck] model: {(m_App.Hands.UsingSdkModel ? "PICO SDK hand" : "capsule hand")}");
            var l = m_App.Platform.LeftHand;
            var r = m_App.Platform.RightHand;
            yield return Wait(1f);
            bool real = (l.Tracked && !l.Synthetic) || (r.Tracked && !r.Synthetic);
            Debug.Log($"[HandsCheck] tracked left={l.Tracked}/{l.Synthetic} right={r.Tracked}/{r.Synthetic} → {(real ? "real hands" : "posed hands")}");
            Pose(Front(0.55f, 0.2f));
            LateStep("hands_room", 2f);
            yield return HoldHands(8f, real);
            Debug.Log($"[HandsCheck] room: drawn={m_App.Hands.DrawnHands}");
            // Both hands upright, palms towards you, in front of the pumpkin (the wrist and palm
            // edges show best this way).
            Step("hands_palms_start");
            LateStep("hands_palms", 2f);
            for (float t = 0f; t < 8f; t += Time.deltaTime)
            {
                if (!real) PosePalmsUp();
                yield return null;
            }
            if (!real) { m_App.Platform.LeftHand.Tracked = false; m_App.Platform.RightHand.Tracked = false; }
            m_App.Environment.SetMode(WorldMode.Immersive);
            yield return Wait(3f);
            Pose(Front(0.62f, 0.3f));
            LateStep("hands_hollow", 2.2f);
            yield return HoldHands(8f, real, 0f, true); // as the film's Hollow shot
            Debug.Log($"[HandsCheck] hollow: drawn={m_App.Hands.DrawnHands}");
            m_App.Environment.SetMode(WorldMode.Passthrough);
            yield return Wait(2f);
            HandVisuals.IncludeSynthetic = false;
            HandVisuals.UseTestPoses = false;
        }

        /// <summary>Takes a STEP capture <paramref name="after"/> seconds from now, once that frame's hands are queued.</summary>
        void LateStep(string name, float after)
        {
            var stepper = GetComponent<LateStepper>();
            if (stepper == null) stepper = gameObject.AddComponent<LateStepper>();
            StartCoroutine(Later());
            IEnumerator Later()
            {
                yield return Wait(after);
                stepper.Pending = () => Step(name);
            }
        }

        /// <summary>Keeps a posed pair of hands reaching towards the pumpkin (unless real ones are tracked).</summary>
        IEnumerator HoldHands(float seconds, bool real = false, float reach = 0f, bool natural = false)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                if (!real) PoseReachingHands(Mathf.Clamp01(t / seconds), reach, natural);
                yield return null; // runs after the platform's update, before the hands are drawn
            }
            if (!real)
            {
                // The Editor's platform never clears them itself.
                m_App.Platform.LeftHand.Tracked = false;
                m_App.Platform.RightHand.Tracked = false;
            }
        }

        /// <summary>
        /// Both hands between you and the pumpkin, reaching in as <paramref name="k"/> goes 0 → 1
        /// (fingers curling slightly towards a pinch).
        /// </summary>
        void PoseReachingHands(float k, float reach, bool natural = false)
        {
            var head = m_App.Head.transform.position;
            var c = m_App.Bench.PumpkinCenter;
            var to = c - head;
            to.y = 0f;
            to = to.sqrMagnitude > 1e-4f ? to.normalized : Vector3.forward;
            var right = Vector3.Cross(Vector3.up, to);
            float along = Mathf.Lerp(0.5f, 0.7f + reach, MathUtil.EaseInOutCubic(k));
            // On the line of sight to the pumpkin, so they're in front of it whichever way you look.
            var mid = Vector3.Lerp(head, c, along);
            float curl = Mathf.Lerp(0.2f, 0.55f, k), thumb = Mathf.Lerp(0.2f, 0.8f, k);
            float toPumpkin = Vector3.Distance(head, c);
            for (int side = 0; side < 2; side++)
            {
                bool left = side == 0;
                float s = left ? -1f : 1f;
                Vector3 wrist, aim;
                if (natural)
                {
                    // As you'd reach for it: low, shoulder-width apart, fingers to its sides.
                    float d = Mathf.Lerp(0.36f, 0.48f + reach, MathUtil.EaseInOutCubic(k)) * Mathf.Min(1f, toPumpkin / 0.7f);
                    wrist = head + to * d + right * (s * 0.14f) + Vector3.down * 0.3f;
                    aim = (c + right * (s * 0.1f) + Vector3.up * 0.03f - wrist).normalized;
                }
                else
                {
                    wrist = mid + right * (s * 0.08f) + Vector3.down * 0.02f;
                    aim = (c + right * (s * 0.05f) - wrist).normalized;
                }
                var rot = Quaternion.LookRotation(aim, Vector3.up) * Quaternion.Euler(0f, 0f, -s * (natural ? 35f : 18f));
                PoseHand(left ? m_App.Platform.LeftHand : m_App.Platform.RightHand, left, wrist, rot, curl, thumb);
            }
        }

        /// <summary>Both hands upright on the line of sight to the pumpkin, palms facing you.</summary>
        void PosePalmsUp()
        {
            var head = m_App.Head.transform.position;
            var c = m_App.Bench.PumpkinCenter;
            var to = c - head;
            var flat = new Vector3(to.x, 0f, to.z).normalized;
            var right = Vector3.Cross(Vector3.up, flat);
            var mid = head + to.normalized * 0.42f;
            for (int side = 0; side < 2; side++)
            {
                bool left = side == 0;
                float s = left ? -1f : 1f;
                var wrist = mid + right * (s * 0.085f) + Vector3.down * 0.07f;
                // Fingers up, the back of the hand away from you.
                var rot = Quaternion.LookRotation(Vector3.up, flat) * Quaternion.Euler(0f, 0f, -s * 8f);
                PoseHand(left ? m_App.Platform.LeftHand : m_App.Platform.RightHand, left, wrist, rot, 0.12f, 0.1f);
            }
        }

        /// <summary>
        /// Writes a plausible hand into <paramref name="h"/> (tests and the film only): wrist at
        /// <paramref name="wrist"/>, fingers along the rotation's forward, back of the hand along its
        /// up. curl 0 = flat, 1 = a loose fist.
        /// </summary>
        static void PoseHand(HandState h, bool left, Vector3 wrist, Quaternion rot, float curl, float thumbCurl)
        {
            var fwd = rot * Vector3.forward;
            var up = rot * Vector3.up;
            var side = rot * Vector3.right;
            var little = left ? -side : side; // palm down: the thumb is on the other side
            void Set(int id, Vector3 p, float r)
            {
                h.Joints[id] = p;
                h.Rotations[id] = rot;
                h.Radii[id] = r;
            }
            Set((int)HandJointId.Wrist, wrist, 0.02f);
            Set((int)HandJointId.Palm, wrist + fwd * 0.05f, 0.02f);

            float[] metaL = { -0.018f, -0.004f, 0.009f, 0.020f };
            float[] proxF = { 0.088f, 0.092f, 0.087f, 0.078f };
            float[] proxL = { -0.025f, -0.006f, 0.012f, 0.027f };
            float[,] len = { { 0.040f, 0.023f, 0.020f }, { 0.045f, 0.027f, 0.021f }, { 0.041f, 0.025f, 0.020f }, { 0.033f, 0.018f, 0.018f } };
            float[] rad = { 0.0088f, 0.009f, 0.0085f, 0.0075f };
            float[] bend = { 0.7f, 1.05f, 0.85f };
            for (int f = 0; f < 4; f++)
            {
                int id = (int)HandJointId.IndexMeta + f * 5;
                var prox = wrist + fwd * proxF[f] + little * proxL[f];
                Set(id, wrist + fwd * 0.012f + little * metaL[f], rad[f]);
                Set(id + 1, prox, rad[f]);
                var p = prox;
                float a = 0f;
                for (int s = 0; s < 3; s++)
                {
                    a += curl * bend[s];
                    var d = (fwd * Mathf.Cos(a) - up * Mathf.Sin(a) + little * (proxL[f] * 1.4f)).normalized;
                    p += d * len[f, s];
                    Set(id + 2 + s, p, rad[f] * (0.9f - 0.08f * s));
                }
            }
            var tMeta = wrist + fwd * 0.022f - little * 0.022f - up * 0.012f;
            var tDir = (fwd * 0.75f - little * 0.65f - up * 0.25f).normalized;
            var tProx = tMeta + tDir * 0.038f;
            var t2 = (tDir + fwd * 0.35f * thumbCurl + little * 0.45f * thumbCurl - up * 0.25f * thumbCurl).normalized;
            var tDist = tProx + t2 * 0.032f;
            var t3 = (t2 + little * 0.35f * thumbCurl - up * 0.1f * thumbCurl).normalized;
            Set((int)HandJointId.ThumbMeta, tMeta, 0.012f);
            Set((int)HandJointId.ThumbProx, tProx, 0.0105f);
            Set((int)HandJointId.ThumbDist, tDist, 0.0095f);
            Set((int)HandJointId.ThumbTip, tDist + t3 * 0.026f, 0.0085f);
            // Each bone turned to point at the next joint (back of the hand up), as tracking reports
            // them: the SDK hand model is posed from these rotations.
            void Aim(HandJointId from, HandJointId to)
            {
                var d = h.Joints[(int)to] - h.Joints[(int)from];
                if (d.sqrMagnitude > 1e-8f) h.Rotations[(int)from] = Quaternion.LookRotation(d, up);
            }
            for (int f = 0; f < 4; f++)
            {
                var b = (HandJointId)((int)HandJointId.IndexMeta + f * 5);
                for (int k = 0; k < 4; k++) Aim(b + k, b + k + 1);
                h.Rotations[(int)b + 4] = h.Rotations[(int)b + 3];
            }
            Aim(HandJointId.ThumbMeta, HandJointId.ThumbProx);
            Aim(HandJointId.ThumbProx, HandJointId.ThumbDist);
            Aim(HandJointId.ThumbDist, HandJointId.ThumbTip);
            h.Rotations[(int)HandJointId.ThumbTip] = h.Rotations[(int)HandJointId.ThumbDist];
            h.Tracked = true;
            h.Synthetic = false;
        }
    }
}
