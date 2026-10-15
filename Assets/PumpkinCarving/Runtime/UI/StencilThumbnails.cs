using System.Collections.Generic;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>Rasterises stencil designs into glowing card thumbnails (no cameras needed).</summary>
    public static class StencilThumbnails
    {
        static readonly Dictionary<string, Texture2D> s_Cache = new Dictionary<string, Texture2D>();

        public static Texture2D Get(StencilDesign d)
        {
            if (s_Cache.TryGetValue(d.Id, out var t) && t != null) return t;
            t = Render(d, 128, 104);
            s_Cache[d.Id] = t;
            return t;
        }

        static Texture2D Render(StencilDesign d, int w, int h)
        {
            var px = new Color[w * h];
            float halfW = 0.105f, halfH = halfW * h / w;
            var cut = new Color(1f, 0.86f, 0.42f, 1f);
            var shade = new Color(1f, 0.55f, 0.12f, 0.95f);
            var etch = new Color(1f, 0.62f, 0.2f, 0.85f);
            float pix = 2f * halfW / w;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var p = new Vector2(Mathf.Lerp(-halfW, halfW, (x + 0.5f) / w), Mathf.Lerp(-halfH, halfH, (y + 0.5f) / h) + 0.002f);
                Color c = new Color(0, 0, 0, 0);
                bool shaded = false, erased = false, cutIn = false;
                float etchCov = 0f;
                foreach (var s in d.Shapes)
                {
                    switch (s.Op)
                    {
                        case StencilOp.ShaveFill:
                        case StencilOp.EtchFill:
                            if (Inside(p, s.Points)) shaded = true;
                            break;
                        case StencilOp.EraseFill:
                            if (Inside(p, s.Points)) erased = true;
                            break;
                        case StencilOp.CutFill:
                            if (Inside(p, s.Points)) cutIn = true;
                            break;
                        case StencilOp.EtchLine:
                        case StencilOp.CutLine:
                        {
                            float dist = LineDistance(p, s.Points);
                            float wdt = Mathf.Max(s.Width, 0.0016f) * 1.3f;
                            etchCov = Mathf.Max(etchCov, Mathf.Clamp01((wdt - dist) / pix + 0.5f) * (s.Op == StencilOp.CutLine ? 1f : 0.8f));
                            break;
                        }
                    }
                }
                if (shaded && !erased) c = shade;
                if (etchCov > 0f) c = Color.Lerp(c, etch, etchCov * etch.a);
                if (cutIn) c = cut;
                px[y * w + x] = c;
            }
            // Soft glow halo around the bright parts.
            var glow = Blur(px, w, h, 3);
            for (int i = 0; i < px.Length; i++)
            {
                var g = glow[i];
                var c = px[i];
                if (c.a < 0.05f) px[i] = new Color(1f, 0.5f, 0.1f, g.a * 0.55f);
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "Stencil_" + d.Id, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels(px);
            tex.Apply(true, true);
            return tex;
        }

        static Color[] Blur(Color[] src, int w, int h, int r)
        {
            var dst = new Color[src.Length];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float a = 0f;
                int n = 0;
                for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    int xx = x + dx, yy = y + dy;
                    if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                    a += src[yy * w + xx].a;
                    n++;
                }
                dst[y * w + x] = new Color(1, 1, 1, a / Mathf.Max(1, n));
            }
            return dst;
        }

        static bool Inside(Vector2 p, Vector2[] poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                if ((poly[i].y > p.y) != (poly[j].y > p.y) &&
                    p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                    inside = !inside;
            }
            return inside;
        }

        static float LineDistance(Vector2 p, Vector2[] pts)
        {
            float best = float.MaxValue;
            for (int i = 0; i < pts.Length - 1; i++)
            {
                var a = pts[i];
                var ab = pts[i + 1] - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-12f));
                best = Mathf.Min(best, (p - (a + ab * t)).magnitude);
            }
            return best;
        }
    }
}
