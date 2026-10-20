using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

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
    /// Turns pointer input into carving on the active pumpkin:
    ///  - Direct: the tool rides on your index fingertip (or controller); touch the skin to carve.
    ///    For the gouge, pushing deeper scoops deeper.
    ///  - Indirect: look at the pumpkin (or point a controller) and pinch/trigger; with eye gaze the
    ///    cut then follows your pinching hand's motion across the surface, like dragging on a screen.
    /// </summary>
    public sealed class CarvingController : MonoBehaviour
    {
        public static CarvingController Instance { get; private set; }

        public Pumpkin Target { get; private set; }
        public PumpkinCarver Carver { get; private set; }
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
        public int StrokeCount { get; private set; }

        sealed class Stroke
        {
            public Pointer P;
            public bool Direct;
            public bool HandDelta;
            public Vector2 UV;
            public Vector3 Anchor;
            public float LastContact;
            public float Travel;
            public float SinceDebris;
            public bool SingleShot;
            public float Pen;
        }

        readonly Dictionary<Pointer, Stroke> m_Strokes = new Dictionary<Pointer, Stroke>();
        readonly Dictionary<Pointer, RaycastHit> m_Hover = new Dictionary<Pointer, RaycastHit>();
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

        bool IsNearPumpkin(Vector3 tip)
        {
            if (Target == null || !Active) return false;
            float pen = Target.Penetration(tip, out _);
            return pen > -0.06f && pen < Target.Shape.Thickness + 0.05f;
        }

        // ---- Ray (indirect) ------------------------------------------------------------------------

        internal void OnRayHover(Pointer p, in RaycastHit hit) => m_Hover[p] = hit;
        internal void OnRayHoverExit(Pointer p) => m_Hover.Remove(p);

        internal void OnRaySelect(Pointer p, in RaycastHit hit)
        {
            if (!Active && !Locked) Blocked();
            if (!CanCarve || m_Strokes.ContainsKey(p)) return;
            Begin(p, hit.textureCoord, false, 0f);
        }

        internal void OnRayDrag(Pointer p)
        {
            if (!m_Strokes.TryGetValue(p, out var s) || s.Direct) return;
            if (s.HandDelta)
            {
                Vector3 delta = p.DragAnchor - s.Anchor;
                s.Anchor = p.DragAnchor;
                var shape = Target.Shape;
                shape.Derivatives(s.UV.x, Mathf.Clamp(s.UV.y, 0.02f, 0.98f), out var du, out var dv);
                float scale = Target.transform.lossyScale.x;
                var tw = Target.transform.TransformDirection(du.normalized);
                var bw = Target.transform.TransformDirection(dv.normalized);
                const float gain = 1.15f;
                var uv = s.UV + new Vector2(Vector3.Dot(delta, tw) / (du.magnitude * scale), Vector3.Dot(delta, bw) / (dv.magnitude * scale)) * gain;
                uv.x = Mathf.Repeat(uv.x, 1f);
                uv.y = Mathf.Clamp(uv.y, 0.03f, 0.97f);
                Continue(s, uv, 0f);
            }
            else if (Target.Raycast(p.Ray, 10f, out var hit))
            {
                Continue(s, hit.textureCoord, 0f);
            }
        }

        internal void OnRayRelease(Pointer p)
        {
            if (m_Strokes.TryGetValue(p, out var s) && !s.Direct) End(p);
        }

        // ---- Direct touch ------------------------------------------------------------------------------

        void Update()
        {
            if (m_Input == null) return;
            if (!CanCarve)
            {
                if (m_Strokes.Count > 0) EndAll();
                if (!Active && !Locked && Target != null) CheckBlockedTouch();
                return;
            }
            float thickness = Target.Shape.Thickness * Target.transform.lossyScale.x;
            foreach (var p in m_Input.All)
            {
                if (!p.Active || !p.HasTip || p.Captured != null) continue;
                float pen = Target.Penetration(p.Tip, out var uv);
                bool contact = pen > 0.0015f && pen < thickness + 0.035f;
                if (m_Strokes.TryGetValue(p, out var s))
                {
                    if (!s.Direct) continue;
                    if (contact)
                    {
                        s.LastContact = Time.time;
                        Continue(s, uv, pen);
                    }
                    else if (Time.time - s.LastContact > 0.12f)
                    {
                        End(p);
                    }
                }
                else if (contact)
                {
                    Begin(p, uv, true, pen);
                }
            }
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
            float thickness = Target.Shape.Thickness * Target.transform.lossyScale.x;
            foreach (var p in m_Input.All)
            {
                if (!p.Active || !p.HasTip || p.Captured != null) continue;
                float pen = Target.Penetration(p.Tip, out _);
                if (pen > 0.004f && pen < thickness + 0.035f) { Blocked(); return; }
            }
        }

        // ---- Strokes -------------------------------------------------------------------------------------

        void Begin(Pointer p, Vector2 uv, bool direct, float pen)
        {
            var spec = CarveTools.Get(Tool);
            Target.Canvas.PushUndo();
            var s = new Stroke
            {
                P = p, Direct = direct, UV = uv, Anchor = p.DragAnchor, LastContact = Time.time, Pen = pen,
                HandDelta = !direct && p.DragFromHand,
                SingleShot = spec.SingleShot,
            };
            m_Strokes[p] = s;
            if (spec.SingleShot)
            {
                SingleShot(uv);
                return;
            }
            Target.Canvas.Segment(uv, uv, BrushFor(spec, s));
            Feedback(s, true);
        }

        void Continue(Stroke s, Vector2 uv, float pen)
        {
            if (s.SingleShot) return;
            var spec = CarveTools.Get(Tool);
            s.Pen = pen;
            var shape = Target.Shape;
            var metric = shape.Metric(s.UV.x, Mathf.Clamp(s.UV.y, 0.02f, 0.98f)) * Target.transform.lossyScale.x;
            float du = MathUtil.WrapDelta(uv.x - s.UV.x) * metric.x;
            float dv = (uv.y - s.UV.y) * metric.y;
            float dist = Mathf.Sqrt(du * du + dv * dv);
            if (dist < 0.0006f) { Feedback(s, false, 0f); return; }
            if (dist > 0.05f)
            {
                s.UV = uv; // tracking glitch / jump: don't draw a long gash
                return;
            }
            Target.Canvas.Segment(s.UV, uv, BrushFor(spec, s));
            s.UV = uv;
            s.Travel += dist;
            s.SinceDebris += dist;
            Feedback(s, false, dist / Mathf.Max(Time.deltaTime, 1e-3f));
        }

        void End(Pointer p)
        {
            if (!m_Strokes.TryGetValue(p, out var s)) return;
            m_Strokes.Remove(p);
            var spec = CarveTools.Get(Tool);
            if (spec.Cuts && Carver != null) Carver.RequestIslandCheck();
            if (m_Strokes.Count == 0) AudioDirector.Instance?.SetLoop(spec.Sound, 0f);
            StrokeCount++;
            StrokeFinished?.Invoke();
        }

        public void EndAll()
        {
            foreach (var p in new List<Pointer>(m_Strokes.Keys)) End(p);
        }

        BrushStroke BrushFor(ToolSpec spec, Stroke s)
        {
            float r = spec.Radius * SizeScale;
            switch (Tool)
            {
                case CarveTool.Gouge:
                {
                    float depth = s.Direct ? Mathf.Clamp(s.Pen / (Target.Shape.Thickness * Target.transform.lossyScale.x) * 1.25f, 0.25f, 0.85f) : GougeDepth;
                    return BrushStroke.Depth(r, depth, 1);
                }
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
            Carver?.RequestIslandCheck();
            var pos = Target.SurfacePoint(uv);
            CarveFX.Instance?.Debris(pos, Target.SurfaceNormal(uv), 10);
            m_Visual.Punch();
        }

        void Feedback(Stroke s, bool first, float speed = 0f)
        {
            var spec = CarveTools.Get(Tool);
            var pos = Target.SurfacePoint(s.UV);
            float pitch = Mathf.Lerp(0.85f, 1.35f, Mathf.InverseLerp(0f, 0.25f, speed));
            AudioDirector.Instance?.SetLoop(spec.Sound, first ? 0.25f : Mathf.Lerp(0.15f, 0.7f, Mathf.InverseLerp(0f, 0.15f, speed)), pos, pitch);
            if (s.SinceDebris > 0.006f || first)
            {
                s.SinceDebris = 0f;
                if (Tool == CarveTool.Regrow) CarveFX.Instance?.Sparkle(pos, 3);
                else CarveFX.Instance?.Debris(pos, Target.SurfaceNormal(s.UV), Tool == CarveTool.Gouge ? 3 : 1);
                InputHub.Instance?.Platform?.Haptic(s.P.IsRight, Tool == CarveTool.Gouge ? 0.35f : 0.2f, 0.025f);
            }
        }

        // ---- Queries for visuals ----------------------------------------------------------------------

        /// <summary>Where the indirect cursor is (active stroke or hover), for the ghost tool and ring.</summary>
        public bool TryGetCursor(out Vector3 pos, out Vector3 normal, out bool carving, out Pointer pointer)
        {
            foreach (var kv in m_Strokes)
            {
                if (kv.Value.Direct) continue;
                pos = Target.SurfacePoint(kv.Value.UV);
                normal = Target.SurfaceNormal(kv.Value.UV);
                carving = true;
                pointer = kv.Key;
                return true;
            }
            foreach (var kv in m_Hover)
            {
                if (!kv.Key.Active || kv.Key.Hover == null || !(kv.Key.Hover is PumpkinSurfaceTarget)) continue;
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
}
