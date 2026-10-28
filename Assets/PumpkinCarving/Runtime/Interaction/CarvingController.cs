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
    /// Turns touch into carving on the active pumpkin. The tool rides on your index fingertip (or a
    /// controller's tip); touch the skin to carve, and with the gouge push deeper to scoop deeper.
    ///
    /// Anything that can touch carves only by touch: steering a cut by gaze + pinch was too jittery,
    /// so on the headset a pinch on the pumpkin grabs the turntable instead. Pointers without a tip
    /// (the mouse, the PICO Emulator's stand-in hand) still carve along their ray.
    ///
    /// The fingertip path is cleaned up before it reaches the mask:
    ///  - a One-Euro filter removes tracking jitter without lagging fast strokes;
    ///  - contact is judged against the envelope over the lobe crests, so a stroke glides across the
    ///    grooves between lobes instead of breaking up where the surface suddenly dips away;
    ///  - samples are drawn as a smooth curve a few frames behind the finger, and those taken while
    ///    the finger pulls away are dropped when the stroke ends, so lifting off leaves no tail;
    ///  - after a stroke the fingertip must pull back out (or move well away) and wait a moment
    ///    before it can start another, so the bounce of a lift can't restart the cut.
    /// </summary>
    public sealed class CarvingController : MonoBehaviour
    {
        public static CarvingController Instance { get; private set; }

        public Pumpkin Target { get; private set; }
        public PumpkinCarver Carver { get; private set; }
        /// <summary>Takes pinches on the pumpkin from pointers that carve by touch (it spins the turntable).</summary>
        public Workbench Bench { get; set; }
        public CarveTool Tool { get; private set; } = CarveTool.Knife;
        public StampShape Stamp { get; private set; } = StampShape.Star;
        public float SizeScale { get; set; } = 1f;
        public float GougeDepth { get; set; } = 0.62f;
        public bool Locked { get; set; }
        public bool Active { get; set; } = true;
        public event Action<CarveTool> ToolChanged;
        public event Action StrokeFinished;
        /// <summary>Someone tried to carve while the tools are put away (<see cref="Active"/> false).</summary>
        public event Action BlockedAttempt;
        /// <summary>A pinch on the pumpkin from a pointer that carves by touch.</summary>
        public event Action PinchedPumpkin;
        public int StrokeCount { get; private set; }
        /// <summary>Logs each stroke's start and end (autopilot touch test).</summary>
        public static bool LogStrokes;

        // Tuning (meters, seconds).
        const float k_StartPen = 0.002f;        // this far into the skin starts a stroke
        const float k_HullSlack = 0.005f;       // keep carving up to this far outside the crest envelope
        const float k_LossGrace = 0.07f;        // out of contact this long ends a stroke
        const float k_LiftSpeed = 0.05f;        // outward tip speed that counts as lifting off (m/s)...
        const float k_LiftTravel = 0.0025f;     // ...once it has also come this far out from its recent deepest point
        const float k_CommitDelay = 0.035f;     // drawing trails the finger by this much
        const float k_MinStep = 0.0006f;        // samples closer than this are merged
        const float k_JumpStep = 0.03f;         // a sample this far from the last is a tracking jump
        const float k_Rearm = 0.35f;            // cooldown after a stroke
        const float k_RetractDistance = 0.012f; // ... then pull back this far outside the crests
        const float k_MoveAway = 0.03f;         // ... or move this far sideways
        const float k_ReleaseTrim = 0.06f;      // pinch strokes: drop what was drawn while the pinch opened

        struct Sample
        {
            public Vector2 UV;      // u unwrapped so consecutive samples never jump across the seam
            public float Time;
            public float Depth;     // gouge depth fraction at this sample
            public bool Lifting;    // taken while the tip was moving out of the skin
        }

        sealed class Stroke
        {
            public Pointer P;
            public bool Direct, SingleShot, Drawn;
            public Vector2 UV;      // latest sample
            public float LastContact, SinceDebris, Depth;
            public readonly List<Sample> Points = new List<Sample>();
            public int Committed;
        }

        /// <summary>Filtered fingertip and re-arm state, per pointer.</summary>
        sealed class TipState
        {
            public readonly OneEuro3 Filter = new OneEuro3(1.8f, 14f);
            public bool Valid;
            public Vector3 Tip;
            public Vector2 UV;
            public float Pen, PenVel, HullPen, PeakHull;
            public bool WaitRearm, Retracted, MovedAway;
            public float RearmAt;
            public Vector3 EndTip;
        }

        readonly Dictionary<Pointer, Stroke> m_Strokes = new Dictionary<Pointer, Stroke>();
        readonly Dictionary<Pointer, RaycastHit> m_Hover = new Dictionary<Pointer, RaycastHit>();
        readonly Dictionary<Pointer, TipState> m_Tips = new Dictionary<Pointer, TipState>();
        readonly Dictionary<Pointer, float> m_RayRearm = new Dictionary<Pointer, float>();
        readonly HashSet<Pointer> m_Spinning = new HashSet<Pointer>();
        readonly List<Vector2> m_Curve = new List<Vector2>();
        ToolVisualizer m_Visual;
        InputHub m_Input;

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
            if (Tool == CarveTool.Stamp) m_Visual.Rebuild();
            ToolChanged?.Invoke(Tool);
        }

        public bool IsCarving => m_Strokes.Count > 0;
        public bool CanCarve => Active && !Locked && Target != null && Target.Canvas != null;

        /// <summary>Pointers that can touch carve only by touch; the others carve along their ray.</summary>
        public static bool RayCarves(Pointer p) => !p.HasTip;

        bool IsNearPumpkin(Vector3 tip)
        {
            if (Target == null || !Active) return false;
            float pen = Target.Penetration(tip, out _);
            return pen > -0.06f && pen < Target.Shape.Thickness + 0.05f;
        }

        /// <summary>The smoothed fingertip the carving follows (the tool model is drawn there too).</summary>
        public bool TryGetTip(Pointer p, out Vector3 tip)
        {
            if (m_Tips.TryGetValue(p, out var ts) && ts.Valid) { tip = ts.Tip; return true; }
            tip = p.Tip;
            return p.HasTip;
        }

        // ---- Ray ---------------------------------------------------------------------------------------

        internal void OnRayHover(Pointer p, in RaycastHit hit)
        {
            if (RayCarves(p)) m_Hover[p] = hit;
        }

        internal void OnRayHoverExit(Pointer p) => m_Hover.Remove(p);

        internal void OnRaySelect(Pointer p, in RaycastHit hit)
        {
            if (!RayCarves(p))
            {
                // A pinch on the pumpkin turns it on its turntable.
                m_Spinning.Add(p);
                Bench?.OnSelect(p, hit);
                if (Active && !Locked) PinchedPumpkin?.Invoke();
                return;
            }
            if (!Active && !Locked) Blocked();
            if (!CanCarve || m_Strokes.ContainsKey(p)) return;
            if (m_RayRearm.TryGetValue(p, out float until) && Time.time < until) return;
            Begin(p, hit.textureCoord, false, 0f);
        }

        internal void OnRayDrag(Pointer p)
        {
            if (m_Spinning.Contains(p)) { Bench?.OnDrag(p); return; }
            if (!m_Strokes.TryGetValue(p, out var s) || s.Direct) return;
            if (Target.Raycast(p.Ray, 10f, out var hit)) AddSample(s, hit.textureCoord, 0f, false);
        }

        internal void OnRayRelease(Pointer p)
        {
            if (m_Spinning.Remove(p)) { Bench?.OnRelease(p); return; }
            if (!m_Strokes.TryGetValue(p, out var s) || s.Direct) return;
            // Opening a pinch (or letting go of a trigger) tugs the ray: drop the last moment of it.
            if (p.Kind != PointerKind.Mouse) TrimAfter(s, Time.time - k_ReleaseTrim);
            End(p, false);
        }

        // ---- Touch -------------------------------------------------------------------------------------

        void Update()
        {
            if (m_Input == null) return;
            float now = Time.time, dt = Mathf.Max(Time.deltaTime, 1e-4f);
            foreach (var p in m_Input.All) UpdateTip(p, dt, now);

            if (!CanCarve)
            {
                if (m_Strokes.Count > 0) EndAll();
                if (!Active && !Locked && Target != null) CheckBlockedTouch();
                return;
            }

            float thickness = Target.Shape.Thickness * Target.transform.lossyScale.x;
            foreach (var p in m_Input.All)
            {
                m_Strokes.TryGetValue(p, out var s);
                if (s != null && !s.Direct) continue;
                var ts = Tip(p);
                if (!ts.Valid || p.Captured != null)
                {
                    if (s != null) End(p, true);
                    continue;
                }
                bool notThrough = ts.Pen < thickness + 0.035f;
                bool lifting = ts.PenVel < -k_LiftSpeed && ts.PeakHull - ts.HullPen > k_LiftTravel;
                if (s != null)
                {
                    // Pulling out past the crests is a lift: stop now and drop the samples taken on the
                    // way out, rather than gliding on and carving the slide.
                    if (lifting && ts.HullPen < -0.0015f)
                    {
                        if (LogStrokes) Debug.Log($"[Stroke] t={now:F2} lift end pen={ts.Pen * 1000f:F1}mm hull={ts.HullPen * 1000f:F1}mm vel={ts.PenVel:F2}");
                        End(p, true);
                        continue;
                    }
                    // In the skin, or gliding over a groove just above the crest envelope.
                    bool contact = notThrough && (ts.Pen > 0f || (ts.HullPen > -k_HullSlack && !lifting));
                    if (contact)
                    {
                        s.LastContact = now;
                        AddSample(s, ts.UV, ts.Pen, lifting);
                    }
                    else if (now - s.LastContact > k_LossGrace)
                    {
                        if (LogStrokes) Debug.Log($"[Stroke] contact lost pen={ts.Pen * 1000f:F1}mm hull={ts.HullPen * 1000f:F1}mm vel={ts.PenVel:F2}");
                        End(p, true);
                    }
                }
                else if (Armed(ts, now) && notThrough && ts.Pen > k_StartPen && !lifting)
                {
                    if (LogStrokes) Debug.Log($"[Stroke] t={now:F2} begin pen={ts.Pen * 1000f:F1}mm hull={ts.HullPen * 1000f:F1}mm vel={ts.PenVel:F2} uv={ts.UV}");
                    Begin(p, ts.UV, true, ts.Pen);
                }
            }

            foreach (var s in m_Strokes.Values) Commit(s, false);
        }

        TipState Tip(Pointer p)
        {
            if (!m_Tips.TryGetValue(p, out var ts)) m_Tips[p] = ts = new TipState();
            return ts;
        }

        void UpdateTip(Pointer p, float dt, float now)
        {
            var ts = Tip(p);
            if (!p.Active || !p.HasTip || Target == null)
            {
                ts.Valid = false;
                ts.Filter.Reset();
                return;
            }
            ts.Tip = ts.Filter.Filter(p.Tip, dt);
            float pen = Target.Penetration(ts.Tip, out var uv);
            float hullPen = pen + Target.Shape.RibDip(uv.x, uv.y) * Target.transform.lossyScale.x;
            // Speed in and out of the crest envelope: unlike the skin itself, it doesn't fall away
            // when the finger slides over a groove, so sideways motion never reads as a lift.
            float vel = ts.Valid ? (hullPen - ts.HullPen) / dt : 0f;
            ts.PenVel = Mathf.Lerp(ts.PenVel, vel, 1f - Mathf.Exp(-dt / 0.04f));
            // Deepest point lately (forgets at 3 cm/s), to tell a real lift from tracking jitter.
            ts.PeakHull = ts.Valid ? Mathf.Max(hullPen, ts.PeakHull - 0.03f * dt) : hullPen;
            ts.Pen = pen;
            ts.UV = uv;
            ts.HullPen = hullPen;
            ts.Valid = true;
            if (ts.WaitRearm)
            {
                if (ts.HullPen < -k_RetractDistance) ts.Retracted = true;
                if ((ts.Tip - ts.EndTip).magnitude > k_MoveAway) ts.MovedAway = true;
            }
        }

        /// <summary>A fingertip can start a new stroke once it has pulled out (or moved away) and the cooldown is over.</summary>
        static bool Armed(TipState ts, float now)
        {
            if (!ts.WaitRearm) return true;
            if (now < ts.RearmAt || !(ts.Retracted || ts.MovedAway)) return false;
            if (LogStrokes) Debug.Log($"[Stroke] re-armed t={now:F2} retracted={ts.Retracted} moved={ts.MovedAway}");
            ts.WaitRearm = false;
            return true;
        }

        float m_LastBlocked = -10f;

        void Blocked()
        {
            if (Time.time - m_LastBlocked < 4f) return;
            m_LastBlocked = Time.time;
            BlockedAttempt?.Invoke();
        }

        void CheckBlockedTouch()
        {
            foreach (var p in m_Input.All)
            {
                if (!p.Active || !p.HasTip || p.Captured != null || !m_Tips.TryGetValue(p, out var ts) || !ts.Valid) continue;
                if (ts.Pen > 0.004f && ts.Pen < Target.Shape.Thickness * Target.transform.lossyScale.x + 0.035f) { Blocked(); return; }
            }
        }

        // ---- Strokes -------------------------------------------------------------------------------------

        void Begin(Pointer p, Vector2 uv, bool direct, float pen)
        {
            var spec = CarveTools.Get(Tool);
            var s = new Stroke
            {
                P = p, Direct = direct, UV = uv, LastContact = Time.time, SingleShot = spec.SingleShot,
                Depth = direct ? DepthFromPen(pen) : GougeDepth,
            };
            m_Strokes[p] = s;
            if (spec.SingleShot)
            {
                Target.Canvas.PushUndo();
                s.Drawn = true;
                SingleShot(uv);
                return;
            }
            s.Points.Add(new Sample { UV = uv, Time = Time.time, Depth = s.Depth });
            Feedback(s, true, 0f);
        }

        float DepthFromPen(float pen)
        {
            float thickness = Target.Shape.Thickness * Target.transform.lossyScale.x;
            return Mathf.Clamp(Mathf.Max(pen, 0f) / thickness * 1.25f, 0.25f, 0.85f);
        }

        void AddSample(Stroke s, Vector2 uv, float pen, bool lifting)
        {
            if (s.SingleShot) return;
            uv.x = s.UV.x + MathUtil.WrapDelta(uv.x - s.UV.x);
            float dist = SurfaceDistance(s.UV, uv);
            if (s.Direct)
            {
                // Depth follows the finger smoothly, so ribs don't make the gouge ripple.
                float k = 1f - Mathf.Exp(-Time.deltaTime / 0.06f);
                s.Depth = Mathf.Lerp(s.Depth, DepthFromPen(pen), k);
            }
            if (dist < k_MinStep)
            {
                // Holding still: keep the latest flag so a lift that starts here is recognised.
                if (s.Points.Count > s.Committed) { var last = s.Points[s.Points.Count - 1]; last.Lifting = lifting; s.Points[s.Points.Count - 1] = last; }
                Feedback(s, false, 0f);
                return;
            }
            if (dist > k_JumpStep)
            {
                // Tracking glitch: finish what we have and carry on from here without a long gash.
                Commit(s, true);
                s.Points.Clear();
                s.Committed = 0;
            }
            s.UV = uv;
            s.Points.Add(new Sample { UV = uv, Time = Time.time, Depth = s.Depth, Lifting = lifting });
            Feedback(s, false, dist / Mathf.Max(Time.deltaTime, 1e-3f));
        }

        float SurfaceDistance(Vector2 a, Vector2 b)
        {
            var metric = Target.Shape.Metric(Mathf.Repeat(a.x, 1f), Mathf.Clamp(a.y, 0.02f, 0.98f)) * Target.transform.lossyScale.x;
            float du = (b.x - a.x) * metric.x, dv = (b.y - a.y) * metric.y;
            return Mathf.Sqrt(du * du + dv * dv);
        }

        void TrimAfter(Stroke s, float time)
        {
            while (s.Points.Count > Mathf.Max(s.Committed, 1) && s.Points[s.Points.Count - 1].Time > time)
                s.Points.RemoveAt(s.Points.Count - 1);
        }

        /// <summary>
        /// Draws due samples as a centripetal Catmull-Rom curve. Normally one sample of look-ahead is
        /// kept and samples are drawn once they're <see cref="k_CommitDelay"/> old; a trailing run of
        /// lifting samples waits until the stroke either carries on or ends.
        /// </summary>
        void Commit(Stroke s, bool final)
        {
            if (s.SingleShot) return;
            var pts = s.Points;
            int liftRun = 0;
            if (!final)
                for (int i = pts.Count - 1; i >= s.Committed && pts[i].Lifting; i--) liftRun++;
            int limit = final ? pts.Count : pts.Count - 1 - liftRun;
            float now = Time.time;
            m_Curve.Clear();
            float depth = s.Depth;
            while (s.Committed < limit && (final || now - pts[s.Committed].Time >= k_CommitDelay))
            {
                int k = s.Committed;
                depth = pts[k].Depth;
                if (k == 0)
                {
                    m_Curve.Add(Wrap(pts[0].UV));
                }
                else
                {
                    var p0 = pts[Mathf.Max(k - 2, 0)].UV;
                    var p1 = pts[k - 1].UV;
                    var p2 = pts[k].UV;
                    var p3 = pts[Mathf.Min(k + 1, pts.Count - 1)].UV;
                    if (m_Curve.Count == 0) m_Curve.Add(Wrap(p1));
                    int steps = Mathf.Clamp(Mathf.CeilToInt(SurfaceDistance(p1, p2) / 0.0015f), 1, 8);
                    for (int j = 1; j <= steps; j++) m_Curve.Add(Wrap(CatmullRom(p0, p1, p2, p3, j / (float)steps)));
                }
                s.Committed++;
            }
            if (m_Curve.Count == 0) return;
            if (!s.Drawn)
            {
                Target.Canvas.PushUndo();
                s.Drawn = true;
            }
            var spec = CarveTools.Get(Tool);
            Target.Canvas.Polyline(m_Curve, BrushFor(spec, s.Direct ? depth : GougeDepth));
            if (Tool != CarveTool.Regrow) Target.NoteCarving(m_Curve[m_Curve.Count - 1], m_Curve.Count * 0.0015f);
            if (m_Curve.Count > 1)
            {
                var a = m_Curve[0];
                var b = m_Curve[m_Curve.Count - 1];
                b.x = a.x + MathUtil.WrapDelta(b.x - a.x);
                s.SinceDebris += SurfaceDistance(a, b);
            }
            Debris(s, m_Curve[m_Curve.Count - 1], s.Committed <= 1);
        }

        /// <summary>Centripetal Catmull-Rom (no loops or overshoot when samples bunch up).</summary>
        static Vector2 CatmullRom(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            float d01 = Mathf.Sqrt(Mathf.Max((p1 - p0).magnitude, 1e-6f));
            float d12 = Mathf.Sqrt(Mathf.Max((p2 - p1).magnitude, 1e-6f));
            float d23 = Mathf.Sqrt(Mathf.Max((p3 - p2).magnitude, 1e-6f));
            var m1 = (p1 - p0) / d01 - (p2 - p0) / (d01 + d12) + (p2 - p1) / d12;
            var m2 = (p2 - p1) / d12 - (p3 - p1) / (d12 + d23) + (p3 - p2) / d23;
            m1 *= d12;
            m2 *= d12;
            if (p0 == p1) m1 = p2 - p1;
            if (p2 == p3) m2 = p2 - p1;
            float t2 = t * t, t3 = t2 * t;
            return (2f * t3 - 3f * t2 + 1f) * p1 + (t3 - 2f * t2 + t) * m1 + (-2f * t3 + 3f * t2) * p2 + (t3 - t2) * m2;
        }

        /// <param name="trimLift">Drop the trailing samples taken while the tip was pulling out.</param>
        void End(Pointer p, bool trimLift)
        {
            if (!m_Strokes.TryGetValue(p, out var s)) return;
            if (trimLift)
                while (s.Points.Count > Mathf.Max(s.Committed, 1) && s.Points[s.Points.Count - 1].Lifting)
                    s.Points.RemoveAt(s.Points.Count - 1);
            Commit(s, true);
            m_Strokes.Remove(p);
            var spec = CarveTools.Get(Tool);
            if (spec.Cuts && Carver != null && s.Drawn) Carver.RequestIslandCheck();
            if (m_Strokes.Count == 0) AudioDirector.Instance?.SetLoop(spec.Sound, 0f);
            if (s.Direct)
            {
                var ts = Tip(p);
                ts.WaitRearm = true;
                ts.RearmAt = Time.time + k_Rearm;
                ts.Retracted = ts.MovedAway = false;
                ts.EndTip = ts.Tip;
            }
            else
            {
                m_RayRearm[p] = Time.time + (p.Kind == PointerKind.Mouse ? 0f : k_Rearm);
            }
            if (s.Drawn)
            {
                StrokeCount++;
                StrokeFinished?.Invoke();
            }
        }

        public void EndAll()
        {
            foreach (var p in new List<Pointer>(m_Strokes.Keys)) End(p, false);
        }

        BrushStroke BrushFor(ToolSpec spec, float depth)
        {
            float r = spec.Radius * SizeScale;
            switch (Tool)
            {
                case CarveTool.Gouge: return BrushStroke.Depth(r, depth, 1);
                case CarveTool.Etcher: return BrushStroke.Depth(r, StencilCarver.EtchDepth, 0);
                case CarveTool.Regrow: return BrushStroke.Restore(r);
                default: return BrushStroke.Cut(r);
            }
        }

        void SingleShot(Vector2 uv)
        {
            var shape = Target.Shape;
            List<Vector2> ring;
            if (Tool == CarveTool.Drill)
            {
                float r = CarveTools.Get(CarveTool.Drill).Radius * SizeScale;
                var circle = StencilLibrary.Ellipse(Vector2.zero, r, r, 0f, 28);
                ring = StencilCarver.ToUV(shape, circle, uv, true);
                AudioDirector.Instance?.Play(Sfx.Drill, Target.SurfacePoint(uv));
            }
            else
            {
                var poly = CarveTools.StampPolygon(Stamp, 0.04f * SizeScale);
                ring = StencilCarver.ToUV(shape, poly, uv, true);
                AudioDirector.Instance?.Play(Sfx.Stamp, Target.SurfacePoint(uv));
            }
            Target.Canvas.Polyline(ring, BrushStroke.Cut(0.0014f));
            Target.NoteCarving(uv, 0.02f);
            Carver?.RequestIslandCheck();
            var pos = Target.SurfacePoint(uv);
            CarveFX.Instance?.Debris(pos, Target.SurfaceNormal(uv), 10);
            m_Visual.Punch();
        }

        /// <summary>Carving sound follows the finger; chips fly from where the cut is drawn.</summary>
        void Feedback(Stroke s, bool first, float speed)
        {
            var spec = CarveTools.Get(Tool);
            var pos = Target.SurfacePoint(Wrap(s.UV));
            float pitch = Mathf.Lerp(0.85f, 1.35f, Mathf.InverseLerp(0f, 0.25f, speed));
            AudioDirector.Instance?.SetLoop(spec.Sound, first ? 0.25f : Mathf.Lerp(0.15f, 0.7f, Mathf.InverseLerp(0f, 0.15f, speed)), pos, pitch);
        }

        void Debris(Stroke s, Vector2 uv, bool first)
        {
            if (s.SinceDebris <= 0.006f && !first) return;
            s.SinceDebris = 0f;
            uv = Wrap(uv);
            var pos = Target.SurfacePoint(uv);
            if (Tool == CarveTool.Regrow) CarveFX.Instance?.Sparkle(pos, 3);
            else CarveFX.Instance?.Debris(pos, Target.SurfaceNormal(uv), Tool == CarveTool.Gouge ? 3 : 1);
            InputHub.Instance?.Platform?.Haptic(s.P.IsRight, Tool == CarveTool.Gouge ? 0.35f : 0.2f, 0.025f);
        }

        static Vector2 Wrap(Vector2 uv) => new Vector2(Mathf.Repeat(uv.x, 1f), uv.y);

        // ---- Queries for visuals ----------------------------------------------------------------------

        /// <summary>Where a ray-carving cursor is (active stroke or hover), for the ghost tool and ring.</summary>
        public bool TryGetCursor(out Vector3 pos, out Vector3 normal, out bool carving, out Pointer pointer)
        {
            foreach (var kv in m_Strokes)
            {
                if (kv.Value.Direct) continue;
                var uv = Wrap(kv.Value.UV);
                pos = Target.SurfacePoint(uv);
                normal = Target.SurfaceNormal(uv);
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

        public bool TryGetDirectStroke(out Pointer p)
        {
            foreach (var kv in m_Strokes)
                if (kv.Value.Direct) { p = kv.Key; return true; }
            p = null;
            return false;
        }

        public bool Undo()
        {
            if (Target == null || Target.Canvas == null || !Target.Canvas.CanUndo) return false;
            EndAll();
            Target.Canvas.Undo();
            return true;
        }

        void OnDestroy()
        {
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
