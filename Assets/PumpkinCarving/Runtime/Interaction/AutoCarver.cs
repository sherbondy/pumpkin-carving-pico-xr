using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>
    /// Animated stencil carving: the stencil is pounced onto the skin as dotted guides, then a
    /// ghostly tool etches the lines, sweeps the shaded areas band by band, and saws around each
    /// cut-out, which pops out as soon as its outline closes.
    /// </summary>
    public sealed class AutoCarver : MonoBehaviour
    {
        public bool Running { get; private set; }
        public bool Transferring { get; private set; }
        public float Progress { get; private set; }
        public StencilDesign Transferred { get; private set; }
        public Vector2 TransferCenter { get; private set; }
        public event Action Finished;

        const float KnifeSpeed = 0.10f;   // m/s along the outline
        const float EtchSpeed = 0.15f;
        const float BandHeight = 0.006f;
        const float BandTime = 0.07f;

        bool m_Skip;
        GameObject m_Tool;
        CarveTool m_ToolKind = (CarveTool)(-1);
        CarvingController m_Ctrl;
        Pumpkin m_Pumpkin;

        public void Init(CarvingController ctrl) => m_Ctrl = ctrl;

        public void Skip() { if (Running) m_Skip = true; }

        public void ForgetTransfer() => Transferred = null;

        void ShowTool(CarveTool t, Vector3 pos, Vector3 normal, float press)
        {
            if (m_ToolKind != t || m_Tool == null)
            {
                if (m_Tool != null) Destroy(m_Tool);
                m_Tool = CarveTools.BuildModel(t, StampShape.Star, transform);
                m_ToolKind = t;
            }
            m_Tool.SetActive(true);
            var up = Vector3.ProjectOnPlane(Vector3.up, normal);
            if (up.sqrMagnitude < 1e-4f) up = Vector3.forward;
            var rot = Quaternion.LookRotation(-normal, up) * Quaternion.Euler(-20f, 0f, 0f);
            float saw = t == CarveTool.Knife ? Mathf.Sin(Time.time * 24f) * 0.004f : 0f;
            m_Tool.transform.SetPositionAndRotation(pos + normal * (0.003f - press * 0.004f) + rot * Vector3.forward * saw, rot);
        }

        void HideTool()
        {
            if (m_Tool != null) m_Tool.SetActive(false);
        }

        // ---- Transfer --------------------------------------------------------------------------------

        public IEnumerator Transfer(Pumpkin p, StencilDesign d, Vector2 center)
        {
            if (p == null || p.Canvas == null) yield break;
            Running = Transferring = true;
            m_Skip = false;
            p.Canvas.ClearChannels(UnityEngine.Rendering.ColorWriteMask.Blue);
            var shape = p.Shape;
            var dots = new List<Vector2>();
            foreach (var s in d.Shapes)
            {
                if (s.Op == StencilOp.EraseFill) continue;
                foreach (var pt in StencilCarver.Resample(s.Points, s.IsFill, 0.0042f))
                    dots.Add(pt);
            }
            // Pounce in a sweep from the top so the pattern "prints" onto the skin.
            dots.Sort((a, b) => b.y.CompareTo(a.y));
            var brush = BrushStroke.Guide(0.0011f);
            int perFrame = Mathf.Max(6, dots.Count / 40);
            AudioDirector.Instance?.Play(Sfx.Sparkle, p.SurfacePoint(center));
            for (int i = 0; i < dots.Count; i++)
            {
                var uv = shape.DesignToUV(dots[i], center);
                p.Canvas.Segment(uv, uv, brush);
                if (!m_Skip && i % perFrame == 0)
                {
                    if (i % (perFrame * 6) == 0) CarveFX.Instance?.Sparkle(p.SurfacePoint(uv), 2);
                    yield return null;
                }
            }
            Transferred = d;
            TransferCenter = center;
            Running = Transferring = false;
        }

        // ---- Carve ----------------------------------------------------------------------------------

        public IEnumerator Carve(Pumpkin p, StencilDesign d, Vector2 center)
        {
            if (p == null || p.Canvas == null || Running) yield break;
            p.NoteCarving(center, 1f);
            m_Pumpkin = p;
            if (Transferred != d || TransferCenter != center)
                yield return Transfer(p, d, center);
            Running = true;
            m_Skip = false;
            m_Ctrl.Locked = true;
            p.Canvas.PushUndo();
            var carver = p.GetComponent<PumpkinCarver>();

            var shapes = new List<StencilShape>(d.Shapes);
            shapes.Sort((a, b) => StencilCarver.OpOrder(a.Op).CompareTo(StencilCarver.OpOrder(b.Op)));
            var erase = shapes.FindAll(s => s.Op == StencilOp.EraseFill);
            int total = shapes.Count, done = 0;

            foreach (var s in shapes)
            {
                switch (s.Op)
                {
                    case StencilOp.EtchLine:
                        yield return TraceLine(p, StencilCarver.ToUV(p.Shape, s.Points, center, false), BrushStroke.Depth(s.Width, StencilCarver.EtchDepth, 0), CarveTool.Etcher, EtchSpeed, Loop.Etch);
                        break;
                    case StencilOp.CutLine:
                        yield return TraceLine(p, StencilCarver.ToUV(p.Shape, s.Points, center, false), BrushStroke.Cut(s.Width), CarveTool.Knife, KnifeSpeed, Loop.Knife);
                        carver?.RequestIslandCheck();
                        break;
                    case StencilOp.EtchFill:
                    case StencilOp.ShaveFill:
                    {
                        float depth = s.Op == StencilOp.EtchFill ? StencilCarver.EtchDepth : s.Depth;
                        yield return SweepFill(p, s.Points, erase, center, depth);
                        break;
                    }
                    case StencilOp.EraseFill:
                        break; // applied band by band with its shaded area
                    case StencilOp.CutFill:
                        yield return TraceLine(p, StencilCarver.ToUV(p.Shape, s.Points, center, true), BrushStroke.Cut(0.0015f), CarveTool.Knife, KnifeSpeed, Loop.Knife);
                        // Crisp final edge, then let the piece fall out.
                        carver?.RequestIslandCheck();
                        break;
                }
                done++;
                Progress = done / (float)total;
            }

            AudioDirector.Instance?.SetLoop(Loop.Knife, 0f);
            AudioDirector.Instance?.SetLoop(Loop.Gouge, 0f);
            AudioDirector.Instance?.SetLoop(Loop.Etch, 0f);
            HideTool();
            // Let pops land, then finish edges and clear the guide marks.
            yield return new WaitForSeconds(0.35f);
            foreach (var s in shapes)
                if (s.Op == StencilOp.CutFill)
                    p.Canvas.Polygon(s.Points, center, 0f, 1f, BrushStroke.Cut(0f));
            p.Canvas.ClearChannels(UnityEngine.Rendering.ColorWriteMask.Blue);
            Transferred = null;
            AudioDirector.Instance?.Play(Sfx.Chime, p.transform.position);
            CarveFX.Instance?.Sparkle(p.SurfacePoint(center) + p.SurfaceNormal(center) * 0.03f, 24);
            m_Ctrl.Locked = false;
            Running = false;
            Finished?.Invoke();
        }

        IEnumerator TraceLine(Pumpkin p, List<Vector2> uvs, BrushStroke brush, CarveTool tool, float speed, Loop sound)
        {
            if (uvs.Count == 0) yield break;
            var shape = p.Shape;
            int i = 1;
            Vector2 last = uvs[0];
            p.Canvas.Segment(last, last, brush);
            while (i < uvs.Count)
            {
                if (m_Skip)
                {
                    var rest = uvs.GetRange(i - 1, uvs.Count - i + 1);
                    p.Canvas.Polyline(rest, brush);
                    yield break;
                }
                float budget = speed * Time.deltaTime;
                var batch = new List<Vector2> { last };
                while (i < uvs.Count && budget > 0f)
                {
                    var m = shape.Metric(uvs[i].x, Mathf.Clamp(uvs[i].y, 0.02f, 0.98f));
                    float du = MathUtil.WrapDelta(uvs[i].x - last.x) * m.x, dv = (uvs[i].y - last.y) * m.y;
                    budget -= Mathf.Sqrt(du * du + dv * dv);
                    last = uvs[i];
                    batch.Add(last);
                    i++;
                }
                p.Canvas.Polyline(batch, brush);
                var pos = p.SurfacePoint(last);
                var n = p.SurfaceNormal(last);
                ShowTool(tool, pos, n, 1f);
                AudioDirector.Instance?.SetLoop(sound, 0.55f, pos, 1.05f);
                if (UnityEngine.Random.value < 0.5f) CarveFX.Instance?.Debris(pos, n, tool == CarveTool.Knife ? 1 : 2);
                yield return null;
            }
            AudioDirector.Instance?.SetLoop(sound, 0f);
        }

        /// <summary>Carves a photo design top to bottom in bands, a gouge working across each.</summary>
        public IEnumerator CarveImage(Pumpkin p, PhotoDesign d, Vector2 center, float rotation)
        {
            if (p == null || p.Canvas == null || Running || d == null || !d.Carves) yield break;
            Running = true;
            m_Skip = false;
            m_Ctrl.Locked = true;
            p.Canvas.PushUndo();
            p.NoteCarving(center, 1f);
            const int bands = 18;
            for (int b = 0; b < bands; b++)
            {
                float to = 1f - b / (float)bands, from = 1f - (b + 1) / (float)bands;
                p.Canvas.Image(d.Depth, center, rotation, d.Size, b == bands - 1 ? 0f : from, b == 0 ? 1f : to);
                if (m_Skip) continue;
                // The gouge zig-zags across the band.
                float x = (b % 2 == 0 ? 0.3f : -0.3f) * d.Size.x;
                float y = ((from + to) * 0.5f - 0.5f) * d.Size.y;
                float c = Mathf.Cos(rotation), s = Mathf.Sin(rotation);
                var uv = p.Shape.DesignToUV(new Vector2(c * x - s * y, s * x + c * y), center);
                var pos = p.SurfacePoint(uv);
                var n = p.SurfaceNormal(uv);
                ShowTool(CarveTool.Gouge, pos, n, 0.6f);
                AudioDirector.Instance?.SetLoop(Loop.Gouge, 0.6f, pos);
                CarveFX.Instance?.Debris(pos, n, 3);
                for (float t = 0f; t < 0.12f && !m_Skip; t += Time.deltaTime) yield return null;
            }
            AudioDirector.Instance?.SetLoop(Loop.Gouge, 0f);
            HideTool();
            p.GetComponent<PumpkinCarver>()?.RequestIslandCheck();
            yield return new WaitForSeconds(0.35f);
            AudioDirector.Instance?.Play(Sfx.Chime, p.transform.position);
            CarveFX.Instance?.Sparkle(p.SurfacePoint(center) + p.SurfaceNormal(center) * 0.03f, 24);
            m_Ctrl.Locked = false;
            Running = false;
            Finished?.Invoke();
        }

        /// <summary>Fills a polygon top-to-bottom in thin bands, as if scraped with a gouge.</summary>
        IEnumerator SweepFill(Pumpkin p, Vector2[] poly, List<StencilShape> erase, Vector2 center, float depth)
        {
            float top = float.MinValue, bottom = float.MaxValue, left = float.MaxValue, right = float.MinValue;
            foreach (var v in poly)
            {
                top = Mathf.Max(top, v.y); bottom = Mathf.Min(bottom, v.y);
                left = Mathf.Min(left, v.x); right = Mathf.Max(right, v.x);
            }
            var brush = BrushStroke.Depth(0f, depth, 0);
            var keep = new BrushStroke { Value = Vector4.zero, Mask = UnityEngine.Rendering.ColorWriteMask.Green, Erase = true, Softness = 0.0006f };
            int bands = Mathf.Max(1, Mathf.CeilToInt((top - bottom) / BandHeight));
            for (int b = 0; b < bands; b++)
            {
                float y1 = top - b * BandHeight + 0.0004f, y0 = top - (b + 1) * BandHeight - 0.0004f;
                var band = ClipBand(poly, y0, y1);
                if (band.Count >= 3) p.Canvas.Polygon(band, center, 0f, 1f, brush);
                foreach (var e in erase)
                {
                    var eb = ClipBand(e.Points, y0 - 0.001f, y1 + 0.001f);
                    if (eb.Count >= 3) p.Canvas.Polygon(eb, center, 0f, 1f, keep);
                }
                if (m_Skip) continue;
                // The gouge zig-zags across the band.
                float x = (b % 2 == 0) ? Mathf.Lerp(left, right, 0.85f) : Mathf.Lerp(left, right, 0.15f);
                var uv = p.Shape.DesignToUV(new Vector2(x, (y0 + y1) * 0.5f), center);
                var pos = p.SurfacePoint(uv);
                var n = p.SurfaceNormal(uv);
                ShowTool(CarveTool.Gouge, pos, n, 0.6f);
                AudioDirector.Instance?.SetLoop(Loop.Gouge, 0.6f, pos);
                CarveFX.Instance?.Debris(pos, n, 3);
                float t = 0f;
                while (t < BandTime && !m_Skip) { t += Time.deltaTime; yield return null; }
            }
            AudioDirector.Instance?.SetLoop(Loop.Gouge, 0f);
        }

        /// <summary>Sutherland–Hodgman clip of a polygon to the horizontal band y0 ≤ y ≤ y1.</summary>
        public static List<Vector2> ClipBand(IReadOnlyList<Vector2> poly, float y0, float y1)
        {
            var a = ClipHalf(poly, y0, true);
            return ClipHalf(a, y1, false);
        }

        static List<Vector2> ClipHalf(IReadOnlyList<Vector2> poly, float y, bool keepAbove)
        {
            var result = new List<Vector2>();
            int n = poly.Count;
            for (int i = 0; i < n; i++)
            {
                var cur = poly[i];
                var prev = poly[(i + n - 1) % n];
                bool curIn = keepAbove ? cur.y >= y : cur.y <= y;
                bool prevIn = keepAbove ? prev.y >= y : prev.y <= y;
                if (curIn)
                {
                    if (!prevIn) result.Add(Intersect(prev, cur, y));
                    result.Add(cur);
                }
                else if (prevIn)
                {
                    result.Add(Intersect(prev, cur, y));
                }
            }
            return result;
        }

        static Vector2 Intersect(Vector2 a, Vector2 b, float y)
        {
            float t = (y - a.y) / (b.y - a.y);
            return new Vector2(Mathf.Lerp(a.x, b.x, t), y);
        }

        // ---- Lid ---------------------------------------------------------------------------------------

        /// <summary>Cuts the classic zig-zag lid around the stem.</summary>
        public IEnumerator CutLid(Pumpkin p)
        {
            if (p == null || p.Canvas == null) yield break;
            p.Canvas.PushUndo();
            var uvs = new List<Vector2>();
            const int teeth = 12;
            const int samples = teeth * 16;
            float vBase = 0.175f;
            float amp = 0.022f;
            for (int i = 0; i <= samples; i++)
            {
                float u = i / (float)samples;
                float tri = Mathf.Abs(Mathf.Repeat(u * teeth, 1f) * 2f - 1f) * 2f - 1f;
                uvs.Add(new Vector2(Mathf.Repeat(u, 1f), vBase + tri * amp));
            }
            yield return TraceLine(p, uvs, BrushStroke.Cut(0.0018f), CarveTool.Knife, 0.22f, Loop.Knife);
            HideTool();
            p.GetComponent<PumpkinCarver>()?.RequestIslandCheck();
        }
    }
}
