using System.Collections.Generic;
using UnityEngine;

namespace PumpkinCarving
{
    public enum ToolHold { None, Handle, Head }

    /// <summary>
    /// A carving tool you can pick up. It floats: it rests on the rack, stays in the air where you
    /// let go of it, and never follows your hand on its own.
    ///  - Pinch it anywhere (blade or handle, a generous reach) and it's yours to use, held just as
    ///    you took it (it never jumps or turns in your hand).
    ///  - Let go with its tip at the pumpkin and it parks there, pointing in; the marked region it's
    ///    parked in glows (and a parked tool keeps to that region when you pick it up again).
    /// A ray pinch on a tool from afar brings it to your hand; on the emulator a click picks it as
    /// the tool the cursor carves with.
    /// </summary>
    public sealed class FloatingTool : MonoBehaviour, IPointerTarget
    {
        public CarveTool Tool { get; private set; }
        public ToolRack Rack { get; private set; }
        public Pointer HeldBy { get; private set; }
        public ToolHold Hold { get; private set; }
        public bool Docked { get; private set; } = true;
        public bool Parked { get; private set; }
        public Vector2 ParkUV { get; private set; }
        public int ParkRegion { get; private set; }
        public bool Precision { get; private set; }
        public int Priority => 8;

        GameObject m_Model;
        float m_Size = -1f;
        StampShape m_Stamp;
        string m_Text;
        /// <summary>Gliding back to its slot after being let go over the tray.</summary>
        public bool Returning { get; set; }
        Pose m_LastDrawn;
        bool m_WasStuck;
        float m_Rejoin = 1f;
        Pose m_Offset;              // tool pose in the grab frame
        Pose m_StartTool, m_StartGrab;
        Vector3 m_ParkPoint;
        float m_FlyIn = 1f;
        Pose m_FlyFrom;
        readonly OneEuro3 m_Filter = new OneEuro3(2.4f, 9f);
        Quaternion m_SmoothRot;
        bool m_HasSmooth;
        float m_Hover, m_Phase;
        UISurface m_Glow;
        CapsuleCollider m_Collider;

        public static FloatingTool Create(ToolRack rack, CarveTool tool)
        {
            var go = new GameObject("FloatingTool_" + tool);
            go.transform.SetParent(rack.transform, false);
            var t = go.AddComponent<FloatingTool>();
            t.Rack = rack;
            t.Tool = tool;
            t.m_Phase = Random.value * 10f;
            t.m_Collider = go.AddComponent<CapsuleCollider>();
            t.m_Collider.direction = 2;
            t.m_Collider.isTrigger = true;
            t.Rebuild(1f, StampShape.Star, null);
            return t;
        }

        /// <summary>Length from the tip to the end of the handle (m).</summary>
        public float Length => CarveTools.Get(Tool).HeadLength * Mathf.Max(m_Size, 0.5f) + CarveTools.Get(Tool).HandleLength;
        float HeadReach => Mathf.Max(CarveTools.Get(Tool).HeadLength * Mathf.Max(m_Size, 0.5f), 0.025f);

        float m_DockScale = 1f;

        public void Rebuild(float size, StampShape stamp, string text)
        {
            if (Tool != CarveTool.Stamp) { stamp = StampShape.Star; text = null; }
            if (Mathf.Approximately(size, m_Size) && stamp == m_Stamp && text == m_Text && m_Model != null) return;
            m_Size = size;
            m_Stamp = stamp;
            m_Text = text;
            if (m_Model != null) Destroy(m_Model);
            m_Model = CarveTools.BuildModel(Tool, stamp, transform, size, text);
            // A word's cutter is wide: on the tray it's shown small enough to fit its slot.
            m_DockScale = 1f;
            if (Tool == CarveTool.Stamp)
            {
                var b = new Bounds();
                bool any = false;
                foreach (var r in m_Model.GetComponentsInChildren<Renderer>())
                {
                    if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
                }
                if (any) m_DockScale = Mathf.Min(1f, 0.055f / Mathf.Max(0.001f, Mathf.Max(b.size.x, b.size.y)));
            }
            float len = Length;
            m_Collider.radius = Tool == CarveTool.Stamp ? 0.03f * size : 0.022f;
            m_Collider.height = len + 0.02f;
            m_Collider.center = new Vector3(0f, 0f, -len / 2f);
        }

        /// <summary>Where a grab point is along this tool: its head or its handle (or neither, with distance).</summary>
        public ToolHold PartAt(Vector3 world, out float distance)
        {
            var q = Quaternion.Inverse(transform.rotation) * (world - transform.position);
            float r = new Vector2(q.x, q.y).magnitude;
            float z = -q.z; // distance back from the tip
            float len = Length;
            float along = z < 0f ? -z : z > len ? z - len : 0f;
            distance = Mathf.Sqrt(r * r + along * along);
            // A generous reach: a pinch near any part of the tool takes it.
            float reach = Tool == CarveTool.Stamp ? 0.06f : 0.045f;
            if (distance > reach) return ToolHold.None;
            return z < HeadReach ? ToolHold.Head : ToolHold.Handle;
        }

        // ---- Holding ---------------------------------------------------------------------------------

        public void Grab(Pointer p, ToolHold part, bool flyIn)
        {
            HeldBy = p;
            // However it was taken (blade or handle), it's used the same way.
            Hold = ToolHold.Handle;
            Docked = false;
            Returning = false;
            var grab = GrabPose(p);
            if (flyIn)
            {
                // Brought to your hand from afar: handle in your pinch, pointing where your hand does.
                float grip = HeadReach + 0.03f;
                m_Offset = new Pose(new Vector3(0f, -0.01f, grip), Quaternion.Euler(20f, 0f, 0f));
                m_FlyFrom = new Pose(transform.position, transform.rotation);
                m_FlyIn = 0f;
                m_FlyTime = 0.25f;
            }
            else
            {
                // Taken as it lies, however you hold it: it doesn't jump or turn in your hand.
                var inv = Quaternion.Inverse(grab.rotation);
                m_Offset = new Pose(inv * (transform.position - grab.position), inv * transform.rotation);
                m_FlyIn = 1f;
            }
            Precision = false;
            // A tool picked up off the pumpkin keeps to the region it was parked in.
            if (!Parked) ParkRegion = 0;
            Parked = false;
            m_StartTool = new Pose(transform.position, transform.rotation);
            m_StartGrab = grab;
            m_HasSmooth = false;
            AudioDirector.Instance?.Play(Sfx.Snap, transform.position, 1.1f, 0.35f);
            InputHub.Instance?.Platform?.Haptic(p.IsRight, 0.3f, 0.03f);
        }

        float m_FlyTime = 0.25f;

        public void Release()
        {
            var p = HeldBy;
            var part = Hold;
            HeldBy = null;
            Hold = ToolHold.None;
            Precision = false;
            var pk = CarvingController.Instance != null ? CarvingController.Instance.Target : null;
            if (pk == null) { Rack.Dock(this); return; }
            var spec = CarveTools.Get(Tool);
            var middle = transform.position - transform.forward * ((spec.HeadLength + spec.HandleLength) * 0.5f * m_Size);
            float pen = pk.Penetration(transform.position, out var uv);
            float toPumpkin = (transform.position - pk.transform.position).magnitude;
            if (pen > -0.02f && pen < pk.Shape.Thickness * pk.transform.lossyScale.x + 0.02f)
            {
                // Parked on the pumpkin: tip just off the skin, pointing in.
                var n = pk.SurfaceNormal(uv);
                var axis = transform.forward;
                if (Vector3.Dot(axis, -n) < 0.35f) axis = Vector3.Slerp(axis, -n, 0.6f).normalized;
                var tip = pk.SurfacePoint(uv) - axis * 0.004f;
                transform.SetPositionAndRotation(tip, Quaternion.LookRotation(axis, transform.up));
                Parked = true;
                ParkUV = uv;
                m_ParkPoint = pk.SurfacePoint(uv);
                var regions = CarvingController.Instance.Regions;
                ParkRegion = 0;
                if (regions != null && regions.HasRegions)
                {
                    ParkRegion = regions.RegionAt(uv);
                    if (ParkRegion == 0 && regions.Nearest(uv, 0.012f, 0, out _, out int near, out _)) ParkRegion = near;
                }
                AudioDirector.Instance?.Play(Sfx.Thunk, tip, 1.7f, 0.3f);
            }
            else if (Rack.OverTray(transform.position) || Rack.OverTray(middle) || (p != null && Rack.OverTray(p.GrabPoint)))
            {
                // Let go over the tray (or just beside it): it snaps back into its slot.
                Rack.Dock(this);
                Returning = true;
                AudioDirector.Instance?.Play(Sfx.Snap, transform.position, 0.9f, 0.4f);
                if (p != null) InputHub.Instance?.Platform?.Haptic(p.IsRight, 0.25f, 0.03f);
                return;
            }
            else if (toPumpkin > 0.65f)
            {
                Rack.Dock(this);
            }
            if (p != null) InputHub.Instance?.Platform?.Haptic(p.IsRight, 0.15f, 0.02f);
        }

        public void SetDocked() { Docked = true; Parked = false; ParkRegion = 0; HeldBy = null; Hold = ToolHold.None; m_FlyIn = 1f; }
        public void SetFloating() { Docked = false; Parked = false; }

        static Pose GrabPose(Pointer p) => new Pose(p.GrabPoint, p.GrabRotation);

        /// <summary>Follows the hand that holds it (called before carving each frame).</summary>
        public void UpdateHeld(float dt)
        {
            if (HeldBy == null) return;
            var grab = GrabPose(HeldBy);
            Vector3 pos;
            Quaternion rot;
            if (Precision)
            {
                // Scaled-down motion from where you picked it up, and never far from where it was parked.
                var turn = grab.rotation * Quaternion.Inverse(m_StartGrab.rotation);
                rot = turn * m_StartTool.rotation;
                pos = m_StartTool.position + (grab.position - m_StartGrab.position) * 0.6f;
                var off = pos - m_ParkPoint;
                if (off.magnitude > 0.045f) pos = m_ParkPoint + off.normalized * 0.045f;
            }
            else
            {
                pos = grab.position + grab.rotation * m_Offset.position;
                rot = grab.rotation * m_Offset.rotation;
            }
            if (m_FlyIn < 1f)
            {
                m_FlyIn = Mathf.Min(1f, m_FlyIn + dt / m_FlyTime);
                float e = MathUtil.EaseOutCubic(m_FlyIn);
                pos = Vector3.Lerp(m_FlyFrom.position, pos, e);
                rot = Quaternion.Slerp(m_FlyFrom.rotation, rot, e);
                m_HasSmooth = false;
            }
            // Smoothed: steady when you hold still, responsive when you move.
            var fp = m_Filter.Filter(pos, dt);
            if (!m_HasSmooth) { m_SmoothRot = rot; m_HasSmooth = true; fp = pos; m_Filter.Reset(); m_Filter.Filter(pos, dt); }
            float angSpeed = Quaternion.Angle(m_SmoothRot, rot) / Mathf.Max(dt, 1e-3f);
            m_SmoothRot = Quaternion.Slerp(m_SmoothRot, rot, 1f - Mathf.Exp(-dt / Mathf.Lerp(0.06f, 0.015f, Mathf.InverseLerp(30f, 300f, angSpeed))));
            transform.SetPositionAndRotation(fp, m_SmoothRot);
        }

        public bool FlyingIn => m_FlyIn < 1f;

        /// <summary>
        /// Moves the model to where it is drawn: where the tool is working (or backing out) while it
        /// does, else in the hand, gliding back there once it's done. Highlight plates are a tray
        /// thing: only on docked tools, and none while any tool is in a hand.
        /// </summary>
        public void Present(Pose? stuck, bool selected, bool anyHeld)
        {
            if (m_Model == null) return;
            var t = m_Model.transform;
            float scale = Docked && HeldBy == null ? m_DockScale : 1f;
            t.localScale = Vector3.MoveTowards(t.localScale, Vector3.one * scale, Time.deltaTime * 4f);
            if (stuck.HasValue)
            {
                t.SetPositionAndRotation(stuck.Value.position, stuck.Value.rotation);
                m_LastDrawn = stuck.Value;
                m_WasStuck = true;
            }
            else
            {
                if (m_WasStuck) { m_WasStuck = false; m_Rejoin = 0f; }
                // Resting tools breathe a little so they read as floating.
                float bob = HeldBy == null && !Parked && !Docked ? Mathf.Sin(Time.time * 1.3f + m_Phase) * 0.002f : 0f;
                var pos = transform.position + Vector3.up * bob;
                var rot = transform.rotation;
                if (m_Rejoin < 1f && HeldBy != null)
                {
                    m_Rejoin = Mathf.Min(1f, m_Rejoin + Time.deltaTime / 0.15f);
                    float e = MathUtil.EaseOutCubic(m_Rejoin);
                    pos = Vector3.Lerp(m_LastDrawn.position, pos, e);
                    rot = Quaternion.Slerp(m_LastDrawn.rotation, rot, e);
                }
                else m_Rejoin = 1f;
                t.SetPositionAndRotation(pos, rot);
            }
            if (anyHeld || !Docked) { selected = false; m_Hover = 0f; }
            float target = selected || m_Hover > 0f ? 1f : 0f;
            m_Hover = Mathf.MoveTowards(m_Hover, 0f, Time.deltaTime * 4f);
            if (m_Glow == null)
            {
                m_Glow = UISurface.Create(transform, "SelectGlow", new Vector2(0.02f, Length), 0.01f, 0);
                m_Glow.Top = m_Glow.Bottom = new Color(1f, 0.6f, 0.2f, 0f);
                m_Glow.Rim = new Color(0, 0, 0, 0);
                m_Glow.GlowWidth = 0.008f;
            }
            m_Glow.transform.localPosition = new Vector3(0f, -0.006f, -Length / 2f);
            m_Glow.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            m_Glow.Glow = new Color(1f, 0.6f, 0.2f, 0.5f * target);
            m_Glow.SetVisible(target > 0.01f && HeldBy == null && Docked);
            m_Glow.Apply();
        }

        public void OnHover(Pointer p, in RaycastHit hit) { if (Docked && (Rack == null || !Rack.IsHolding(p))) m_Hover = 1f; }
        public void OnHoverExit(Pointer p) { }
        public void OnSelect(Pointer p, in RaycastHit hit) => Rack.OnRaySelect(this, p);
        public void OnDrag(Pointer p) { }
        public void OnRelease(Pointer p) { }
    }

    /// <summary>
    /// The tool rack: a little wooden tray beside the turntable on your right, under the panel,
    /// where the tools rest, handles towards you. Grabs the tools for pinching hands and
    /// controllers, hands the held ones to the carving controller, and lights up the marked region
    /// a tool is being placed at.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class ToolRack : MonoBehaviour
    {
        public static ToolRack Instance { get; private set; }

        readonly List<FloatingTool> m_Tools = new List<FloatingTool>();
        PumpkinApp m_App;
        Transform m_Tray;
        bool m_Placed;
        float m_Visible = 1f;
        public bool Shown { get; set; } = true;
        /// <summary>The region a tool is being placed near (0 none), and how much it glows.</summary>
        public int HintRegion { get; private set; }
        public float HintAmount { get; private set; }
        public IReadOnlyList<FloatingTool> Tools => m_Tools;
        public Transform Tray => m_Tray;

        public static ToolRack Create(PumpkinApp app)
        {
            var go = new GameObject("ToolRack");
            go.transform.SetParent(app.transform, false);
            var r = go.AddComponent<ToolRack>();
            r.m_App = app;
            r.Build();
            Instance = r;
            return r;
        }

        void Build()
        {
            m_Tray = new GameObject("Tray").transform;
            m_Tray.SetParent(transform, false);
            var wood = PumpkinAssets.NewMaterial("PumpkinCarving/EnvLit", "RackWood");
            wood.SetColor("_BaseColor", new Color(0.5f, 0.31f, 0.17f));
            wood.SetFloat("_Pattern", 9);
            wood.SetFloat("_Rough", 0.55f);
            var b = new MeshBuilder();
            ProcMesh.AddRoundedBox(b, new Vector3(0f, -0.006f, 0f), new Vector3(0.32f, 0.012f, 0.13f), 0.005f, Quaternion.identity, Color.white);
            // A low lip at the front so the handles look supported.
            ProcMesh.AddRoundedBox(b, new Vector3(0f, 0.002f, -0.06f), new Vector3(0.32f, 0.012f, 0.012f), 0.004f, Quaternion.identity, Color.white);
            var tray = new GameObject("TrayMesh");
            tray.transform.SetParent(m_Tray, false);
            tray.AddComponent<MeshFilter>().sharedMesh = b.ToMesh("ToolTray");
            tray.AddComponent<MeshRenderer>().sharedMaterial = wood;
            foreach (var spec in CarveTools.All)
            {
                var t = FloatingTool.Create(this, spec.Id);
                m_Tools.Add(t);
            }
            foreach (var t in m_Tools) Dock(t, true);
        }

        Pose SlotPose(FloatingTool t)
        {
            int i = m_Tools.IndexOf(t);
            float x = -0.135f + i * (0.27f / Mathf.Max(1, m_Tools.Count - 1));
            // Lying on the tray, tip away from you, handle over the front lip.
            float lift = t.Tool == CarveTool.Stamp ? 0.012f : 0.011f;
            var local = new Vector3(x, lift, t.Tool == CarveTool.Stamp ? 0.0f : 0.055f);
            return new Pose(m_Tray.TransformPoint(local), m_Tray.rotation * (t.Tool == CarveTool.Stamp ? Quaternion.Euler(-90f, 0f, 0f) : Quaternion.identity));
        }

        public void Dock(FloatingTool t, bool instant = false)
        {
            t.SetDocked();
            t.Returning = !instant;
            if (instant)
            {
                var pose = SlotPose(t);
                t.transform.SetPositionAndRotation(pose.position, pose.rotation);
            }
        }

        /// <summary>
        /// Over the tray, or within a hand's width of it (less on the pumpkin's side): a tool let go
        /// here goes back in its slot.
        /// </summary>
        public bool OverTray(Vector3 world)
        {
            if (m_Tray == null || !m_Tray.gameObject.activeInHierarchy) return false;
            var l = m_Tray.InverseTransformPoint(world);
            return l.x > -0.16f - 0.02f && l.x < 0.16f + 0.08f && l.z > -0.065f - 0.08f && l.z < 0.065f + 0.07f && l.y > -0.05f && l.y < 0.2f;
        }

        public void ReturnAll()
        {
            foreach (var t in m_Tools) if (t.HeldBy == null) Dock(t);
        }

        /// <summary>Brings a tool to float in front of you beside the pumpkin, ready to grab.</summary>
        public void Summon(CarveTool tool)
        {
            var t = m_Tools.Find(x => x.Tool == tool);
            if (t == null || t.HeldBy != null || m_App.Bench == null) return;
            var head = m_App.Head.transform.position;
            var c = m_App.Bench.PumpkinCenter;
            var to = head - c;
            to.y = 0f;
            to = to.sqrMagnitude > 1e-4f ? to.normalized : -m_App.Bench.transform.forward;
            var right = Vector3.Cross(Vector3.up, -to);
            float r = m_App.Bench.Pumpkin != null ? m_App.Bench.Pumpkin.Shape.Rxz : 0.15f;
            var tip = c + to * (r + 0.09f) + right * 0.06f + Vector3.up * 0.03f;
            var dir = (c - tip).normalized;
            t.transform.SetPositionAndRotation(tip, Quaternion.LookRotation(dir, Vector3.up));
            t.SetFloating();
            AudioDirector.Instance?.Play(Sfx.Sparkle, tip, 1.2f, 0.4f);
            CarveFX.Instance?.Sparkle(tip, 6);
        }

        public bool IsHolding(Pointer p)
        {
            foreach (var t in m_Tools) if (t.HeldBy == p) return true;
            return false;
        }

        /// <summary>
        /// InputHub asks before routing a pointer: true while it holds a tool (its pinch belongs to the
        /// tool, not to the UI).
        /// </summary>
        public bool Claim(Pointer p)
        {
            if (!Shown || !p.Active) return false;
            FloatingTool held = null;
            foreach (var t in m_Tools) if (t.HeldBy == p) { held = t; break; }
            if (held != null)
            {
                bool keep = p.Grab || (p.IsController && p.Select) || (held.FlyingIn && p.Select);
                if (!keep) { held.Release(); return false; }
                return true;
            }
            if (!p.GrabDown) return false;
            FloatingTool best = null;
            ToolHold bestPart = ToolHold.None;
            float bestD = float.MaxValue;
            foreach (var t in m_Tools)
            {
                if (t.HeldBy != null || !t.gameObject.activeInHierarchy) continue;
                var part = t.PartAt(p.GrabPoint, out float d);
                if (part != ToolHold.None && d < bestD) { best = t; bestPart = part; bestD = d; }
            }
            if (best == null) return false;
            best.Grab(p, bestPart, false);
            return true;
        }

        internal void OnRaySelect(FloatingTool t, Pointer p)
        {
            if (!Shown) return;
            if (p.HasTip && t.HeldBy == null && !IsHolding(p))
            {
                t.Grab(p, ToolHold.Handle, true);
                return;
            }
            // No hand to hold it (mouse, the emulator's stand-in hand): it becomes the cursor's tool.
            m_App.Carving.SelectTool(t.Tool);
            m_App.Panel?.RefreshAll();
            AudioDirector.Instance?.PlayUI(Sfx.Click, 1.05f, 0.5f);
        }

        /// <summary>The tools held by the handle, as carving contacts.</summary>
        public void GetContacts(List<CarvingController.Contact> into)
        {
            if (!Shown) return;
            foreach (var t in m_Tools)
            {
                if (t.HeldBy == null || t.Hold != ToolHold.Handle || t.FlyingIn) continue;
                into.Add(new CarvingController.Contact
                {
                    P = t.HeldBy, Tool = t.Tool, Tip = t.transform.position, Axis = t.transform.forward, Up = t.transform.up,
                    Region = t.ParkRegion > 0 ? t.ParkRegion : -1, Size = m_App.Carving.SizeScale, Held = t,
                });
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            foreach (var t in m_Tools)
            {
                t.Rebuild(m_App.Carving != null ? m_App.Carving.SizeScale : 1f, m_App.Carving != null ? m_App.Carving.Stamp : StampShape.Star, m_App.Carving?.StampText);
                t.UpdateHeld(dt);
            }
        }

        void LateUpdate()
        {
            bool show = Shown && m_App.Ready && m_App.Bench != null && !(m_App.Placement != null && m_App.Placement.Active);
            m_Visible = Mathf.MoveTowards(m_Visible, show ? 1f : 0f, Time.deltaTime * 4f);
            bool active = m_Visible > 0.001f;
            if (m_Tray.gameObject.activeSelf != active)
            {
                m_Tray.gameObject.SetActive(active);
                foreach (var t in m_Tools) if (t.HeldBy == null) t.gameObject.SetActive(active);
            }
            if (!active) { m_Placed = false; HintAmount = 0f; return; }
            PlaceTray();
            var ctrl = m_App.Carving;
            var pk = ctrl != null ? ctrl.Target : null;
            int hint = 0;
            float amount = 0f;
            bool anyHeld = false;
            foreach (var t in m_Tools) if (t.HeldBy != null) anyHeld = true;
            foreach (var t in m_Tools)
            {
                if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
                if (t.Docked && t.HeldBy == null)
                {
                    // Docked tools ride with the tray, exactly; one just let go glides back first.
                    var pose = SlotPose(t);
                    if (t.Returning)
                    {
                        float k = MathUtil.Damp(12f, Time.deltaTime);
                        t.transform.SetPositionAndRotation(Vector3.Lerp(t.transform.position, pose.position, k), Quaternion.Slerp(t.transform.rotation, pose.rotation, k));
                        if (Vector3.Distance(t.transform.position, pose.position) < 0.002f && Quaternion.Angle(t.transform.rotation, pose.rotation) < 1f) t.Returning = false;
                    }
                    else t.transform.SetPositionAndRotation(pose.position, pose.rotation);
                }
                Pose? stuck = null;
                if (ctrl != null && ctrl.StuckPoses.TryGetValue(t, out var sp)) stuck = sp;
                bool selected = ctrl != null && !ctrl.FingertipTools && ctrl.Tool == t.Tool && t.Docked && RayOnly();
                t.Present(stuck, selected, anyHeld);
                // Which marked region is this tool near? (Placing glows most, a parked tool a little.)
                if (pk == null || ctrl.Regions == null || !ctrl.Regions.HasRegions || t.Docked) continue;
                float strength = t.Hold == ToolHold.Head ? 1f : t.Hold == ToolHold.Handle ? 0.7f : t.Parked ? 0.45f : 0f;
                if (strength <= amount) continue;
                float pen = pk.Penetration(t.transform.position, out var uv);
                if (pen < -0.03f) continue;
                int region = t.Parked ? t.ParkRegion : ctrl.Regions.RegionAt(uv);
                if (region == 0 && ctrl.Regions.Nearest(uv, 0.015f, 0, out _, out int near, out _)) region = near;
                if (region > 0) { hint = region; amount = strength; }
            }
            HintRegion = hint;
            HintAmount = amount;
        }

        /// <summary>Nothing that could hold a tool is around (mouse, the emulator's stand-in hand).</summary>
        static bool RayOnly()
        {
            var hub = InputHub.Instance;
            if (hub == null) return true;
            foreach (var p in hub.All) if (p.Active && p.HasTip) return false;
            return true;
        }

        void PlaceTray()
        {
            var head = m_App.Head.transform.position;
            var bench = m_App.Bench;
            var c = bench.Turntable.position;
            var to = head - c;
            to.y = 0f;
            to = to.sqrMagnitude > 1e-4f ? to.normalized : -bench.transform.forward;
            var right = Vector3.Cross(Vector3.up, -to);
            var pos = c + right * (Workbench.TurntableRadius + 0.2f) + to * 0.06f;
            pos.y = c.y + Workbench.TurntableHeight + 0.03f;
            var rot = Quaternion.LookRotation(-to, Vector3.up) * Quaternion.Euler(-18f, 0f, 0f);
            if (!m_Placed || Vector3.Distance(m_Tray.position, pos) > 0.6f)
            {
                m_Tray.SetPositionAndRotation(pos, rot);
                m_Placed = true;
            }
            else
            {
                float k = MathUtil.Damp(2.5f, Time.deltaTime);
                m_Tray.SetPositionAndRotation(Vector3.Lerp(m_Tray.position, pos, k), Quaternion.Slerp(m_Tray.rotation, rot, k));
            }
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
