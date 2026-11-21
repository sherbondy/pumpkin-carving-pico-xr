using System;
using System.Collections.Generic;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>Forwards pointer-ray events on a pumpkin's shell collider to the carving controller.</summary>
    public sealed class PumpkinSurfaceTarget : MonoBehaviour, IPointerTarget
    {
        public CarvingController Controller;
        public int Priority => 0;
        public void OnHover(Pointer p, in RaycastHit hit) => Controller.OnRayHover(p, hit);
        public void OnHoverExit(Pointer p) => Controller.OnRayHoverExit(p);
        public void OnSelect(Pointer p, in RaycastHit hit) => Controller.OnRaySelect(p, hit);
        public void OnDrag(Pointer p) => Controller.OnRayDrag(p);
        public void OnRelease(Pointer p) => Controller.OnRayRelease(p);
    }

    /// <summary>How a stamp is applied: pressed in as a cut, or left as a marker-ink guide to carve by hand.</summary>
    public enum StampMode { Cut, Ink }

    /// <summary>
    /// Turns tools touching the pumpkin into carving. A tool's tip, the direction it points and its
    /// up come from wherever it is held: a floating tool in your hand (<see cref="ToolRack"/>), the
    /// fingertip itself (Fingertip mode), or a pointer's ray (mouse, emulator). Every tool works
    /// in 3D, in the pumpkin's carve volume, so the angle you hold it at is the angle it cuts.
    ///
    /// Tools don't need the tip held at an exact depth. Once a tool touches the pumpkin it works at
    /// its own depth while your hand moves in or out a little, and the tool is drawn where it works:
    ///  - Marker, Etcher, Eraser (pencils): draw on the skin through small lifts and pushes. A
    ///    larger lift pauses the line with the pencil waiting where it was; coming back carries on
    ///    the same line; pulling farther away (or off to the side) lets go.
    ///  - Knife: sinks right through the wall on contact, faster than your hand, and stays through
    ///    while you saw; it keeps to the marked region it went in (sliding along its line rather than
    ///    crossing into a neighbour). Pulling out stops the cut and draws the blade straight out:
    ///    no extra mark.
    ///  - Gouge: Shallow / Medium / Deep dig to their depth by themselves; Free follows your hand,
    ///    never deeper than Deep. Its whole scoop stays above that depth, and the channel it leaves
    ///    is open to the skin, so nothing is hollowed out unseen under a roof of skin.
    ///  - Drill / Stamps: bore or press in along the tool's own axis (and twist), progressively.
    ///  - Regrow: puts flesh back.
    /// Letting go stops cutting, holds the tool's angle and withdraws it straight out before it
    /// rejoins your hand.
    /// </summary>
    public sealed class CarvingController : MonoBehaviour
    {
        public static CarvingController Instance { get; private set; }

        public Pumpkin Target { get; private set; }
        public PumpkinCarver Carver { get; private set; }
        public Workbench Bench { get; set; }
        public RegionMap Regions { get; private set; }
        /// <summary>The tool your fingertip or a ray carves with (floating tools carry their own).</summary>
        public CarveTool Tool { get; private set; } = CarveTool.Marker;
        public StampShape Stamp { get; private set; } = StampShape.Star;
        /// <summary>Gouge depth preset (wall fraction): the depth it digs to by itself, or Free's limit.</summary>
        public float GougeDepth { get; set; } = 0.62f;
        /// <summary>Free gouge: follows how deep you push, down to <see cref="DeepGouge"/>.</summary>
        public bool GougeFree { get; set; }
        public const float DeepGouge = 0.82f;
        /// <summary>Stamps cut, or leave a marker-ink guide.</summary>
        public StampMode StampMode { get; set; } = StampMode.Cut;
        /// <summary>Letters stamped instead of a shape (empty: the shape).</summary>
        public string StampText { get; private set; } = "";
        public bool Locked { get; set; }
        /// <summary>Fingertip and ray tools only work on the Carve tab (floating tools work whenever held).</summary>
        public bool Active { get; set; } = true;
        /// <summary>Tools ride on your fingertip instead of floating, picked up from the rack.</summary>
        public bool FingertipTools { get; set; }
        public event Action<CarveTool> ToolChanged;
        public event Action SizeChanged;
        public event Action StrokeFinished;
        /// <summary>Someone tried to carve while the tools are put away (<see cref="Active"/> false).</summary>
        public event Action BlockedAttempt;
        public int StrokeCount { get; private set; }
        /// <summary>Logs each stroke's start and end (autopilot touch test).</summary>
        public static bool LogStrokes;

        float m_SizeScale = 1f;
        public float SizeScale
        {
            get => m_SizeScale;
            set
            {
                if (Mathf.Approximately(m_SizeScale, value)) return;
                m_SizeScale = value;
                m_Visual?.Rebuild();
                SizeChanged?.Invoke();
            }
        }

        /// <summary>One tool touching (or about to touch) the pumpkin this frame.</summary>
        public struct Contact
        {
            public Pointer P;
            public CarveTool Tool;
            public Vector3 Tip, Axis, Up;  // world: the tip, the direction the tool points (into the flesh), its up
            public int Region;             // keep to this marked region (-1: wherever the stroke starts)
            public float Size;
            public FloatingTool Held;      // a floating tool in a hand (its model is drawn where it works)
            public bool Ray;               // a ray: no sawing needed
        }

        enum Phase { Off, On, Hold }

        /// <summary>What one pointer's tool is doing.</summary>
        sealed class Work
        {
            public CarveTool Tool;
            public Phase Phase;
            public bool On => Phase != Phase.Off;
            public float LastTouch, EndedAt = -10f, Size, Began;
            public bool NeedsRetract;
            public FloatingTool Held;
            // Where the tool is drawn while it works (world), and whether it is this frame.
            public Pose Pose;
            public bool HasPose;
            // pencils / brushes
            public Vector2 LastUV, StartUV;
            public float Length;
            public bool HasLast;
            public Vector3 LastCenter;
            public float LastRegionRequest, SinceDebris;
            public int Region = -1;
            // knife
            public Vector2 CutUV;
            public Vector3 LastTipL, AxisL, UpL;
            public float Budget, Depth;
            public int GuideRegion = -1;
            // gouge
            public float GougeD;
            // drill / stamp
            public Vector3 Entry;
            public bool Stamped;
        }

        // Tuning (metres, seconds).
        const float k_Stab = 0.003f;            // knife / drill / stamp engage this far in
        const float k_Touch = -0.0012f;         // marker draws from just above the skin (ink spreads)
        const float k_LossGrace = 0.08f;        // out of contact this long ends a stroke
        const float k_GuideReach = 0.012f;      // a marker line this close pulls the knife
        const float k_RegionReach = 0.06f;      // how far a knife locked to a region looks for its line
        const float k_MaxSawBudget = 0.03f;
        const float k_Engage = 0.24f;           // a tool reaches its working depth this fast after contact
        const float k_PencilLift = 0.006f;      // a pencil lifted less than this keeps drawing
        const float k_PencilRelease = 0.025f;   // ...more than this lets go
        const float k_PencilStray = 0.03f;      // ...as does wandering this far off while lifted
        const float k_CutLift = 0.004f;         // a blade's tip lifted this far out stops cutting
        const float k_CutRelease = 0.015f;      // ...and this far out lets go
        const float k_GougeRelease = 0.01f;
        const float k_GripSlack = 0.0012f;      // small hand offsets a knife absorbs
        const float k_Withdraw = 0.22f;         // a released tool backs straight out over this long

        readonly Dictionary<Pointer, Work> m_Work = new Dictionary<Pointer, Work>();
        readonly Dictionary<Pointer, RaycastHit> m_Hover = new Dictionary<Pointer, RaycastHit>();
        readonly Dictionary<Pointer, RaycastHit> m_RayHits = new Dictionary<Pointer, RaycastHit>();
        readonly Dictionary<Pointer, OneEuro3> m_TipFilters = new Dictionary<Pointer, OneEuro3>();
        readonly List<Contact> m_Contacts = new List<Contact>();
        readonly HashSet<Pointer> m_Seen = new HashSet<Pointer>();
        readonly List<Pointer> m_Ended = new List<Pointer>();
        ToolVisualizer m_Visual;
        InputHub m_Input;

        /// <summary>Where a held tool is drawn instead of in your hand: working in the pumpkin, or backing out of it.</summary>
        public readonly Dictionary<FloatingTool, Pose> StuckPoses = new Dictionary<FloatingTool, Pose>();

        struct Withdrawal { public Pose From; public float Start; public float Distance; }
        readonly Dictionary<FloatingTool, Withdrawal> m_Withdrawals = new Dictionary<FloatingTool, Withdrawal>();
        readonly List<FloatingTool> m_Done = new List<FloatingTool>();

        public void Init(InputHub input)
        {
            Instance = this;
            m_Input = input;
            m_Visual = new GameObject("ToolVisualizer").AddComponent<ToolVisualizer>();
            m_Visual.transform.SetParent(transform, false);
            m_Visual.Init(this);
            input.IsNearTouchable = IsNearPumpkin;
        }

        public void SetTarget(Pumpkin p)
        {
            EndAll();
            Target = p;
            Carver = p != null ? p.GetComponent<PumpkinCarver>() : null;
            Regions?.Dispose();
            Regions = null;
            if (p != null && p.Canvas != null)
            {
                Regions = new RegionMap(p.Shape);
                p.Regions = Regions.Texture;
                p.Canvas.Volume.Regions = Regions.Texture;
            }
            if (p != null && p.OuterRenderer != null)
            {
                var t = p.OuterRenderer.gameObject.GetOrAdd<PumpkinSurfaceTarget>();
                t.Controller = this;
            }
        }

        public void SelectTool(CarveTool t)
        {
            EndAll();
            Tool = t;
            m_Visual.Rebuild();
            ToolChanged?.Invoke(t);
        }

        public void SelectStamp(StampShape s)
        {
            Stamp = s;
            StampText = "";
            m_Visual.Rebuild();
            ToolChanged?.Invoke(Tool);
        }

        /// <summary>Stamps these letters (A–Z, 0–9; empty: back to the shape).</summary>
        public void SetStampText(string text)
        {
            StampText = LetterStamp.Clean(text);
            m_Visual.Rebuild();
            ToolChanged?.Invoke(Tool);
        }

        public bool IsCarving
        {
            get
            {
                foreach (var w in m_Work.Values) if (w.On) return true;
                return false;
            }
        }

        public bool CanCarve => !Locked && Target != null && Target.Canvas != null;

        /// <summary>Pointers that can touch carve only by touch; the others carve along their ray.</summary>
        public static bool RayCarves(Pointer p) => !p.HasTip;

        bool IsNearPumpkin(Vector3 tip)
        {
            if (Target == null || !Active || !FingertipTools) return false;
            float pen = Target.Penetration(tip, out _);
            return pen > -0.06f && pen < Target.Shape.Thickness + 0.05f;
        }

        /// <summary>The smoothed fingertip a fingertip tool follows (the tool model is drawn there too).</summary>
        public bool TryGetTip(Pointer p, out Vector3 tip)
        {
            if (m_TipFilters.ContainsKey(p) && m_LastFingerTip.TryGetValue(p, out tip)) return true;
            tip = p.Tip;
            return p.HasTip;
        }

        readonly Dictionary<Pointer, Vector3> m_LastFingerTip = new Dictionary<Pointer, Vector3>();

        // ---- Ray ---------------------------------------------------------------------------------------

        internal void OnRayHover(Pointer p, in RaycastHit hit)
        {
            if (RayCarves(p)) m_Hover[p] = hit;
        }

        internal void OnRayHoverExit(Pointer p) => m_Hover.Remove(p);

        internal void OnRaySelect(Pointer p, in RaycastHit hit)
        {
            // Pointers that can touch carve by touch only; a pinch on the pumpkin does nothing (only
            // the tray turns it, so a stray pinch can't send it spinning).
            if (!RayCarves(p)) return;
            if (!Active && !Locked) Blocked();
            if (!CanCarve || !Active) return;
            m_RayHits[p] = hit;
        }

        internal void OnRayDrag(Pointer p)
        {
            if (!RayCarves(p) || Target == null) return;
            if (Target.Raycast(p.Ray, 10f, out var hit)) m_RayHits[p] = hit;
            else m_RayHits.Remove(p);
        }

        internal void OnRayRelease(Pointer p) => m_RayHits.Remove(p);

        float m_LastBlocked = -10f;

        void Blocked()
        {
            if (Time.time - m_LastBlocked < 4f) return;
            m_LastBlocked = Time.time;
            BlockedAttempt?.Invoke();
        }

        // ---- Contacts --------------------------------------------------------------------------------

        void Update()
        {
            Regions?.Poll();
            StuckPoses.Clear();
            if (m_Input == null) return;
            if (!CanCarve)
            {
                if (m_Work.Count > 0) EndAll();
                UpdateWithdrawals();
                return;
            }
            GatherContacts();
            m_Seen.Clear();
            int glowRegion = 0;
            float glow = 0f;
            foreach (var c in m_Contacts)
            {
                m_Seen.Add(c.P);
                Process(c);
                if (m_Work.TryGetValue(c.P, out var w) && w.On)
                {
                    if (w.Region > 0) { glowRegion = w.Region; glow = 1f; }
                    else if (w.GuideRegion > 0 && w.Tool == CarveTool.Knife) { glowRegion = w.GuideRegion; glow = 1f; }
                }
            }
            // Pointers whose tool went away mid-stroke.
            m_Ended.Clear();
            foreach (var kv in m_Work)
                if (!m_Seen.Contains(kv.Key) && kv.Value.On && Time.time - kv.Value.LastTouch > k_LossGrace) m_Ended.Add(kv.Key);
            foreach (var p in m_Ended) End(p);
            // Held tools are drawn where they work.
            foreach (var w in m_Work.Values)
                if (w.On && w.HasPose && w.Held != null && w.Held.HeldBy != null) StuckPoses[w.Held] = w.Pose;
            UpdateWithdrawals();
            // The region being carved glows; otherwise the one a tool is being placed near.
            var rack = ToolRack.Instance;
            if (glow <= 0f && rack != null && !FingertipTools && rack.HintRegion > 0) { glowRegion = rack.HintRegion; glow = rack.HintAmount; }
            if (glow > 0f)
            {
                if (Target.GlowRegion != glowRegion) Target.GlowAmount = 0f;
                Target.GlowRegion = glowRegion;
                Target.GlowAmount = Mathf.MoveTowards(Target.GlowAmount, glow, Time.deltaTime * 4f);
            }
            else Target.GlowAmount = Mathf.MoveTowards(Target.GlowAmount, 0f, Time.deltaTime * 2f);
        }

        /// <summary>Released tools back straight out along their own axis, then rejoin the hand.</summary>
        void UpdateWithdrawals()
        {
            m_Done.Clear();
            foreach (var kv in m_Withdrawals)
            {
                float t = (Time.time - kv.Value.Start) / k_Withdraw;
                if (t >= 1f || kv.Key == null || kv.Key.HeldBy == null || StuckPoses.ContainsKey(kv.Key)) { m_Done.Add(kv.Key); continue; }
                var from = kv.Value.From;
                var axis = from.rotation * Vector3.forward;
                StuckPoses[kv.Key] = new Pose(from.position - axis * (kv.Value.Distance * MathUtil.EaseOutCubic(t)), from.rotation);
            }
            foreach (var t in m_Done) m_Withdrawals.Remove(t);
        }

        void GatherContacts()
        {
            m_Contacts.Clear();
            var rack = ToolRack.Instance;
            if (!FingertipTools && rack != null) rack.GetContacts(m_Contacts);
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            foreach (var p in m_Input.All)
            {
                if (!p.Active) continue;
                if (p.HasTip)
                {
                    if (!FingertipTools || !Active || p.Captured != null || (rack != null && rack.IsHolding(p))) { m_TipFilters.Remove(p); continue; }
                    if (!m_TipFilters.TryGetValue(p, out var f)) m_TipFilters[p] = f = new OneEuro3(1.8f, 14f);
                    var tip = f.Filter(p.Tip, dt);
                    m_LastFingerTip[p] = tip;
                    m_Contacts.Add(new Contact { P = p, Tool = Tool, Tip = tip, Axis = p.TipForward, Up = p.TipUp, Region = -1, Size = SizeScale });
                }
                else if (Active && p.Select && m_RayHits.TryGetValue(p, out var hit))
                {
                    var dir = p.Ray.direction.normalized;
                    var n = hit.normal;
                    // Pressed along the ray, to the depth the tool works at.
                    float thickness = Target.Shape.Thickness * Target.transform.lossyScale.x;
                    float push;
                    switch (Tool)
                    {
                        case CarveTool.Marker:
                        case CarveTool.Eraser: push = 0.0004f; break;
                        case CarveTool.Etcher:
                        case CarveTool.Regrow: push = 0.004f; break;
                        case CarveTool.Gouge: push = (GougeFree ? DeepGouge : GougeDepth) * thickness; break;
                        default: push = thickness + 0.008f; break;
                    }
                    var up = Vector3.ProjectOnPlane(Vector3.up, n);
                    if (up.sqrMagnitude < 1e-4f) up = Vector3.forward;
                    m_Contacts.Add(new Contact { P = p, Tool = Tool, Tip = hit.point + dir * push / Mathf.Max(0.2f, Vector3.Dot(dir, -n)), Axis = dir, Up = up.normalized, Region = -1, Size = SizeScale, Ray = true });
                }
            }
        }

        Work GetWork(Pointer p, CarveTool tool)
        {
            if (!m_Work.TryGetValue(p, out var w)) m_Work[p] = w = new Work { Tool = tool };
            if (w.Tool != tool)
            {
                if (w.On) End(p);
                w.Tool = tool;
            }
            return w;
        }

        void Process(in Contact c)
        {
            var w = GetWork(c.P, c.Tool);
            w.Held = c.Held;
            // (The work pose carries over from the last frame: a tool let go backs out from there.)
            if (!w.On) w.HasPose = false;
            var pk = Target;
            float scale = Mathf.Max(pk.transform.lossyScale.x, 1e-4f);
            float pen = pk.Penetration(c.Tip, out var uv);
            float thickness = pk.Shape.Thickness * scale;
            if (w.On) uv.x = w.LastUV.x + MathUtil.WrapDelta(uv.x - w.LastUV.x);
            // A tool pushed right through to the far side isn't touching the near wall.
            bool inWall = pen < thickness + 0.03f;
            if (!w.On && w.NeedsRetract)
            {
                if (pen < -0.006f || c.Ray || Time.time - w.EndedAt > 0.6f) w.NeedsRetract = false;
                else return;
            }
            switch (c.Tool)
            {
                case CarveTool.Marker:
                case CarveTool.Etcher:
                case CarveTool.Eraser: Pencil(c, w, pen, uv, inWall, scale); break;
                case CarveTool.Knife: Knife(c, w, pen, uv, inWall, scale); break;
                case CarveTool.Gouge: Gouge(c, w, pen, uv, inWall, scale); break;
                case CarveTool.Drill:
                case CarveTool.Stamp: Press(c, w, pen, uv, inWall, scale); break;
                default: Brush(c, w, pen, uv, inWall, scale); break;
            }
        }

        bool Contacting(Work w, bool touching)
        {
            if (touching) { w.LastTouch = Time.time; return true; }
            return Time.time - w.LastTouch <= k_LossGrace;
        }

        /// <summary>Where the tool's axis crosses the skin (a slanted tool's tip is off to the side of it).</summary>
        Vector2 EntryUV(in Contact c, float pen, Vector2 uv)
        {
            if (pen <= 0f) return uv;
            var n = Target.SurfaceNormal(Wrap(uv));
            float cos = Mathf.Max(0.3f, Vector3.Dot(c.Axis.normalized, -n));
            Target.Penetration(c.Tip - c.Axis.normalized * (pen / cos), out var e);
            return new Vector2(uv.x + MathUtil.WrapDelta(e.x - uv.x), e.y);
        }

        /// <summary>The tool drawn with its tip <paramref name="depth"/> metres in along <paramref name="axisW"/> from the skin at <paramref name="uv"/>.</summary>
        void SetPose(Work w, Vector2 uv, Vector3 axisW, Vector3 upW, float depth)
        {
            var s = Target.SurfacePoint(Wrap(uv));
            if (Vector3.Cross(axisW, upW).sqrMagnitude < 1e-6f) upW = Vector3.up;
            w.Pose = new Pose(s + axisW * depth, Quaternion.LookRotation(axisW, upW));
            w.HasPose = true;
        }

        // ---- Pencils: marker, etcher, eraser ----------------------------------------------------------

        void Pencil(in Contact c, Work w, float pen, Vector2 uv, bool inWall, float scale)
        {
            float touchAt = c.Tool == CarveTool.Marker ? k_Touch : c.Tool == CarveTool.Eraser ? -0.0015f : -0.0008f;
            var at = EntryUV(c, pen, uv);
            if (w.Phase == Phase.Off)
            {
                if (pen < touchAt || !inWall) return;
                Begin(c.P, w, at);
                w.Size = c.Size;
                // An etched line that starts inside a marked region stays in it.
                if (c.Tool == CarveTool.Etcher) w.Region = c.Region > 0 ? c.Region : Regions != null && Regions.HasRegions ? Regions.RegionAt(Wrap(at)) : -1;
                PencilMark(c, w, at, at, scale);
                w.LastRegionRequest = Time.time;
                SetPose(w, at, c.Axis.normalized, c.Up, 0f);
                return;
            }
            float lift = -pen;
            bool present = inWall && lift < k_PencilRelease && Time.time - w.LastTouch < 1.5f;
            float stray = SurfaceDistance(w.LastUV, uv);
            if (!present || (lift > k_PencilLift && stray > k_PencilStray))
            {
                if (lift > k_PencilLift || !inWall) { End(c.P); return; }
            }
            var axisW = c.Axis.normalized;
            if (lift > k_PencilLift)
            {
                // Lifted: the pencil waits on the skin where it was, ink paused.
                if (w.Phase != Phase.Hold) w.Phase = Phase.Hold;
                w.LastTouch = Time.time;
                SetPose(w, w.LastUV, axisW, c.Up, 0f);
                AudioDirector.Instance?.SetLoop(CarveTools.Get(c.Tool).Sound, 0f);
                return;
            }
            // On (or into) the skin: carry on the same line from where it was.
            w.Phase = Phase.On;
            w.LastTouch = Time.time;
            float dist = SurfaceDistance(w.LastUV, at);
            if (dist > 0.0006f)
            {
                PencilMark(c, w, w.LastUV, at, scale);
                w.LastUV = at;
                w.Length += dist;
                Feedback(c, w, Target.SurfacePoint(Wrap(at)), dist / Mathf.Max(Time.deltaTime, 1e-3f), 0.35f);
            }
            SetPose(w, w.LastUV, axisW, c.Up, c.Tool == CarveTool.Etcher ? 0.001f : 0f);
            // Outlines update as you draw, not only when you lift the pen.
            if (c.Tool != CarveTool.Etcher && Time.time - w.LastRegionRequest > 0.4f)
            {
                w.LastRegionRequest = Time.time;
                Regions?.Request(Target.Canvas);
            }
        }

        void PencilMark(in Contact c, Work w, Vector2 a, Vector2 b, float scale)
        {
            var spec = CarveTools.Get(c.Tool);
            switch (c.Tool)
            {
                case CarveTool.Marker:
                    Target.Canvas.Segment(a, b, BrushStroke.Marker(spec.Radius * c.Size));
                    break;
                case CarveTool.Eraser:
                    Target.Canvas.Segment(a, b, BrushStroke.InkEraser(spec.Radius * c.Size));
                    break;
                default:
                {
                    // Etcher: a groove of the skin's depth along the surface, however hard it's pushed.
                    float r = spec.Radius * c.Size / scale;
                    float d = StencilCarver.EtchDepth * Target.Shape.Thickness * 0.5f;
                    var pa = Target.Shape.Evaluate(Mathf.Repeat(a.x, 1f), Mathf.Clamp01(a.y), d);
                    var pb = Target.Shape.Evaluate(Mathf.Repeat(b.x, 1f), Mathf.Clamp01(b.y), d);
                    Target.Canvas.Capsule(pa, pb, r, StencilCarver.EtchDepth, w.Region);
                    var pos = Target.SurfacePoint(Wrap(b));
                    w.SinceDebris += SurfaceDistance(a, b);
                    if (w.SinceDebris > 0.008f)
                    {
                        w.SinceDebris = 0f;
                        CarveFX.Instance?.Debris(pos, Target.SurfaceNormal(Wrap(b)), 1);
                        InputHub.Instance?.Platform?.Haptic(c.P.IsRight, 0.18f, 0.02f);
                    }
                    Target.NoteCarving(Wrap(b), SurfaceDistance(a, b) + 0.0002f);
                    break;
                }
            }
        }

        // ---- Knife -----------------------------------------------------------------------------------

        void Knife(in Contact c, Work w, float pen, Vector2 uv, bool inWall, float scale)
        {
            var pk = Target;
            var tipL = pk.transform.InverseTransformPoint(c.Tip);
            var axisL = pk.transform.InverseTransformDirection(c.Axis).normalized;
            float kerf = CarveTools.Get(CarveTool.Knife).Radius * c.Size / scale;
            if (w.Phase == Phase.Off)
            {
                if (pen < k_Stab || !inWall) return;
                var stab = EntryUV(c, pen, uv);
                Begin(c.P, w, stab);
                // The region it goes into is the one it keeps to until it's drawn out.
                w.GuideRegion = RegionFor(stab, c.Region);
                w.CutUV = Guide(stab, w);
                w.LastUV = w.CutUV;
                w.LastTipL = tipL;
                w.AxisL = axisL;
                w.UpL = pk.transform.InverseTransformDirection(c.Up);
                w.Budget = c.Ray ? 1f : 0.004f;
                w.Depth = 0f;
                AudioDirector.Instance?.Play(Sfx.Stamp, c.Tip, 1.6f, 0.35f);
                InputHub.Instance?.Platform?.Haptic(c.P.IsRight, 0.35f, 0.03f);
                if (LogStrokes) Debug.Log($"[Stroke] knife region={w.GuideRegion}");
            }

            // How far the hand's tip is past the cut's entry point, along the blade.
            float reach = Vector3.Dot(tipL - SurfaceLocal(w.CutUV), w.AxisL) * scale;
            if (!inWall || reach < -k_CutRelease)
            {
                // Drawn out: stop cutting; the blade backs straight out.
                End(c.P);
                return;
            }
            w.LastTouch = Time.time;

            // Through the wall on contact, faster than the hand, and kept through while you saw.
            var nrm = pk.Shape.Normal(Mathf.Repeat(w.CutUV.x, 1f), Mathf.Clamp01(w.CutUV.y));
            float cosIn = Mathf.Max(0.3f, Vector3.Dot(w.AxisL, -nrm));
            float through = pk.Shape.Thickness / cosIn + 0.003f / scale;
            float engage = Mathf.Clamp01((Time.time - w.Began) / k_Engage);
            float prevDepth = w.Depth;
            w.Depth = Mathf.Max(w.Depth, through * MathUtil.EaseOutCubic(engage));
            if (w.Depth > prevDepth + 0.0005f / scale) Blade(w, w.CutUV, w.Depth, kerf);

            // Sawing: in-and-out along the blade and moving along the line both make progress.
            // (A ray carves freely: there's no hand to saw with.)
            var d = tipL - w.LastTipL;
            w.LastTipL = tipL;
            float pump = Mathf.Abs(Vector3.Dot(d, w.AxisL)) * scale;
            float lateral = Vector3.ProjectOnPlane(d, w.AxisL).magnitude * scale;
            w.Budget = c.Ray ? 1f : Mathf.Min(w.Budget + pump * 1.6f + lateral * 0.9f + 0.0015f * Time.deltaTime, k_MaxSawBudget);
            float sawSpeed = (pump + lateral) / Mathf.Max(Time.deltaTime, 1e-3f);

            // Only while the blade is in (a lifted tip pauses the cut: pulling out never adds a mark).
            if (reach > -k_CutLift && engage >= 1f)
            {
                // Where the blade would cross the skin now: the tip slid back along the blade to the
                // plane of the current cut (a slanted blade stays slanted; only moving the hand moves it).
                var cutL = SurfaceLocal(w.CutUV);
                var entryL = tipL - w.AxisL * Vector3.Dot(tipL - cutL, w.AxisL);
                pk.Penetration(pk.transform.TransformPoint(entryL), out var entryUV);
                entryUV.x = w.CutUV.x + MathUtil.WrapDelta(entryUV.x - w.CutUV.x);
                var target = Guide(entryUV, w);
                target.x = w.CutUV.x + MathUtil.WrapDelta(target.x - w.CutUV.x);
                float dist = SurfaceDistance(w.CutUV, target);
                float step = Mathf.Min(dist, w.Budget, c.Ray ? 0.02f : 0.006f);
                if (dist > k_GripSlack && step > 1e-5f)
                {
                    var next = Vector2.Lerp(w.CutUV, target, step / dist);
                    w.Budget -= step;
                    // Sweep the blade along the way so the slit is continuous.
                    int n = Mathf.Clamp(Mathf.CeilToInt(step / 0.0009f), 1, 12);
                    for (int i = 1; i <= n; i++) Blade(w, Vector2.Lerp(w.CutUV, next, i / (float)n), w.Depth, kerf);
                    w.CutUV = next;
                    w.SinceDebris += step;
                    pk.NoteCarving(Wrap(next), step);
                }
            }
            w.LastUV = w.CutUV;
            // The blade turns only slowly once it's in the flesh.
            w.AxisL = Vector3.Slerp(w.AxisL, axisL, 1f - Mathf.Exp(-Time.deltaTime / 0.25f)).normalized;
            w.UpL = pk.transform.InverseTransformDirection(c.Up);

            var entryW = pk.transform.TransformPoint(SurfaceLocal(w.CutUV));
            var axisW = pk.transform.TransformDirection(w.AxisL).normalized;
            SetPose(w, w.CutUV, axisW, c.Up, w.Depth * scale + 0.004f);
            Feedback(c, w, entryW, sawSpeed, Mathf.Clamp01(sawSpeed / 0.25f) * 0.75f);
            if (w.SinceDebris > 0.006f)
            {
                w.SinceDebris = 0f;
                CarveFX.Instance?.Debris(entryW, pk.SurfaceNormal(Wrap(w.CutUV)), 1);
                InputHub.Instance?.Platform?.Haptic(c.P.IsRight, 0.2f, 0.02f);
            }
        }

        /// <summary>The blade as a thin capsule from just outside the skin to its tip.</summary>
        void Blade(Work w, Vector2 uv, float depth, float kerf)
        {
            if (depth <= 0f) return;
            var s = SurfaceLocal(uv);
            float scale = Mathf.Max(Target.transform.lossyScale.x, 1e-4f);
            Target.Canvas.Capsule(s - w.AxisL * (0.006f / scale), s + w.AxisL * depth, kerf);
        }

        /// <summary>The marked region a cut starting at <paramref name="uv"/> keeps to (0: none).</summary>
        int RegionFor(Vector2 uv, int given)
        {
            if (given > 0) return given;
            if (Regions == null || !Regions.HasRegions) return 0;
            int r = Regions.RegionAt(Wrap(uv));
            if (r > 0) return r;
            // On (or just beside) a line: the region that line closes off.
            return Regions.Nearest(uv, k_GuideReach, 0, out _, out int found, out _) ? found : 0;
        }

        /// <summary>
        /// Keeps a cut to its region: inside it, a nearby stretch of the region's line pulls the cut
        /// onto it (a little imperfectly, with a hand-made wobble); anywhere else (a neighbouring
        /// region, the line itself, outside) the cut slides along the line instead of crossing it.
        /// </summary>
        Vector2 Guide(Vector2 desired, Work w)
        {
            if (Regions == null || !Regions.HasRegions) return desired;
            int region = w.GuideRegion;
            Vector2 t;
            if (region > 0 && Regions.RegionAt(Wrap(desired)) != region)
            {
                if (!Regions.Nearest(desired, k_RegionReach, region, out var edge, out _, out _)) return w.CutUV;
                t = edge;
            }
            else
            {
                if (!Regions.Nearest(desired, k_GuideReach, region > 0 ? region : 0, out var best, out int found, out float dist)) return desired;
                if (w.GuideRegion <= 0) w.GuideRegion = found;
                float pull = Mathf.Lerp(0.88f, 0.55f, dist / k_GuideReach);
                t = Vector2.Lerp(desired, best, pull);
            }
            // A hand-carved wobble of about half a millimetre.
            var m = Target.Shape.Metric(Mathf.Repeat(t.x, 1f), Mathf.Clamp(t.y, 0.02f, 0.98f));
            float n1 = Mathf.PerlinNoise(Time.time * 2.3f, 0.37f) - 0.5f, n2 = Mathf.PerlinNoise(0.81f, Time.time * 2.1f) - 0.5f;
            t += new Vector2(n1 * 0.001f / m.x, n2 * 0.001f / m.y);
            return t;
        }

        // ---- Gouge -----------------------------------------------------------------------------------

        void Gouge(in Contact c, Work w, float pen, Vector2 uv, bool inWall, float scale)
        {
            var pk = Target;
            var spec = CarveTools.Get(CarveTool.Gouge);
            var at = EntryUV(c, pen, uv);
            if (w.Phase == Phase.Off)
            {
                if (pen < 0.0005f || !inWall) return;
                Begin(c.P, w, at);
                // A stroke that starts inside a marked region stays in it (outside ones stay outside).
                w.Region = c.Region > 0 ? c.Region : Regions != null && Regions.HasRegions ? Regions.RegionAt(Wrap(at)) : -1;
                w.HasLast = false;
                w.GougeD = 0f;
            }
            if (!inWall || pen < -k_GougeRelease) { End(c.P); return; }
            w.LastTouch = Time.time;
            float T = pk.Shape.Thickness;   // local
            // Presets dig to their depth by themselves, quickly; Free follows the hand, down to Deep.
            float limit = GougeFree ? DeepGouge : GougeDepth;
            float engage = MathUtil.EaseOutCubic(Mathf.Clamp01((Time.time - w.Began) / k_Engage));
            float want = GougeFree ? Mathf.Clamp(pen / scale, 0f, DeepGouge * T) : GougeDepth * T * engage;
            // Free deepens at a steady pace (never a sudden crater) and eases back as you lift.
            w.GougeD = GougeFree ? Mathf.MoveTowards(w.GougeD, want, (want > w.GougeD ? 0.03f : 0.06f) / scale * Time.deltaTime) : want;
            float D = w.GougeD;
            float r = spec.Radius * c.Size / scale;
            var axisL = pk.transform.InverseTransformDirection(c.Axis).normalized;
            var n = pk.Shape.Normal(Mathf.Repeat(at.x, 1f), Mathf.Clamp01(at.y));
            float cos = Mathf.Max(0.35f, Vector3.Dot(axisL, -n));
            // The scoop's deepest point sits on the depth contour (not just its centre)...
            var surface = SurfaceLocal(at);
            var center = surface - n * (D - r);
            if (w.HasLast)
            {
                // ...and follows the hand at a steady pace.
                float max = (c.Ray ? 0.4f : 0.15f) * Time.deltaTime / scale;
                var delta = center - w.LastCenter;
                if (delta.magnitude > max) center = w.LastCenter + delta.normalized * max;
            }
            if (D > 0.0002f / scale)
            {
                var from = w.HasLast ? w.LastCenter : center;
                // The channel is cut from the scoop back out to the skin along the tool, so it's open
                // (nothing hollowed out under a roof of skin); steps no farther apart than half a scoop.
                int steps = Mathf.Clamp(Mathf.CeilToInt((center - from).magnitude / (r * 0.5f)), 1, 8);
                for (int i = 1; i <= steps; i++)
                {
                    var p = Vector3.Lerp(from, center, i / (float)steps);
                    var outside = p - axisL * ((D + 0.004f / scale) / cos);
                    pk.Canvas.Capsule(p, outside, r, limit, w.Region);
                }
                if (w.HasLast) pk.Canvas.Capsule(from, center, r, limit, w.Region);
            }
            float moved = w.HasLast ? (center - w.LastCenter).magnitude * scale : 0f;
            w.LastCenter = center;
            w.HasLast = true;
            w.LastUV = at;
            var pos = pk.transform.TransformPoint(center);
            SetPose(w, at, c.Axis.normalized, c.Up, D * scale / cos);
            pk.NoteCarving(Wrap(at), moved + 0.0002f);
            w.SinceDebris += moved;
            Feedback(c, w, pos, moved / Mathf.Max(Time.deltaTime, 1e-3f), 0.6f);
            if (w.SinceDebris > 0.006f)
            {
                w.SinceDebris = 0f;
                CarveFX.Instance?.Debris(pos, pk.SurfaceNormal(Wrap(at)), 3);
                InputHub.Instance?.Platform?.Haptic(c.P.IsRight, 0.35f, 0.025f);
            }
        }

        // ---- Regrow ----------------------------------------------------------------------------------

        void Brush(in Contact c, Work w, float pen, Vector2 uv, bool inWall, float scale)
        {
            var pk = Target;
            var spec = CarveTools.Get(c.Tool);
            bool touching = pen > 0.0005f && inWall;
            if (w.Phase == Phase.Off)
            {
                if (!touching) return;
                Begin(c.P, w, uv);
                w.HasLast = false;
            }
            if (!Contacting(w, touching)) { End(c.P); return; }
            if (!touching) return;
            float r = spec.Radius * c.Size;
            var tipL = pk.transform.InverseTransformPoint(c.Tip);
            var centerL = tipL;
            if (w.HasLast)
            {
                float max = (c.Ray ? 0.4f : 0.15f) * Time.deltaTime / scale;
                var delta = centerL - w.LastCenter;
                if (delta.magnitude > max) centerL = w.LastCenter + delta.normalized * max;
            }
            Target.Canvas.Capsule(w.HasLast ? w.LastCenter : centerL, centerL, r / scale, 2f, -1, true);
            float moved = w.HasLast ? (centerL - w.LastCenter).magnitude * scale : 0f;
            w.LastCenter = centerL;
            w.HasLast = true;
            w.LastUV = uv;
            var pos = pk.transform.TransformPoint(centerL);
            w.SinceDebris += moved;
            Feedback(c, w, pos, moved / Mathf.Max(Time.deltaTime, 1e-3f), 0.6f);
            if (w.SinceDebris > 0.006f)
            {
                w.SinceDebris = 0f;
                CarveFX.Instance?.Sparkle(pos, 3);
                InputHub.Instance?.Platform?.Haptic(c.P.IsRight, 0.2f, 0.025f);
            }
        }

        // ---- Drill / stamp -------------------------------------------------------------------------------

        void Press(in Contact c, Work w, float pen, Vector2 uv, bool inWall, float scale)
        {
            var pk = Target;
            var tipL = pk.transform.InverseTransformPoint(c.Tip);
            bool letters = c.Tool == CarveTool.Stamp && StampText.Length > 0;
            bool ink = c.Tool == CarveTool.Stamp && StampMode == StampMode.Ink;
            if (w.Phase == Phase.Off)
            {
                if (pen < k_Stab * 0.7f || !inWall) return;
                Begin(c.P, w, uv);
                w.Entry = SurfaceLocal(uv);
                w.AxisL = pk.transform.InverseTransformDirection(c.Axis).normalized;
                var upL = Vector3.ProjectOnPlane(pk.transform.InverseTransformDirection(c.Up), w.AxisL);
                if (upL.sqrMagnitude < 1e-6f) upL = Vector3.ProjectOnPlane(Vector3.up, w.AxisL);
                w.UpL = upL.normalized;
                w.Depth = 0f;
                w.Size = c.Size;
                w.Stamped = false;
                AudioDirector.Instance?.Play(c.Tool == CarveTool.Drill ? Sfx.Drill : Sfx.Stamp, c.Tip);
            }
            bool touching = pen > -0.003f && inWall;
            if (!Contacting(w, touching)) { End(c.P); return; }
            if (c.Tool == CarveTool.Stamp && (ink || letters))
            {
                // Ink guides and letters go on in one press, the moment the stamp is pushed in.
                if (!w.Stamped && pen > 0.004f)
                {
                    w.Stamped = true;
                    StampAt(w, uv, ink, letters);
                    InputHub.Instance?.Platform?.Haptic(c.P.IsRight, 0.4f, 0.04f);
                    if (!ink) CarveFX.Instance?.Debris(pk.transform.TransformPoint(w.Entry), pk.SurfaceNormal(Wrap(uv)), 8);
                }
                SetPose(w, w.LastUV, pk.transform.TransformDirection(w.AxisL).normalized, pk.transform.TransformDirection(w.UpL), w.Stamped ? 0.004f : 0f);
                return;
            }
            // Bores / presses in along the tool's own axis, at the angle it went in.
            float want = Vector3.Dot(tipL - w.Entry, w.AxisL);
            float rate = (c.Tool == CarveTool.Drill ? 0.035f : 0.05f) * (c.Ray ? 2f : 1f) / scale;
            float depth = Mathf.Min(Mathf.Max(want, w.Depth), w.Depth + rate * Time.deltaTime);
            depth = Mathf.Min(depth, 0.07f / scale);
            if (depth > w.Depth + 0.0004f / scale)
            {
                w.Depth = depth;
                if (c.Tool == CarveTool.Drill)
                {
                    float r = CarveTools.Get(CarveTool.Drill).Radius * w.Size / scale;
                    Target.Canvas.Capsule(w.Entry - w.AxisL * (0.005f / scale), w.Entry + w.AxisL * depth, r);
                }
                else
                {
                    var poly = CarveTools.StampPolygon(Stamp, 0.04f * w.Size);
                    for (int i = 0; i < poly.Length; i++) poly[i] /= scale;
                    var right = Vector3.Cross(w.UpL, w.AxisL).normalized;
                    Target.Canvas.Prism(w.Entry - w.AxisL * (0.004f / scale), right, w.UpL, w.AxisL, poly, 0.0011f / scale, depth + 0.004f / scale);
                }
                pk.NoteCarving(Wrap(uv), 0.004f);
                if (Time.frameCount % 4 == 0) CarveFX.Instance?.Debris(pk.transform.TransformPoint(w.Entry), pk.SurfaceNormal(Wrap(w.LastUV)), 2);
                InputHub.Instance?.Platform?.Haptic(c.P.IsRight, 0.3f, 0.02f);
            }
            var axisW = pk.transform.TransformDirection(w.AxisL).normalized;
            SetPose(w, w.LastUV, axisW, pk.transform.TransformDirection(w.UpL), Mathf.Max(w.Depth * scale, 0f));
            if (c.Tool == CarveTool.Drill) AudioDirector.Instance?.SetLoop(Loop.Knife, 0.4f, c.Tip, 1.8f);
        }

        /// <summary>
        /// A stamp pressed on at <paramref name="uv"/>, turned with the tool: a marker-ink guide (its
        /// outline, for carving by hand later: every piece becomes a region) or a cut straight in.
        /// Letters keep bridges so their centres stay attached.
        /// </summary>
        void StampAt(Work w, Vector2 uv, bool ink, bool letters)
        {
            var pk = Target;
            // The stamp's turn on the skin: its up, as seen on the surface's design plane.
            float angle = SurfaceAngle(uv, w.UpL);
            float size = 0.04f * w.Size;
            var contours = letters ? LetterStamp.Contours(StampText, size) : new List<Vector2[]> { CarveTools.StampPolygon(Stamp, size) };
            if (ink)
            {
                var brush = BrushStroke.Marker(CarveTools.Get(CarveTool.Marker).Radius * 0.8f);
                foreach (var contour in contours)
                    pk.Canvas.Polyline(StencilCarver.ToUV(pk.Shape, Rotate(contour, angle), uv, true, 0.0015f), brush);
                Regions?.Request(pk.Canvas);
                AudioDirector.Instance?.Play(Sfx.Stamp, pk.SurfacePoint(Wrap(uv)), 1.4f, 0.4f);
            }
            else if (letters)
            {
                var mask = LetterStamp.Mask(StampText, size, out var extent);
                pk.Canvas.Image(mask, Wrap(uv), angle, extent);
                if (Carver != null) Carver.RequestIslandCheck();
                AudioDirector.Instance?.Play(Sfx.Stamp, pk.SurfacePoint(Wrap(uv)), 0.9f, 0.7f);
            }
            pk.NoteCarving(Wrap(uv), 0.01f);
        }

        /// <summary>How far a tool's up (local) is turned from the stem direction, on the skin at <paramref name="uv"/> (radians, design space).</summary>
        float SurfaceAngle(Vector2 uv, Vector3 upL)
        {
            var u = Mathf.Repeat(uv.x, 1f);
            var v = Mathf.Clamp(uv.y, 0.02f, 0.98f);
            Target.Shape.Derivatives(u, v, out var dPdu, out var dPdv);
            // Design space: +x along u, +y towards the stem (v decreasing).
            var ex = dPdu.normalized;
            var ey = -dPdv.normalized;
            float x = Vector3.Dot(upL, ex), y = Vector3.Dot(upL, ey);
            return Mathf.Atan2(-x, y);
        }

        static Vector2[] Rotate(Vector2[] pts, float angle)
        {
            float c = Mathf.Cos(angle), s = Mathf.Sin(angle);
            var o = new Vector2[pts.Length];
            for (int i = 0; i < pts.Length; i++) o[i] = new Vector2(c * pts[i].x - s * pts[i].y, s * pts[i].x + c * pts[i].y);
            return o;
        }

        // ---- Strokes -------------------------------------------------------------------------------------

        void Begin(Pointer p, Work w, Vector2 uv)
        {
            w.Phase = Phase.On;
            w.LastUV = uv;
            w.StartUV = uv;
            w.Length = 0f;
            w.LastTouch = Time.time;
            w.Began = Time.time;
            w.SinceDebris = 0f;
            w.Region = -1;
            w.GuideRegion = -1;
            w.HasLast = false;
            Target.Canvas.PushUndo();
            if (LogStrokes) Debug.Log($"[Stroke] t={Time.time:F2} begin {w.Tool} uv={uv}");
        }

        void End(Pointer p)
        {
            if (!m_Work.TryGetValue(p, out var w) || !w.On) return;
            w.Phase = Phase.Off;
            w.EndedAt = Time.time;
            w.NeedsRetract = w.Tool == CarveTool.Knife || w.Tool == CarveTool.Drill || w.Tool == CarveTool.Stamp;
            var spec = CarveTools.Get(w.Tool);
            if (w.Tool == CarveTool.Marker)
            {
                CloseLoop(w);
                Regions?.Request(Target.Canvas);
            }
            else if (w.Tool == CarveTool.Eraser) Regions?.Request(Target.Canvas);
            else if (spec.Cuts && Carver != null) Carver.RequestIslandCheck();
            AudioDirector.Instance?.SetLoop(spec.Sound, 0f);
            if (w.Tool == CarveTool.Drill) AudioDirector.Instance?.SetLoop(Loop.Knife, 0f);
            // Let go: the tool holds its angle and backs straight out, then rejoins the hand.
            if (w.Held != null && w.HasPose && w.Held.HeldBy != null)
            {
                float back = w.Tool == CarveTool.Knife ? w.Depth * Target.transform.lossyScale.x + 0.03f : 0.03f;
                m_Withdrawals[w.Held] = new Withdrawal { From = w.Pose, Start = Time.time, Distance = back };
            }
            w.HasPose = false;
            StrokeCount++;
            if (LogStrokes) Debug.Log($"[Stroke] t={Time.time:F2} end {w.Tool} length={w.Length * 1000f:F0}mm");
            StrokeFinished?.Invoke();
        }

        public void EndAll()
        {
            foreach (var p in new List<Pointer>(m_Work.Keys)) End(p);
            m_RayHits.Clear();
        }

        /// <summary>
        /// A marker line that ends back near where it started closes the shape: hand-drawn loops
        /// rarely meet exactly, and an open one wouldn't become a region.
        /// </summary>
        void CloseLoop(Work w)
        {
            if (Target == null) return;
            float gap = SurfaceDistance(w.LastUV, w.StartUV);
            float reach = Mathf.Clamp(w.Length * 0.2f, 0.006f, 0.015f);
            if (gap < 0.0006f || gap > reach || w.Length < gap * 4f) return;
            var start = new Vector2(w.LastUV.x + MathUtil.WrapDelta(w.StartUV.x - w.LastUV.x), w.StartUV.y);
            Target.Canvas.Segment(w.LastUV, start, BrushStroke.Marker(CarveTools.Get(CarveTool.Marker).Radius * w.Size));
            if (LogStrokes) Debug.Log($"[Stroke] closed a {gap * 1000f:F1} mm gap");
        }

        float SurfaceDistance(Vector2 a, Vector2 b)
        {
            var metric = Target.Shape.Metric(Mathf.Repeat(a.x, 1f), Mathf.Clamp(a.y, 0.02f, 0.98f)) * Target.transform.lossyScale.x;
            float du = MathUtil.WrapDelta(b.x - a.x) * metric.x, dv = (b.y - a.y) * metric.y;
            return Mathf.Sqrt(du * du + dv * dv);
        }

        Vector3 SurfaceLocal(Vector2 uv) => Target.Shape.Evaluate(Mathf.Repeat(uv.x, 1f), Mathf.Clamp01(uv.y));

        /// <summary>Carving sound follows the tool.</summary>
        void Feedback(in Contact c, Work w, Vector3 pos, float speed, float loudness)
        {
            var spec = CarveTools.Get(c.Tool);
            float pitch = Mathf.Lerp(0.85f, 1.35f, Mathf.InverseLerp(0f, 0.25f, speed));
            bool pen = c.Tool == CarveTool.Marker || c.Tool == CarveTool.Eraser;
            AudioDirector.Instance?.SetLoop(spec.Sound, Mathf.Lerp(0.08f, 0.7f, Mathf.InverseLerp(0f, 0.15f, speed)) * loudness, pos, pen ? pitch * 1.6f : pitch);
        }

        static Vector2 Wrap(Vector2 uv) => new Vector2(Mathf.Repeat(uv.x, 1f), uv.y);

        // ---- Queries for visuals ----------------------------------------------------------------------

        /// <summary>Where a ray-carving cursor is (active stroke or hover), for the ghost tool and ring.</summary>
        public bool TryGetCursor(out Vector3 pos, out Vector3 normal, out bool carving, out Pointer pointer)
        {
            foreach (var kv in m_RayHits)
            {
                pos = kv.Value.point;
                normal = kv.Value.normal;
                carving = true;
                pointer = kv.Key;
                return true;
            }
            foreach (var kv in m_Hover)
            {
                if (!kv.Key.Active || kv.Key.Hover == null || !(kv.Key.Hover is PumpkinSurfaceTarget) || !RayCarves(kv.Key)) continue;
                pos = kv.Value.point;
                normal = kv.Value.normal;
                carving = false;
                pointer = kv.Key;
                return true;
            }
            pos = normal = Vector3.zero;
            carving = false;
            pointer = null;
            return false;
        }

        /// <summary>A fingertip tool that is carving right now.</summary>
        public bool TryGetDirectStroke(out Pointer p)
        {
            foreach (var kv in m_Work)
                if (kv.Value.On && kv.Key.HasTip && FingertipTools) { p = kv.Key; return true; }
            p = null;
            return false;
        }

        /// <summary>A fingertip tool at work: where to draw it (at its working depth, not the finger's).</summary>
        public bool TryGetWorkPose(Pointer p, out Pose pose)
        {
            pose = default;
            if (!m_Work.TryGetValue(p, out var w) || !w.On || !w.HasPose || Target == null) return false;
            pose = w.Pose;
            return true;
        }

        public bool Undo()
        {
            if (Target == null || Target.Canvas == null || !Target.Canvas.CanUndo) return false;
            EndAll();
            Target.Canvas.Undo();
            Regions?.Request(Target.Canvas);
            return true;
        }

        /// <summary>Wipes the marker ink (and with it the regions).</summary>
        public void ClearInk()
        {
            if (Target == null || Target.Canvas == null) return;
            Target.Canvas.PushUndo();
            Target.Canvas.ClearInk();
            Regions?.Request(Target.Canvas);
        }

        void OnDestroy()
        {
            Regions?.Dispose();
            if (Instance == this) Instance = null;
        }
    }

    /// <summary>One-Euro filter (Casiez et al. 2012) for a point: steady when slow, responsive when fast.</summary>
    public sealed class OneEuro3
    {
        readonly float m_MinCutoff, m_Beta;
        const float k_DerivativeCutoff = 1f;
        Vector3 m_X, m_DX;
        bool m_Has;

        public OneEuro3(float minCutoff, float beta)
        {
            m_MinCutoff = minCutoff;
            m_Beta = beta;
        }

        public void Reset() => m_Has = false;

        public Vector3 Filter(Vector3 x, float dt)
        {
            if (!m_Has || dt <= 0f)
            {
                m_X = x;
                m_DX = Vector3.zero;
                m_Has = true;
                return x;
            }
            m_DX = Vector3.Lerp(m_DX, (x - m_X) / dt, Alpha(k_DerivativeCutoff, dt));
            m_X = Vector3.Lerp(m_X, x, Alpha(m_MinCutoff + m_Beta * m_DX.magnitude, dt));
            return m_X;
        }

        static float Alpha(float cutoff, float dt) => 1f / (1f + 1f / (MathUtil.TwoPi * cutoff * dt));
    }
}
