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

    /// <summary>
    /// Turns tools touching the pumpkin into carving. A tool's tip, the direction it points and its
    /// up come from wherever it is held: a floating tool in your hand (<see cref="ToolRack"/>), the
    /// fingertip itself (Fingertip mode), or a pointer's ray (mouse, emulator). Every tool works
    /// in 3D, in the pumpkin's carve volume, so the angle you hold it at is the angle it cuts:
    ///  - Marker: draws on the skin. Shapes you close off become regions (dotted outlines).
    ///  - Knife: stab it in, then saw (in and out, back and forth) to make progress; the cut moves
    ///    towards your hand only as fast as you saw, is drawn towards a nearby marker line, and
    ///    wobbles a little like a real blade. Push deeper to cut deeper.
    ///  - Gouge / Etcher: scoop or peel at the tip, digging in gradually however hard you push; a
    ///    stroke that starts inside a marked region stays inside it. The etcher only takes the skin.
    ///  - Drill / Stamps: bore or press in along the tool's own axis (and twist), progressively.
    ///  - Regrow: puts flesh back.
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
        public float GougeDepth { get; set; } = 0.62f;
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
            public FloatingTool Held;      // a floating tool in a hand (its model shows the stuck knife)
            public bool Ray;               // a ray: no sawing needed, no rearming
        }

        /// <summary>What one pointer's tool is doing.</summary>
        sealed class Work
        {
            public CarveTool Tool;
            public bool On;
            public float LastTouch, OutSince = -1f, EndedAt = -10f, Size;
            public bool NeedsRetract;
            // marker / brushes
            public Vector2 LastUV, StartUV;
            public float Length;
            public bool HasLast;
            public Vector3 LastCenter;
            public float EffPen, LastRegionRequest, SinceDebris;
            public int Region = -1;
            // knife
            public Vector2 CutUV;
            public Vector3 LastTipL, AxisL;
            public float Budget, Depth, MaxDepth;
            public bool Through;
            public int GuideRegion = -1;
            // drill / stamp
            public Vector3 Entry, UpL;
        }

        // Tuning (metres, seconds).
        const float k_Stab = 0.003f;            // knife / drill / stamp engage this far in
        const float k_Touch = -0.0012f;         // marker draws from just above the skin (ink spreads)
        const float k_LossGrace = 0.08f;        // out of contact this long ends a stroke
        const float k_GuideReach = 0.012f;      // a marker line this close pulls the knife
        const float k_MaxSawBudget = 0.03f;

        readonly Dictionary<Pointer, Work> m_Work = new Dictionary<Pointer, Work>();
        readonly Dictionary<Pointer, RaycastHit> m_Hover = new Dictionary<Pointer, RaycastHit>();
        readonly Dictionary<Pointer, RaycastHit> m_RayHits = new Dictionary<Pointer, RaycastHit>();
        readonly Dictionary<Pointer, OneEuro3> m_TipFilters = new Dictionary<Pointer, OneEuro3>();
        readonly List<Contact> m_Contacts = new List<Contact>();
        readonly HashSet<Pointer> m_Seen = new HashSet<Pointer>();
        readonly List<Pointer> m_Ended = new List<Pointer>();
        ToolVisualizer m_Visual;
        InputHub m_Input;

        /// <summary>Where a knife is stuck in its slot (the held tool's model is drawn there instead of in your hand).</summary>
        public readonly Dictionary<FloatingTool, Pose> StuckPoses = new Dictionary<FloatingTool, Pose>();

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
                if (m_Work.TryGetValue(c.P, out var w) && w.On && w.Region > 0) { glowRegion = w.Region; glow = 1f; }
            }
            // Pointers whose tool went away mid-stroke.
            m_Ended.Clear();
            foreach (var kv in m_Work)
                if (!m_Seen.Contains(kv.Key) && kv.Value.On && Time.time - kv.Value.LastTouch > k_LossGrace) m_Ended.Add(kv.Key);
            foreach (var p in m_Ended) End(p);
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
                        case CarveTool.Marker: push = 0.0004f; break;
                        case CarveTool.Etcher:
                        case CarveTool.Regrow: push = 0.004f; break;
                        case CarveTool.Gouge: push = GougeDepth * thickness; break;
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
                case CarveTool.Marker: Marker(c, w, pen, uv, inWall); break;
                case CarveTool.Knife: Knife(c, w, pen, uv, inWall, scale); break;
                case CarveTool.Drill:
                case CarveTool.Stamp: Press(c, w, pen, uv, inWall, scale); break;
                default: Brush(c, w, pen, uv, inWall, scale); break;
            }
        }

        bool Contacting(Work w, bool touching)
        {
            if (touching) { w.LastTouch = Time.time; w.OutSince = -1f; return true; }
            return Time.time - w.LastTouch <= k_LossGrace;
        }

        // ---- Marker ----------------------------------------------------------------------------------

        void Marker(in Contact c, Work w, float pen, Vector2 uv, bool inWall)
        {
            bool touching = pen > k_Touch && inWall;
            var brush = BrushStroke.Marker(CarveTools.Get(CarveTool.Marker).Radius * c.Size);
            if (!w.On)
            {
                if (!touching) return;
                Begin(c.P, w, uv);
                w.Size = c.Size; // the closing segment (CloseLoop) draws at this width
                Target.Canvas.Segment(uv, uv, brush);
                w.LastRegionRequest = Time.time;
                return;
            }
            if (!Contacting(w, touching)) { End(c.P); return; }
            if (!touching) return;
            float dist = SurfaceDistance(w.LastUV, uv);
            if (dist > 0.0006f)
            {
                Target.Canvas.Segment(w.LastUV, uv, brush);
                w.LastUV = uv;
                w.Length += dist;
                Feedback(c, w, Target.SurfacePoint(Wrap(uv)), dist / Mathf.Max(Time.deltaTime, 1e-3f), 0.35f);
            }
            // Outlines update as you draw, not only when you lift the pen.
            if (Time.time - w.LastRegionRequest > 0.4f)
            {
                w.LastRegionRequest = Time.time;
                Regions?.Request(Target.Canvas);
            }
        }

        // ---- Knife -----------------------------------------------------------------------------------

        void Knife(in Contact c, Work w, float pen, Vector2 uv, bool inWall, float scale)
        {
            var pk = Target;
            var tipL = pk.transform.InverseTransformPoint(c.Tip);
            var axisL = pk.transform.InverseTransformDirection(c.Axis).normalized;
            float kerf = CarveTools.Get(CarveTool.Knife).Radius * c.Size / scale;
            // Where the blade enters the skin (a slanted blade's tip is well off to the side of it).
            if (pen > 0f)
            {
                var n = pk.SurfaceNormal(Wrap(uv));
                float cos = Mathf.Max(0.3f, Vector3.Dot(c.Axis.normalized, -n));
                pk.Penetration(c.Tip - c.Axis.normalized * (pen / cos), out var stabUV);
                uv = new Vector2(uv.x + MathUtil.WrapDelta(stabUV.x - uv.x), stabUV.y);
            }
            if (!w.On)
            {
                if (pen < k_Stab || !inWall) return;
                // Stab: the cut starts on the nearest marker line if there's one close by.
                w.GuideRegion = c.Region;
                Begin(c.P, w, uv);
                w.CutUV = Guide(uv, w, c.Region);
                w.LastUV = w.CutUV;
                w.LastTipL = tipL;
                w.AxisL = axisL;
                w.Budget = c.Ray ? 1f : 0.004f;
                w.Depth = BladeDepth(tipL, w);
                w.MaxDepth = w.Depth;
                w.Through = false;
                Blade(w, w.CutUV, w.Depth, kerf);
                AudioDirector.Instance?.Play(Sfx.Stamp, c.Tip, 1.6f, 0.35f);
                InputHub.Instance?.Platform?.Haptic(c.P.IsRight, 0.35f, 0.03f);
                return;
            }
            bool touching = pen > -0.003f && inWall;
            if (!Contacting(w, touching)) { End(c.P); return; }

            // Sawing: in-and-out along the blade counts most, back-and-forth some; pushing alone
            // barely cuts. (A ray carves freely: there's no hand to saw with.)
            var d = tipL - w.LastTipL;
            w.LastTipL = tipL;
            float pump = Mathf.Abs(Vector3.Dot(d, w.AxisL)) * scale;
            float lateral = Vector3.ProjectOnPlane(d, w.AxisL).magnitude * scale;
            w.Budget = c.Ray ? 1f : Mathf.Min(w.Budget + pump * 1.6f + lateral * 0.45f + 0.0015f * Time.deltaTime, k_MaxSawBudget);
            float sawSpeed = (pump + lateral) / Mathf.Max(Time.deltaTime, 1e-3f);

            // Where the blade would cross the skin now: the tip slid back along the blade to the plane
            // of the current cut (a slanted blade stays slanted; only moving the hand moves it).
            var cutL = SurfaceLocal(w.CutUV);
            var entryL = tipL - w.AxisL * Vector3.Dot(tipL - cutL, w.AxisL);
            pk.Penetration(pk.transform.TransformPoint(entryL), out var entryUV);
            entryUV.x = w.CutUV.x + MathUtil.WrapDelta(entryUV.x - w.CutUV.x);
            var target = Guide(entryUV, w, c.Region);
            target.x = w.CutUV.x + MathUtil.WrapDelta(target.x - w.CutUV.x);
            float dist = SurfaceDistance(w.CutUV, target);
            float depth = BladeDepth(tipL, w);
            // The whole saw stroke cuts: the blade reaches its deepest point every pump, so the slit
            // goes as deep as the deepest recent reach, not wherever the blade happens to be.
            float prevMax = w.MaxDepth;
            w.MaxDepth = Mathf.Max(depth, w.MaxDepth - 0.05f / scale * Time.deltaTime);
            // Once the blade has broken through the wall it keeps cutting through as you saw on,
            // until it's drawn mostly out.
            var nrm = pk.Shape.Normal(Mathf.Repeat(w.CutUV.x, 1f), Mathf.Clamp01(w.CutUV.y));
            float cosIn = Mathf.Max(0.3f, Vector3.Dot(w.AxisL, -nrm));
            float throughDepth = pk.Shape.Thickness / cosIn + 0.002f / scale;
            if (w.MaxDepth >= throughDepth) w.Through = true;
            if (w.Through && depth < throughDepth * 0.45f) w.Through = false;
            if (w.Through) w.MaxDepth = Mathf.Max(w.MaxDepth, throughDepth);
            float step = Mathf.Min(dist, w.Budget, c.Ray ? 0.02f : 0.006f);
            if (step > 1e-5f && dist > 1e-5f)
            {
                var next = Vector2.Lerp(w.CutUV, target, step / dist);
                w.Budget -= step;
                // Sweep the blade along the way so the slit is continuous.
                int n = Mathf.Clamp(Mathf.CeilToInt(step / 0.0009f), 1, 12);
                for (int i = 1; i <= n; i++) Blade(w, Vector2.Lerp(w.CutUV, next, i / (float)n), w.MaxDepth, kerf);
                w.CutUV = next;
                w.SinceDebris += step;
                pk.NoteCarving(Wrap(next), step);
            }
            if (w.MaxDepth > prevMax + 0.0008f / scale)
            {
                // Pushing deeper cuts deeper right where the blade is.
                Blade(w, w.CutUV, w.MaxDepth, kerf);
            }
            w.Depth = depth;
            w.LastUV = w.CutUV;
            // The blade turns only slowly once it's in the flesh.
            w.AxisL = Vector3.Slerp(w.AxisL, axisL, 1f - Mathf.Exp(-Time.deltaTime / 0.25f)).normalized;

            var entryW = pk.transform.TransformPoint(SurfaceLocal(w.CutUV));
            var axisW = pk.transform.TransformDirection(w.AxisL).normalized;
            if (c.Held != null)
                StuckPoses[c.Held] = new Pose(entryW + axisW * Mathf.Max(depth * scale, 0.002f), Quaternion.LookRotation(axisW, c.Up));
            Feedback(c, w, entryW, sawSpeed, Mathf.Clamp01(sawSpeed / 0.25f) * 0.75f);
            if (w.SinceDebris > 0.006f)
            {
                w.SinceDebris = 0f;
                CarveFX.Instance?.Debris(entryW, pk.SurfaceNormal(Wrap(w.CutUV)), 1);
                InputHub.Instance?.Platform?.Haptic(c.P.IsRight, 0.2f, 0.02f);
            }
        }

        /// <summary>How far the tip is past the cut's entry point along the blade (local units).</summary>
        float BladeDepth(Vector3 tipL, Work w)
        {
            float d = Vector3.Dot(tipL - SurfaceLocal(w.CutUV), w.AxisL);
            return Mathf.Clamp(d, 0f, 0.06f / Mathf.Max(Target.transform.lossyScale.x, 1e-4f));
        }

        /// <summary>The blade as a thin capsule from just outside the skin to its tip.</summary>
        void Blade(Work w, Vector2 uv, float depth, float kerf)
        {
            if (depth <= 0f) return;
            var s = SurfaceLocal(uv);
            float scale = Mathf.Max(Target.transform.lossyScale.x, 1e-4f);
            Target.Canvas.Capsule(s - w.AxisL * (0.006f / scale), s + w.AxisL * depth, kerf);
        }

        /// <summary>
        /// Pulls a cut towards a nearby marker line (and keeps to that line's region once it's
        /// found), a little imperfectly: it wobbles, and strays a bit with the hand.
        /// </summary>
        Vector2 Guide(Vector2 desired, Work w, int only)
        {
            if (Regions == null || !Regions.HasRegions) return desired;
            int region = only > 0 ? only : w.GuideRegion;
            if (!Regions.Nearest(desired, k_GuideReach, region, out var best, out int found, out float dist)) return desired;
            if (w.GuideRegion <= 0) w.GuideRegion = found;
            float pull = Mathf.Lerp(0.88f, 0.55f, dist / k_GuideReach);
            var t = Vector2.Lerp(desired, best, pull);
            // A hand-carved wobble of about half a millimetre.
            var m = Target.Shape.Metric(Mathf.Repeat(t.x, 1f), Mathf.Clamp(t.y, 0.02f, 0.98f));
            float n1 = Mathf.PerlinNoise(Time.time * 2.3f, 0.37f) - 0.5f, n2 = Mathf.PerlinNoise(0.81f, Time.time * 2.1f) - 0.5f;
            t += new Vector2(n1 * 0.001f / m.x, n2 * 0.001f / m.y);
            return t;
        }

        // ---- Gouge / etcher / regrow ------------------------------------------------------------------

        void Brush(in Contact c, Work w, float pen, Vector2 uv, bool inWall, float scale)
        {
            var pk = Target;
            var spec = CarveTools.Get(c.Tool);
            bool touching = pen > 0.0005f && inWall;
            if (!w.On)
            {
                if (!touching) return;
                Begin(c.P, w, uv);
                // A stroke that starts inside a marked region stays in it (outside ones stay outside).
                w.Region = c.Region > 0 ? c.Region : c.Tool != CarveTool.Regrow && Regions != null && Regions.HasRegions ? Regions.RegionAt(Wrap(uv)) : -1;
                w.EffPen = 0f;
                w.HasLast = false;
            }
            if (!Contacting(w, touching)) { End(c.P); return; }
            if (!touching) return;
            // Digs in gradually however hard it's pushed: deliberate, never a sudden crater.
            float rate = c.Tool == CarveTool.Gouge ? 0.02f : 0.05f;
            w.EffPen = Mathf.Min(Mathf.Max(pen, 0f), w.EffPen + rate * Time.deltaTime);
            float r = spec.Radius * c.Size;
            var tipL = pk.transform.InverseTransformPoint(c.Tip);
            var axisL = pk.transform.InverseTransformDirection(c.Axis).normalized;
            // The tool's round end touches down at the effective depth.
            var centerL = tipL - axisL * ((pen - w.EffPen + r) / scale);
            if (w.HasLast)
            {
                // ...and follows the hand at a steady pace.
                float max = (c.Ray ? 0.4f : 0.15f) * Time.deltaTime / scale;
                var delta = centerL - w.LastCenter;
                if (delta.magnitude > max) centerL = w.LastCenter + delta.normalized * max;
            }
            float maxDepth = c.Tool == CarveTool.Gouge ? GougeDepth : c.Tool == CarveTool.Etcher ? StencilCarver.EtchDepth : 2f;
            Target.Canvas.Capsule(w.HasLast ? w.LastCenter : centerL, centerL, r / scale, maxDepth, w.Region, c.Tool == CarveTool.Regrow);
            float moved = w.HasLast ? (centerL - w.LastCenter).magnitude * scale : 0f;
            w.LastCenter = centerL;
            w.HasLast = true;
            w.LastUV = uv;
            var pos = pk.transform.TransformPoint(centerL);
            if (c.Tool != CarveTool.Regrow) pk.NoteCarving(Wrap(uv), moved + 0.0002f);
            w.SinceDebris += moved;
            Feedback(c, w, pos, moved / Mathf.Max(Time.deltaTime, 1e-3f), 0.6f);
            if (w.SinceDebris > 0.006f)
            {
                w.SinceDebris = 0f;
                if (c.Tool == CarveTool.Regrow) CarveFX.Instance?.Sparkle(pos, 3);
                else CarveFX.Instance?.Debris(pos, pk.SurfaceNormal(Wrap(uv)), c.Tool == CarveTool.Gouge ? 3 : 1);
                InputHub.Instance?.Platform?.Haptic(c.P.IsRight, c.Tool == CarveTool.Gouge ? 0.35f : 0.2f, 0.025f);
            }
        }

        // ---- Drill / stamp -------------------------------------------------------------------------------

        void Press(in Contact c, Work w, float pen, Vector2 uv, bool inWall, float scale)
        {
            var pk = Target;
            var tipL = pk.transform.InverseTransformPoint(c.Tip);
            if (!w.On)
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
                AudioDirector.Instance?.Play(c.Tool == CarveTool.Drill ? Sfx.Drill : Sfx.Stamp, c.Tip);
            }
            bool touching = pen > -0.003f && inWall;
            if (!Contacting(w, touching)) { End(c.P); return; }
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
            if (c.Tool == CarveTool.Drill) AudioDirector.Instance?.SetLoop(Loop.Knife, 0.4f, c.Tip, 1.8f);
        }

        // ---- Strokes -------------------------------------------------------------------------------------

        void Begin(Pointer p, Work w, Vector2 uv)
        {
            w.On = true;
            w.LastUV = uv;
            w.StartUV = uv;
            w.Length = 0f;
            w.LastTouch = Time.time;
            w.OutSince = -1f;
            w.SinceDebris = 0f;
            w.Region = -1;
            w.HasLast = false;
            Target.Canvas.PushUndo();
            if (LogStrokes) Debug.Log($"[Stroke] t={Time.time:F2} begin {w.Tool} uv={uv}");
        }

        void End(Pointer p)
        {
            if (!m_Work.TryGetValue(p, out var w) || !w.On) return;
            w.On = false;
            w.EndedAt = Time.time;
            w.NeedsRetract = w.Tool == CarveTool.Knife || w.Tool == CarveTool.Drill || w.Tool == CarveTool.Stamp;
            var spec = CarveTools.Get(w.Tool);
            if (w.Tool == CarveTool.Marker)
            {
                CloseLoop(w);
                Regions?.Request(Target.Canvas);
            }
            else if (spec.Cuts && Carver != null) Carver.RequestIslandCheck();
            AudioDirector.Instance?.SetLoop(spec.Sound, 0f);
            if (w.Tool == CarveTool.Drill) AudioDirector.Instance?.SetLoop(Loop.Knife, 0f);
            StrokeCount++;
            if (LogStrokes) Debug.Log($"[Stroke] t={Time.time:F2} end {w.Tool}");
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
            AudioDirector.Instance?.SetLoop(spec.Sound, Mathf.Lerp(0.08f, 0.7f, Mathf.InverseLerp(0f, 0.15f, speed)) * loudness, pos, c.Tool == CarveTool.Marker ? pitch * 1.6f : pitch);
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

        /// <summary>A fingertip knife stuck in its slot: where to draw it.</summary>
        public bool TryGetStuckKnife(Pointer p, out Pose pose)
        {
            pose = default;
            if (!m_Work.TryGetValue(p, out var w) || !w.On || w.Tool != CarveTool.Knife || Target == null) return false;
            var entry = Target.transform.TransformPoint(SurfaceLocal(w.CutUV));
            var axis = Target.transform.TransformDirection(w.AxisL).normalized;
            pose = new Pose(entry + axis * Mathf.Max(w.Depth * Target.transform.lossyScale.x, 0.002f), Quaternion.LookRotation(axis, p.TipUp));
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
