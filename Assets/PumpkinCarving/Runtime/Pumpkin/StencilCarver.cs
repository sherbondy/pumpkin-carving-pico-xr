using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PumpkinCarving
{
    /// <summary>Maps stencil designs onto a pumpkin's carve canvas.</summary>
    public static class StencilCarver
    {
        public const float EtchDepth = 0.10f;
        const float GuideSpacing = 0.0042f;

        /// <summary>Densifies a design polyline (closed if requested) to ~2 mm spacing and maps it to UV.</summary>
        public static List<Vector2> ToUV(PumpkinShape shape, IReadOnlyList<Vector2> pts, Vector2 center, bool closed, float step = 0.002f)
        {
            var result = new List<Vector2>();
            int n = pts.Count;
            int segs = closed ? n : n - 1;
            for (int i = 0; i < segs; i++)
            {
                var a = pts[i];
                var b = pts[(i + 1) % n];
                int k = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude / step));
                for (int j = 0; j < k; j++)
                    result.Add(shape.DesignToUV(Vector2.Lerp(a, b, j / (float)k), center));
            }
            if (!closed && n > 0) result.Add(shape.DesignToUV(pts[n - 1], center));
            if (closed && n > 0) result.Add(shape.DesignToUV(pts[0], center));
            return result;
        }

        /// <summary>Points evenly spaced along a design polyline (for guide dots and the auto-carve knife path).</summary>
        public static List<Vector2> Resample(IReadOnlyList<Vector2> pts, bool closed, float spacing)
        {
            var outPts = new List<Vector2>();
            int n = pts.Count;
            int segs = closed ? n : n - 1;
            float carry = 0f;
            for (int i = 0; i < segs; i++)
            {
                var a = pts[i];
                var b = pts[(i + 1) % n];
                float len = (b - a).magnitude;
                float t = carry;
                while (t <= len)
                {
                    outPts.Add(Vector2.Lerp(a, b, len > 0f ? t / len : 0f));
                    t += spacing;
                }
                carry = t - len;
            }
            return outPts;
        }

        /// <summary>Transfers the stencil outline onto the skin as pounced guide dots.</summary>
        public static void ApplyGuides(CarveCanvas canvas, StencilDesign design, Vector2 center)
        {
            var shape = canvas.Shape;
            var dots = new List<Vector2>();
            foreach (var s in design.Shapes)
            {
                if (s.Op == StencilOp.EraseFill) continue;
                foreach (var p in Resample(s.Points, s.IsFill, GuideSpacing))
                    dots.Add(shape.DesignToUV(p, center));
            }
            var brush = BrushStroke.Guide(0.0011f);
            foreach (var uv in dots)
                canvas.Segment(uv, uv, brush);
        }

        public static void ClearGuides(CarveCanvas canvas)
        {
            canvas.ClearChannels(ColorWriteMask.Blue);
        }

        /// <summary>Applies one stencil shape completely (no animation).</summary>
        public static void ApplyShape(CarveCanvas canvas, StencilShape s, Vector2 center)
        {
            var shape = canvas.Shape;
            switch (s.Op)
            {
                case StencilOp.EtchLine:
                    canvas.Polyline(ToUV(shape, s.Points, center, false), BrushStroke.Depth(s.Width, EtchDepth, 0));
                    break;
                case StencilOp.EtchFill:
                    canvas.Polygon(s.Points, center, 0f, 1f, BrushStroke.Depth(0f, EtchDepth, 0));
                    break;
                case StencilOp.ShaveFill:
                    canvas.Polygon(s.Points, center, 0f, 1f, BrushStroke.Depth(0f, s.Depth, 0));
                    break;
                case StencilOp.EraseFill:
                    canvas.Polygon(s.Points, center, 0f, 1f, new BrushStroke
                    { Value = Vector4.zero, Mask = ColorWriteMask.Green, Erase = true, Softness = 0.0006f });
                    break;
                case StencilOp.CutLine:
                    canvas.Polyline(ToUV(shape, s.Points, center, false), BrushStroke.Cut(s.Width));
                    break;
                case StencilOp.CutFill:
                    canvas.Polyline(ToUV(shape, s.Points, center, true), BrushStroke.Cut(0.0014f));
                    canvas.Polygon(s.Points, center, 0f, 1f, BrushStroke.Cut(0f));
                    break;
            }
        }

        /// <summary>Order in which an auto-carve works through a design: etching, shading, then cuts.</summary>
        public static int OpOrder(StencilOp op)
        {
            switch (op)
            {
                case StencilOp.EtchFill: return 0;
                case StencilOp.ShaveFill: return 1;
                case StencilOp.EraseFill: return 2;
                case StencilOp.EtchLine: return 3;
                case StencilOp.CutLine: return 4;
                default: return 5;
            }
        }

        public static void ApplyInstant(CarveCanvas canvas, StencilDesign design, Vector2 center)
        {
            var ordered = new List<StencilShape>(design.Shapes);
            ordered.Sort((a, b) => OpOrder(a.Op).CompareTo(OpOrder(b.Op)));
            foreach (var s in ordered) ApplyShape(canvas, s, center);
        }
    }
}
