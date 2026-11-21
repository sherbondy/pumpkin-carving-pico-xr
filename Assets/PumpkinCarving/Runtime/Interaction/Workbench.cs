using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PumpkinCarving
{
    /// <summary>
    /// The carving station: a wooden turntable that spins the pumpkin, an optional tree-stump
    /// pedestal (used when resting on the floor), a contact-shadow catcher for passthrough and
    /// invisible physics supports for falling pieces. Can be anchored to the real world.
    /// </summary>
    public sealed class Workbench : MonoBehaviour, IPointerTarget
    {
        public Pumpkin Pumpkin { get; private set; }
        public PumpkinCarver Carver { get; private set; }
        public Transform Turntable { get; private set; }
        public bool OnRealSurface { get; private set; }
        public float PedestalHeight { get; private set; }
        public bool Busy { get; private set; }
        public int Priority => 2;
        public event Action<Pumpkin> PumpkinSpawned;

        Transform m_Stand, m_Riser;
        GameObject m_ShadowCatcher;
        BoxCollider m_Support;
        float m_Spin, m_SpinVelocity;
        object m_Anchor;
        float m_AnchorCheck;
        bool m_AnchorBound;
        Pose m_LastAnchorPose;
        int m_AnchorStable;
        int m_AnchorGlitches;
        Pose m_BenchInAnchor;   // bench pose expressed in the anchor's frame
        int m_AnchorGen;        // bumps on every create/release, so a late callback can't revive a stale anchor
        int m_Seed = 7;

        // Spin drag state.
        Pointer m_SpinPointer;
        float m_SpinStartAngle, m_SpinStartPointerAngle;
        float m_LastAngle, m_LastTime;

        public const float TurntableRadius = 0.175f;
        public const float TurntableHeight = 0.028f;

        // Hold-to-turn buttons at the front of the tray (the side nearest you).
        UIButton3D m_TurnLeft, m_TurnRight;
        float m_HoldTime;
        bool m_TurnPlaced;
        /// <summary>Show the hold-to-turn buttons (the app hides them while placing).</summary>
        public bool TurnButtonsVisible { get; set; } = true;

        public static Workbench Create(Transform parent)
        {
            var go = new GameObject("Workbench");
            go.transform.SetParent(parent, false);
            var wb = go.AddComponent<Workbench>();
            wb.Build();
            return wb;
        }

        void Build()
        {
            // Pedestal (tree stump) under the turntable when not on a real table.
            m_Stand = new GameObject("StumpPedestal").transform;
            m_Stand.SetParent(transform, false);
            BuildStump(m_Stand);
            // On a table, raising the platform puts it on a turned wooden riser instead.
            m_Riser = new GameObject("TableRiser").transform;
            m_Riser.SetParent(transform, false);
            BuildRiser(m_Riser);

            Turntable = new GameObject("Turntable").transform;
            Turntable.SetParent(transform, false);
            BuildTurntable(Turntable);

            // Physics supports: the surface we stand on, and the turntable top.
            var support = new GameObject("Support") { layer = 2 }; // Ignore Raycast: never blocks pointing
            support.transform.SetParent(transform, false);
            m_Support = support.AddComponent<BoxCollider>();
            m_Support.size = new Vector3(1.8f, 0.04f, 1.8f);
            m_Support.center = new Vector3(0, -0.02f, 0);

            m_TurnLeft = UIButton3D.Create(transform, "TurnLeft", new Vector2(0.036f, 0.036f), null, IconFactory.Get("turnL"));
            m_TurnRight = UIButton3D.Create(transform, "TurnRight", new Vector2(0.036f, 0.036f), null, IconFactory.Get("turnR"));
            // The front of the pumpkin moves the way the arrow points.
            m_TurnLeft.WhileHeld = dt => HoldTurn(1f, dt);
            m_TurnRight.WhileHeld = dt => HoldTurn(-1f, dt);

            m_ShadowCatcher = new GameObject("ShadowCatcher");
            m_ShadowCatcher.transform.SetParent(transform, false);
            m_ShadowCatcher.transform.localPosition = new Vector3(0, 0.001f, 0);
            m_ShadowCatcher.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Disc("Catcher", 0.6f, 48, Color.white);
            var mat = PumpkinAssets.NewMaterial("PumpkinCarving/MRReceiver", "ShadowCatcher");
            mat.SetFloat("_EdgeFade", 0.65f);
            mat.SetFloat("_ShadowStrength", 0.6f);
            var mr = m_ShadowCatcher.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            SetPedestal(0f, true);
        }

        void BuildTurntable(Transform root)
        {
            var wood = PumpkinAssets.NewMaterial("PumpkinCarving/EnvLit", "TurntableWood");
            wood.SetColor("_BaseColor", new Color(0.55f, 0.33f, 0.17f));
            wood.SetFloat("_Pattern", 9);
            wood.SetFloat("_Rough", 0.5f);
            var brass = PumpkinAssets.NewMaterial("PumpkinCarving/EnvLit", "Brass");
            brass.SetColor("_BaseColor", new Color(0.85f, 0.62f, 0.28f));
            brass.SetFloat("_Pattern", 6);
            brass.SetFloat("_Rough", 0.3f);
            brass.SetFloat("_F0", 0.65f);

            Vector2 Profile(float t)
            {
                // Bevelled disc: centre bottom → edge → bevel → top → centre.
                if (t < 0.2f) return new Vector2(Mathf.Lerp(0f, TurntableRadius - 0.004f, t / 0.2f), 0f);
                if (t < 0.3f) { float k = (t - 0.2f) / 0.1f; return new Vector2(TurntableRadius - 0.004f + 0.004f * Mathf.Sin(k * Mathf.PI * 0.5f), TurntableHeight * 0.3f * k); }
                if (t < 0.5f) { float k = (t - 0.3f) / 0.2f; return new Vector2(TurntableRadius, Mathf.Lerp(TurntableHeight * 0.3f, TurntableHeight * 0.8f, k)); }
                if (t < 0.6f) { float k = (t - 0.5f) / 0.1f; return new Vector2(TurntableRadius - 0.006f * Mathf.Sin(k * Mathf.PI * 0.5f), Mathf.Lerp(TurntableHeight * 0.8f, TurntableHeight, Mathf.Sin(k * Mathf.PI * 0.5f))); }
                return new Vector2(Mathf.Lerp(TurntableRadius - 0.006f, 0f, (t - 0.6f) / 0.4f), TurntableHeight);
            }
            var disc = new GameObject("Disc");
            disc.transform.SetParent(root, false);
            disc.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Lathe("Turntable", Profile, 64, 30);
            disc.AddComponent<MeshRenderer>().sharedMaterial = wood;
            var col = disc.AddComponent<MeshCollider>();
            col.sharedMesh = disc.GetComponent<MeshFilter>().sharedMesh;
            col.convex = true;

            var ring = new GameObject("BrassRing");
            ring.transform.SetParent(root, false);
            ring.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Lathe("Ring", t =>
            {
                float a = t * MathUtil.TwoPi;
                // Sits just clear of the disc wall: a grazing overlap would flicker like z-fighting.
                return new Vector2(TurntableRadius + 0.0032f + Mathf.Cos(a) * 0.0028f, TurntableHeight * 0.5f + Mathf.Sin(a) * 0.0028f);
            }, 64, 10);
            ring.AddComponent<MeshRenderer>().sharedMaterial = brass;
        }

        void BuildStump(Transform root)
        {
            var bark = PumpkinAssets.NewMaterial("PumpkinCarving/EnvLit", "StumpBark");
            bark.SetColor("_BaseColor", new Color(0.30f, 0.21f, 0.14f));
            bark.SetFloat("_Pattern", 3);
            bark.SetFloat("_PatternScale", 1.4f);
            bark.SetFloat("_Rough", 0.9f);
            var top = PumpkinAssets.NewMaterial("PumpkinCarving/EnvLit", "StumpTop");
            top.SetColor("_BaseColor", new Color(0.62f, 0.45f, 0.28f));
            top.SetFloat("_Pattern", 9);
            top.SetFloat("_PatternScale", 0.6f);
            top.SetFloat("_Rough", 0.8f);

            // Unit-height stump, scaled in Y to the pedestal height.
            Vector2 Profile(float t)
            {
                float y = t;
                float r = 0.19f + 0.09f * Mathf.Exp(-y * 9f);
                return new Vector2(r, y);
            }
            float Roots(float u, float v)
            {
                float a = u * MathUtil.TwoPi;
                float roots = Mathf.Pow(Mathf.Abs(Mathf.Sin(a * 2.5f + 0.4f)), 6f) * Mathf.Exp(-v * 7f) * 0.45f;
                float lumps = 0.04f * Mathf.Sin(a * 7f + v * 3f) + 0.03f * Mathf.Sin(a * 13f - v * 5f);
                return 1f + roots + lumps;
            }
            var body = new GameObject("StumpBody");
            body.transform.SetParent(root, false);
            body.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Lathe("Stump", Profile, 48, 24, null, Roots);
            var mr = body.AddComponent<MeshRenderer>();
            mr.sharedMaterial = bark;

            var cap = new GameObject("StumpTop");
            cap.transform.SetParent(root, false);
            cap.transform.localPosition = new Vector3(0, 1f, 0);
            cap.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Disc("StumpCap", 0.195f, 48, Color.white);
            cap.AddComponent<MeshRenderer>().sharedMaterial = top;
        }

        void BuildRiser(Transform root)
        {
            var wood = PumpkinAssets.NewMaterial("PumpkinCarving/EnvLit", "RiserWood");
            wood.SetColor("_BaseColor", new Color(0.46f, 0.28f, 0.15f));
            wood.SetFloat("_Pattern", 9);
            wood.SetFloat("_PatternScale", 0.8f);
            wood.SetFloat("_Rough", 0.55f);
            // Unit height, scaled in Y: a foot, a slim waist and a top plate under the turntable.
            Vector2 Profile(float t)
            {
                if (t < 0.15f) return new Vector2(Mathf.Lerp(0f, 0.15f, t / 0.15f), 0f);
                if (t < 0.85f)
                {
                    float y = (t - 0.15f) / 0.7f;
                    float r = Mathf.Lerp(0.15f, 0.11f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(y * 3f))) + (y > 0.66f ? Mathf.SmoothStep(0f, 1f, (y - 0.66f) / 0.34f) * 0.05f : 0f);
                    return new Vector2(r, y);
                }
                return new Vector2(Mathf.Lerp(0.16f, 0f, (t - 0.85f) / 0.15f), 1f);
            }
            var body = new GameObject("RiserBody");
            body.transform.SetParent(root, false);
            body.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Lathe("Riser", Profile, 48, 24);
            body.AddComponent<MeshRenderer>().sharedMaterial = wood;
            root.gameObject.SetActive(false);
        }

        /// <summary>height = 0 means the turntable sits directly on the surface.</summary>
        public void SetPedestal(float height, bool realSurface)
        {
            PedestalHeight = height;
            OnRealSurface = realSurface;
            ApplyStand();
            Turntable.localPosition = new Vector3(0, height, 0);
            if (Pumpkin != null) PositionPumpkin();
        }

        bool m_VirtualSupport;

        /// <summary>
        /// In the immersive world the real table is hidden, so the stump grows down to the floor
        /// instead of leaving the turntable floating at table height.
        /// </summary>
        public void SetVirtualSupport(bool on)
        {
            m_VirtualSupport = on;
            ApplyStand();
        }

        void ApplyStand()
        {
            float below = m_VirtualSupport ? Mathf.Max(0f, transform.position.y) : 0f;
            float h = PedestalHeight + below;
            // A raised platform on a real table stands on a riser; on the floor (or in the Hollow,
            // where the table is out of sight) on the stump.
            bool riser = !m_VirtualSupport && transform.position.y >= 0.3f;
            m_Stand.gameObject.SetActive(!riser && h > 0.05f);
            m_Stand.localPosition = new Vector3(0f, -below, 0f);
            m_Stand.localScale = new Vector3(1f, Mathf.Max(0.01f, h), 1f);
            m_Riser.gameObject.SetActive(riser && h > 0.008f);
            m_Riser.localScale = new Vector3(1f, Mathf.Max(0.005f, h), 1f);
        }

        public void SetShadowCatcher(bool on) => m_ShadowCatcher.SetActive(on);

        public int Seed => m_Seed;

        public Pumpkin SpawnPumpkin(int? seed = null, PumpkinKind kind = PumpkinKind.Classic)
        {
            if (Pumpkin != null)
            {
                Carver?.ResetLid();
                Destroy(Pumpkin.gameObject);
            }
            m_Seed = seed ?? (m_Seed + 13);
            var p = PumpkinVariety.Params(kind, m_Seed);
            Pumpkin = Pumpkin.Create("Pumpkin", p, true, 2, Turntable);
            PumpkinVariety.Apply(Pumpkin, kind);
            Carver = Pumpkin.gameObject.AddComponent<PumpkinCarver>();
            Carver.LidRestParent = Turntable;
            PositionPumpkin();
            if (Pumpkin.ShellCollider != null) Physics.IgnoreCollision(Pumpkin.ShellCollider, m_Support);
            PumpkinSpawned?.Invoke(Pumpkin);
            return Pumpkin;
        }

        void PositionPumpkin()
        {
            Pumpkin.transform.localPosition = new Vector3(0, TurntableHeight + Pumpkin.BottomOffset - 0.002f, 0);
            Pumpkin.transform.localRotation = Quaternion.Euler(0, 0, 0);
        }

        /// <summary>World height of the pumpkin's centre.</summary>
        public Vector3 PumpkinCenter => Pumpkin != null ? Pumpkin.transform.position : Turntable.position;

        // ---- Spinning --------------------------------------------------------------------------------

        public void Nudge(float degPerSecond) => m_SpinVelocity += degPerSecond;

        void HoldTurn(float dir, float dt)
        {
            if (Busy) return;
            // Starts slow for fine adjustments and speeds up the longer you hold.
            m_HoldTime += dt;
            float speed = Mathf.Lerp(18f, 75f, Mathf.Clamp01((m_HoldTime - 0.25f) / 1.2f));
            m_SpinVelocity = 0f;
            m_Spin += dir * speed * dt;
            if (Pumpkin != null && Time.frameCount % 20 == 0) AudioDirector.Instance?.Play(Sfx.Snap, Turntable.position, 1.4f, 0.12f);
        }

        void UpdateTurnButtons()
        {
            bool show = TurnButtonsVisible && !Busy && Pumpkin != null;
            if (m_TurnLeft.gameObject.activeSelf != show)
            {
                m_TurnLeft.gameObject.SetActive(show);
                m_TurnRight.gameObject.SetActive(show);
            }
            if (!m_TurnLeft.Held && !m_TurnRight.Held) m_HoldTime = 0f;
            if (!show) { m_TurnPlaced = false; return; }
            var cam = InputHub.Instance != null ? InputHub.Instance.Head : Camera.main;
            if (cam == null) return;
            var head = cam.transform.position;
            var c = Turntable.position;
            var to = head - c;
            to.y = 0f;
            to = to.sqrMagnitude > 1e-4f ? to.normalized : -transform.forward;
            var right = Vector3.Cross(Vector3.up, -to);
            float y = Turntable.position.y + TurntableHeight * 0.55f;
            var front = c + to * (TurntableRadius + 0.03f);
            front.y = y;
            for (int i = 0; i < 2; i++)
            {
                var b = i == 0 ? m_TurnLeft : m_TurnRight;
                var pos = front + right * (i == 0 ? -0.075f : 0.075f);
                var rot = Quaternion.LookRotation(pos - head, Vector3.up);
                var t = b.transform;
                if (!m_TurnPlaced) t.SetPositionAndRotation(pos, rot);
                else
                {
                    // Only re-settle when you've walked round, not with every small head movement.
                    float k = MathUtil.Damp(5f, Time.deltaTime);
                    t.SetPositionAndRotation(Vector3.Lerp(t.position, pos, k), Quaternion.Slerp(t.rotation, rot, k));
                }
            }
            m_TurnPlaced = true;
        }

        public void SpinTo(float yaw) => m_Spin = yaw;

        void Update()
        {
            if (m_VirtualSupport) ApplyStand();
            if (m_SpinPointer == null)
            {
                m_Spin += m_SpinVelocity * Time.deltaTime;
                m_SpinVelocity *= Mathf.Exp(-Time.deltaTime * 2.2f);
                if (Mathf.Abs(m_SpinVelocity) < 0.5f) m_SpinVelocity = 0f;
            }
            Turntable.localRotation = Quaternion.Euler(0, m_Spin, 0);
            UpdateTurnButtons();

            if (m_Anchor != null && Time.time > m_AnchorCheck)
            {
                m_AnchorCheck = Time.time + 0.25f;
                var platform = InputHub.Instance?.Platform;
                if (platform != null && !Busy && platform.TryLocateAnchor(m_Anchor, out var pose))
                {
                    // Some runtimes (e.g. the emulator) settle an anchor a moment after creating it;
                    // wait until the located pose is steady before binding to it.
                    bool steady = Vector3.Distance(pose.position, m_LastAnchorPose.position) < 0.01f
                                  && Quaternion.Angle(pose.rotation, m_LastAnchorPose.rotation) < 1f;
                    m_LastAnchorPose = pose;
                    m_AnchorStable = steady ? m_AnchorStable + 1 : 0;
                    if (!m_AnchorBound && m_AnchorStable < 4) { }
                    else if (!m_AnchorBound)
                    {
                        // Attach relative to the anchor's first located pose. This keeps us exactly
                        // where we were placed even if the runtime reports anchors in a slightly
                        // different convention, and follows any later relocalisation.
                        var inv = Quaternion.Inverse(pose.rotation);
                        m_BenchInAnchor = new Pose(inv * (transform.position - pose.position), inv * transform.rotation);
                        m_AnchorBound = true;
                    }
                    else
                    {
                        var targetPos = pose.position + pose.rotation * m_BenchInAnchor.position;
                        var targetRot = pose.rotation * m_BenchInAnchor.rotation;
                        // Upright only: anchors never tilt the carving station.
                        targetRot = Quaternion.Euler(0f, targetRot.eulerAngles.y, 0f);
                        float dp = Vector3.Distance(transform.position, targetPos);
                        float da = Quaternion.Angle(transform.rotation, targetRot);
                        if (dp > 0.12f || da > 12f)
                        {
                            // Implausible jump: ignore it, and stop trusting an anchor that keeps doing it
                            // (tracking already keeps the station world-locked within a session).
                            if (++m_AnchorGlitches >= 3)
                            {
                                Debug.Log($"[Workbench] Anchor unstable on this runtime (dp={dp:F2} da={da:F1}); staying world-locked.");
                                ReleaseAnchor();
                            }
                        }
                        else if (dp > 0.008f || da > 1f)
                        {
                            transform.SetPositionAndRotation(Vector3.Lerp(transform.position, targetPos, 0.35f),
                                Quaternion.Slerp(transform.rotation, targetRot, 0.35f));
                        }
                    }
                }
            }

            UpdateBlobs();
        }

        static readonly Vector4[] s_Blobs = new Vector4[8];
        void UpdateBlobs()
        {
            // Contact shadows for the receivers: pumpkin and pedestal footprint.
            int n = 0;
            if (Pumpkin != null)
            {
                var c = Pumpkin.transform.position;
                float r = Pumpkin.Shape.Rxz * Pumpkin.transform.lossyScale.x;
                s_Blobs[n++] = new Vector4(c.x, transform.position.y + PedestalHeight + TurntableHeight, c.z, r * 0.9f);
            }
            s_Blobs[n++] = new Vector4(Turntable.position.x, transform.position.y + (PedestalHeight > 0.05f ? 0f : 0f), Turntable.position.z, PedestalHeight > 0.05f ? 0.3f : TurntableRadius + 0.03f);
            foreach (var chunk in PumpkinChunk.Live)
            {
                if (n >= 8) break;
                if (chunk == null) continue;
                var p = chunk.transform.position;
                s_Blobs[n++] = new Vector4(p.x, p.y, p.z, 0.025f);
            }
            for (int i = n; i < 8; i++) s_Blobs[i] = Vector4.zero;
            Shader.SetGlobalVectorArray("_PC_Blobs", s_Blobs);
            Shader.SetGlobalFloat("_PC_BlobCount", n);
        }

        float PointerAngle(Pointer p)
        {
            Vector3 point;
            var plane = new Plane(Vector3.up, Turntable.position + Vector3.up * TurntableHeight);
            if (p.DragFromHand)
                point = p.DragAnchor;
            else if (plane.Raycast(p.Ray, out float d))
                point = p.Ray.GetPoint(d);
            else
                point = p.DragAnchor;
            var local = point - Turntable.position;
            return Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
        }

        public void OnHover(Pointer p, in RaycastHit hit) { }
        public void OnHoverExit(Pointer p) { }

        public void OnSelect(Pointer p, in RaycastHit hit)
        {
            if (Busy || hit.collider == null || !hit.collider.transform.IsChildOf(Turntable)) return;
            m_SpinPointer = p;
            m_SpinStartAngle = m_Spin;
            m_SpinStartPointerAngle = PointerAngle(p);
            m_LastAngle = m_Spin;
            m_LastTime = Time.time;
            m_SpinVelocity = 0f;
            AudioDirector.Instance?.Play(Sfx.Snap, Turntable.position, 0.8f, 0.4f);
        }

        public void OnDrag(Pointer p)
        {
            if (p != m_SpinPointer) return;
            float a = PointerAngle(p);
            float target = m_SpinStartAngle + Mathf.DeltaAngle(m_SpinStartPointerAngle, a) * (p.DragFromHand ? 2.5f : 1f);
            float dt = Mathf.Max(Time.time - m_LastTime, 1e-3f);
            m_SpinVelocity = Mathf.Lerp(m_SpinVelocity, Mathf.DeltaAngle(m_LastAngle, target) / dt, 0.3f);
            m_LastAngle = target;
            m_LastTime = Time.time;
            m_Spin = target;
        }

        public void OnRelease(Pointer p)
        {
            if (p == m_SpinPointer) m_SpinPointer = null;
        }

        // ---- Placement & anchoring --------------------------------------------------------------------

        /// <summary>True once the user has put the station somewhere themselves (not the automatic start spot).</summary>
        public bool PlacedByUser { get; private set; }

        public void PlaceAt(Vector3 position, Quaternion yaw, float pedestal, bool realSurface, bool animate)
        {
            if (animate) PlacedByUser = true;
            if (animate) StartCoroutine(DropTo(position, yaw, pedestal, realSurface));
            else
            {
                transform.SetPositionAndRotation(position, yaw);
                SetPedestal(pedestal, realSurface);
            }
            CreateAnchor();
        }

        IEnumerator DropTo(Vector3 position, Quaternion yaw, float pedestal, bool realSurface)
        {
            Busy = true;
            SetPedestal(pedestal, realSurface);
            Vector3 start = position + Vector3.up * 0.35f;
            transform.SetPositionAndRotation(start, yaw);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.45f)
            {
                float e = t * t;
                transform.position = Vector3.Lerp(start, position, e);
                yield return null;
            }
            transform.position = position;
            AudioDirector.Instance?.Play(Sfx.Thunk, position, 0.75f);
            CarveFX.Instance?.Smoke(position + Vector3.up * 0.02f, 10);
            // Squash and stretch on landing.
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.5f)
            {
                float s = 1f + Mathf.Sin(t * Mathf.PI * 3f) * 0.08f * (1f - t);
                Turntable.localScale = new Vector3(1f / Mathf.Sqrt(s), s, 1f / Mathf.Sqrt(s));
                yield return null;
            }
            Turntable.localScale = Vector3.one;
            Busy = false;
        }

        /// <summary>Stop following the anchor (while the station is being moved).</summary>
        public void ReleaseAnchor()
        {
            var platform = InputHub.Instance?.Platform;
            if (m_Anchor != null && platform != null) platform.DestroyAnchor(m_Anchor);
            m_Anchor = null;
            m_AnchorBound = false;
            m_AnchorStable = 0;
            m_AnchorGen++;
        }

        void CreateAnchor()
        {
            var platform = InputHub.Instance?.Platform;
            if (platform == null || !platform.AnchorsSupported) return;
            if (m_Anchor != null) platform.DestroyAnchor(m_Anchor);
            m_Anchor = null;
            m_AnchorBound = false;
            m_AnchorStable = 0;
            m_AnchorGlitches = 0;
            m_LastAnchorPose = default;
            int gen = ++m_AnchorGen;
            platform.CreateAnchor(new Pose(transform.position, transform.rotation), a =>
            {
                if (gen == m_AnchorGen) m_Anchor = a;
                else if (a != null) platform.DestroyAnchor(a);
            });
        }

        // ---- Light up ------------------------------------------------------------------------------------

        /// <summary>
        /// The classic ritual: cut a zig-zag lid around the stem (if there isn't one), lift it, lower
        /// a candle in, strike a light, and set the lid back on.
        /// </summary>
        public IEnumerator LightUp(CarvingController ctrl, AutoCarver auto)
        {
            if (Pumpkin == null || Busy) yield break;
            Busy = true;
            ctrl.Locked = true;
            var candle = Pumpkin.Candle;
            if (candle.Lit)
            {
                Busy = false;
                ctrl.Locked = false;
                yield break;
            }

            if (Carver.Lid == null)
            {
                // Spin so the lid cut is visible, then cut it.
                yield return auto.CutLid(Pumpkin);
                float wait = 0f;
                while (Carver.Lid == null && wait < 3f) { wait += Time.deltaTime; yield return null; }
            }
            else if (Carver.LidOn)
            {
                yield return Carver.LiftLid(0.16f, 0.7f);
            }

            // Lower the candle in from above.
            var ct = candle.transform;
            Vector3 home = ct.localPosition;
            Vector3 above = home + Vector3.up * (0.45f / Mathf.Max(0.01f, Pumpkin.transform.lossyScale.y));
            ct.localPosition = above;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 1.0f)
            {
                ct.localPosition = Vector3.Lerp(above, home, MathUtil.EaseOutCubic(t));
                yield return null;
            }
            ct.localPosition = home;
            yield return new WaitForSeconds(0.25f);

            AudioDirector.Instance?.Play(Sfx.Ignite, candle.FlamePosition);
            candle.SetLit(true);
            CarveFX.Instance?.Sparkle(candle.FlamePosition, 16);
            AudioDirector.Instance?.SetLoop(Loop.Crackle, 0.35f, candle.FlamePosition);
            yield return new WaitForSeconds(0.8f);

            if (Carver.Lid != null) yield return Carver.SeatLid(0.8f);
            ctrl.Locked = false;
            Busy = false;
        }

        public void BlowOut()
        {
            if (Pumpkin == null || !Pumpkin.Candle.Lit) return;
            var pos = Pumpkin.Candle.FlamePosition;
            Pumpkin.Candle.Gust(1f);
            Pumpkin.Candle.SetLit(false);
            AudioDirector.Instance?.Play(Sfx.BlowOut, pos);
            AudioDirector.Instance?.SetLoop(Loop.Crackle, 0f);
            CarveFX.Instance?.Smoke(pos + Vector3.up * 0.02f, 14);
        }
    }
}
