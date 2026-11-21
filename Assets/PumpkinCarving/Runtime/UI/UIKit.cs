using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace PumpkinCarving
{
    public static class UITheme
    {
        public static readonly Color PanelTop = new Color(0.17f, 0.07f, 0.24f, 0.94f);
        public static readonly Color PanelBottom = new Color(0.06f, 0.025f, 0.10f, 0.94f);
        public static readonly Color ButtonTop = new Color(0.26f, 0.12f, 0.34f, 0.96f);
        public static readonly Color ButtonBottom = new Color(0.15f, 0.06f, 0.21f, 0.96f);
        public static readonly Color ActiveTop = new Color(1.0f, 0.55f, 0.12f, 0.98f);
        public static readonly Color ActiveBottom = new Color(0.85f, 0.30f, 0.04f, 0.98f);
        public static readonly Color Orange = new Color(1f, 0.55f, 0.12f, 1f);
        public static readonly Color Ember = new Color(1f, 0.42f, 0.06f, 1f);
        public static readonly Color Ghost = new Color(0.62f, 1f, 0.7f, 1f);
        public static readonly Color Text = new Color(1f, 0.94f, 0.84f, 1f);
        public static readonly Color TextDim = new Color(0.78f, 0.68f, 0.85f, 1f);
        public static readonly Color TextDark = new Color(0.16f, 0.06f, 0.02f, 1f);
        public static readonly Color Rim = new Color(1f, 0.6f, 0.2f, 0.55f);
    }

    /// <summary>Procedurally rasterised UI icons (white on transparent, tinted by the shader).</summary>
    public static class IconFactory
    {
        static readonly Dictionary<string, Texture2D> s_Cache = new Dictionary<string, Texture2D>();
        const int N = 96;

        public static Texture2D Get(string name)
        {
            if (s_Cache.TryGetValue(name, out var t) && t != null) return t;
            t = Draw(name);
            s_Cache[name] = t;
            return t;
        }

        delegate float Sdf(Vector2 p);

        static Texture2D Draw(string name)
        {
            Sdf f = Shape(name);
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "Icon_" + name, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[N * N];
            float aa = 1.6f / N;
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                var p = new Vector2((x + 0.5f) / N * 2f - 1f, (y + 0.5f) / N * 2f - 1f);
                float d = f(p);
                byte a = (byte)(Mathf.Clamp01(0.5f - d / aa) * 255f);
                px[y * N + x] = new Color32(255, 255, 255, a);
            }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        // SDF primitives (p in [-1,1]^2, negative inside).
        static float Circle(Vector2 p, Vector2 c, float r) => (p - c).magnitude - r;
        static float Ring(Vector2 p, Vector2 c, float r, float w) => Mathf.Abs((p - c).magnitude - r) - w;
        static float Seg(Vector2 p, Vector2 a, Vector2 b, float w)
        {
            var pa = p - a; var ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
            return (pa - ba * h).magnitude - w;
        }
        static float Poly(Vector2 p, Vector2[] v)
        {
            float d = Vector2.Dot(p - v[0], p - v[0]);
            float s = 1f;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i, i++)
            {
                var e = v[j] - v[i]; var w = p - v[i];
                var b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Vector2.Dot(e, e));
                d = Mathf.Min(d, Vector2.Dot(b, b));
                bool c1 = p.y >= v[i].y, c2 = p.y < v[j].y, c3 = e.x * w.y > e.y * w.x;
                if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) s = -s;
            }
            return s * Mathf.Sqrt(d);
        }
        static float Arc(Vector2 p, Vector2 c, float r, float w, float a0, float a1)
        {
            var q = p - c;
            float a = Mathf.Atan2(q.y, q.x);
            float mid = (a0 + a1) * 0.5f, half = (a1 - a0) * 0.5f;
            float da = Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, mid * Mathf.Rad2Deg) * Mathf.Deg2Rad);
            if (da <= half) return Mathf.Abs(q.magnitude - r) - w;
            var e0 = c + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * r;
            var e1 = c + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * r;
            return Mathf.Min((p - e0).magnitude, (p - e1).magnitude) - w;
        }
        static Vector2[] Scale(Vector2[] v, float s, Vector2 o)
        {
            var r = new Vector2[v.Length];
            for (int i = 0; i < v.Length; i++) r[i] = v[i] * s + o;
            return r;
        }

        static Sdf Union(Sdf a, Sdf b) => p => Mathf.Min(a(p), b(p));

        /// <summary>
        /// A stroked SVG path ending in a solid, symmetric arrowhead laid on the path's end tangent
        /// (the stroke stops at the head's base, so the head reads as a full arrow at any size).
        /// </summary>
        static Sdf SvgArrow(float w, float h, float width, string d)
        {
            float s = 2f / Mathf.Max(w, h) * 0.9f;
            var lines = SvgPath.Parse(d);
            var pts = new List<Vector2>();
            foreach (var q in lines[lines.Count - 1]) pts.Add(new Vector2((q.x - w / 2f) * s, (h / 2f - q.y) * s));
            var tip = pts[pts.Count - 1];
            // The direction of travel at the end, from a short way back along the path.
            var back = pts[Mathf.Max(0, pts.Count - 2)];
            var dir = (tip - back).normalized;
            var side = new Vector2(-dir.y, dir.x);
            float len = width * s * 2.6f, half = width * s * 1.9f;
            // The head's tip sits a little past the path's end; the stroke stops inside the head.
            var apex = tip + dir * len * 0.45f;
            var bas = apex - dir * len;
            var head = new[] { apex, bas + side * half, bas - side * half };
            float cut = len * 0.75f;
            // Trim the stroke's last stretch (it ends inside the head, 0.3 of a head short of the path's end).
            float run = 0f;
            int keep = pts.Count - 1;
            for (int i = pts.Count - 1; i > 0; i--)
            {
                run += (pts[i] - pts[i - 1]).magnitude;
                keep = i - 1;
                if (run >= len * 0.3f) break;
            }
            pts.RemoveRange(keep + 1, pts.Count - keep - 1);
            pts.Add(apex - dir * cut);
            float hw = width * 0.5f * s;
            return p =>
            {
                float best = Poly(p, head);
                for (int i = 0; i + 1 < pts.Count; i++)
                {
                    var a = pts[i]; var ab = pts[i + 1] - a;
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-9f));
                    best = Mathf.Min(best, (p - a - ab * t).magnitude - hw);
                }
                return best;
            };
        }

        /// <summary>A filled dot at (cx, cy) in a <paramref name="w"/> x <paramref name="h"/> SVG view box.</summary>
        static Sdf Dot(float w, float h, float cx, float cy, float r)
        {
            float s = 2f / Mathf.Max(w, h);
            var c = new Vector2((cx - w / 2f) * s, (h / 2f - cy) * s);
            return p => (p - c).magnitude - r * s;
        }

        /// <summary>
        /// Stroked SVG path data (M L H V C Q A Z, absolute and relative) in a view box of
        /// <paramref name="w"/> x <paramref name="h"/>, centred and fitted to the icon. Pairs of
        /// (stroke width, path) may follow for parts drawn at another weight.
        /// </summary>
        static Sdf Svg(float w, float h, float width, string d, float width2 = 0f, string d2 = null, float width3 = 0f, string d3 = null)
        {
            float s = 2f / Mathf.Max(w, h) * 0.9f;
            var parts = new List<(List<Vector2> pts, float half)>();
            void Add(string path, float wd)
            {
                foreach (var line in SvgPath.Parse(path))
                {
                    var pts = new List<Vector2>();
                    foreach (var q in line) pts.Add(new Vector2((q.x - w / 2f) * s, (h / 2f - q.y) * s));
                    parts.Add((pts, wd * 0.5f * s));
                }
            }
            Add(d, width);
            if (d2 != null) Add(d2, width2);
            if (d3 != null) Add(d3, width3);
            return p =>
            {
                float best = float.MaxValue;
                foreach (var (pts, half) in parts)
                {
                    if (pts.Count == 1) { best = Mathf.Min(best, (p - pts[0]).magnitude - half); continue; }
                    for (int i = 0; i + 1 < pts.Count; i++)
                    {
                        var a = pts[i]; var ab = pts[i + 1] - a;
                        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-9f));
                        best = Mathf.Min(best, (p - a - ab * t).magnitude - half);
                    }
                }
                return best;
            };
        }

        static Sdf Shape(string name)
        {
            switch (name)
            {
                case "undo":
                    // A hooked arrow: back along the top, then round and down.
                    return Svg(48, 48, 3.6f, "m18 10-11 9 11 9 M8 19h20c13 0 13 18 0 18h-8");
                case "flash":
                    // Clear ink: a fresh, clean surface (a glint, and a small sparkle beside it).
                    return Svg(48, 48, 3.4f, "m24 5 5 14 14 5-14 5-5 14-5-14-14-5 14-5Z M40 5v8 M36 9h8");
                case "tray":
                    // Tidy up: three different tools lying neatly on a tray, in perspective.
                    return Svg(66, 48, 3.0f, "M3 29 15 11H52L63 29 60 38H6Z M3 29H63", 4.6f, "m14 25 7-9 M28 26l5-7 M42 26l4-7", 3.0f, "m21 16 4-5-1 7Z M33 19l3-8 4 2-5 8Z M46 19l1-6q3-3 5 0l-3 7Z");
                case "rotL":
                    // Turn the stencil anticlockwise / clockwise: a three-quarter circle ending in a
                    // solid arrowhead on its tangent, round a centre dot.
                    return Union(SvgArrow(48, 48, 3.6f, "M24 9A15 15 0 1 0 39 24"), Dot(48, 48, 24, 24, 2.8f));
                case "rotR":
                    return Union(SvgArrow(48, 48, 3.6f, "M24 9A15 15 0 1 1 9 24"), Dot(48, 48, 24, 24, 2.8f));
                case "next":
                    // Paging: a plain straight arrow (the curved ones mean turning).
                    return SvgArrow(48, 48, 4.2f, "M8 24H36");
                case "prev":
                    return SvgArrow(48, 48, 4.2f, "M40 24H12");
                case "check":
                    return Svg(48, 48, 4.4f, "M9 25l10 10 20-22");
                case "close":
                    return Svg(48, 48, 4.4f, "M12 12 36 36 M36 12 12 36");
                case "backspace":
                    return Svg(48, 48, 3.4f, "M17 12H40V36H17L5 24Z M22 19l10 10 M32 19 22 29");
                case "updown":
                    // A small up/down double arrow (the platform height handle).
                    return Svg(20, 24, 2.1f, "M10 4v16 M6 8l4-4 4 4 M6 16l4 4 4-4");
                case "plus":
                    return p => Mathf.Min(Seg(p, new Vector2(-0.6f, 0), new Vector2(0.6f, 0), 0.12f), Seg(p, new Vector2(0, -0.6f), new Vector2(0, 0.6f), 0.12f));
                case "pumpkin":
                    return p => Mathf.Min(Mathf.Min(Circle(new Vector2(p.x * 0.8f, p.y), new Vector2(0, -0.12f), 0.58f),
                            Circle(new Vector2(p.x * 1.1f, p.y), new Vector2(0, -0.12f), 0.55f)),
                        Seg(p, new Vector2(0, 0.35f), new Vector2(0.12f, 0.78f), 0.1f));
                case "flame":
                {
                    // A licking fire: a broad base, a tall tip leaning right, a tongue on each side
                    // and a hollow core, so it reads as fire rather than a drop of water.
                    var outer = new[]
                    {
                        new Vector2(0.00f, -0.82f), new Vector2(-0.38f, -0.72f), new Vector2(-0.60f, -0.44f),
                        new Vector2(-0.64f, -0.08f), new Vector2(-0.52f, 0.24f), new Vector2(-0.56f, 0.60f),
                        new Vector2(-0.30f, 0.38f), new Vector2(-0.16f, 0.58f), new Vector2(-0.04f, 0.94f),
                        new Vector2(0.14f, 0.62f), new Vector2(0.30f, 0.34f), new Vector2(0.46f, 0.66f),
                        new Vector2(0.58f, 0.26f), new Vector2(0.64f, -0.10f), new Vector2(0.56f, -0.46f),
                        new Vector2(0.36f, -0.72f),
                    };
                    var inner = new[]
                    {
                        new Vector2(0.02f, -0.60f), new Vector2(-0.22f, -0.50f), new Vector2(-0.28f, -0.26f),
                        new Vector2(-0.16f, -0.02f), new Vector2(-0.02f, 0.22f), new Vector2(0.08f, 0.02f),
                        new Vector2(0.22f, -0.16f), new Vector2(0.26f, -0.42f), new Vector2(0.16f, -0.58f),
                    };
                    return p => Mathf.Max(Poly(p, outer), -Poly(p, inner));
                }
                case "turnR":
                {
                    // Hold-to-turn: only the near, lower half of the turntable's oval, a solid
                    // arrowhead on that front sweep, pointing the way the front of the pumpkin moves.
                    var f = SvgArrow(48, 48, 4f, "M6 18C7 34 31 38 40 26");
                    return p => f(p);
                }
                case "turnL":
                {
                    var f = SvgArrow(48, 48, 4f, "M6 18C7 34 31 38 40 26");
                    return p => f(new Vector2(-p.x, p.y));
                }
                case "marker":
                    return p => Mathf.Min(Poly(p, new[] { new Vector2(-0.62f, -0.38f), new Vector2(0.32f, 0.56f), new Vector2(0.56f, 0.32f), new Vector2(-0.38f, -0.62f) }),
                        Poly(p, new[] { new Vector2(-0.66f, -0.42f), new Vector2(-0.42f, -0.66f), new Vector2(-0.8f, -0.8f) }));
                case "rotate":
                    return p => Mathf.Min(Arc(p, Vector2.zero, 0.52f, 0.09f, -2.4f, 2.2f),
                        Poly(p, new[] { new Vector2(-0.28f, 0.64f), new Vector2(-0.68f, 0.84f), new Vector2(-0.62f, 0.3f) }));
                case "photo":
                    return p =>
                    {
                        float frame = Mathf.Abs(Poly(p, new[] { new Vector2(-0.78f, -0.6f), new Vector2(0.78f, -0.6f), new Vector2(0.78f, 0.6f), new Vector2(-0.78f, 0.6f) })) - 0.07f;
                        float hill = Poly(p, new[] { new Vector2(-0.7f, -0.52f), new Vector2(-0.2f, 0.05f), new Vector2(0.1f, -0.22f), new Vector2(0.35f, 0.1f), new Vector2(0.7f, -0.3f), new Vector2(0.7f, -0.52f) });
                        return Mathf.Min(Mathf.Min(frame, hill), Circle(p, new Vector2(0.38f, 0.3f), 0.13f));
                    };
                case "save":
                    return p => Mathf.Min(Mathf.Max(Poly(p, new[] { new Vector2(-0.7f, -0.7f), new Vector2(0.7f, -0.7f), new Vector2(0.7f, 0.45f), new Vector2(0.45f, 0.7f), new Vector2(-0.7f, 0.7f) }),
                            -Poly(p, new[] { new Vector2(-0.45f, -0.55f), new Vector2(0.45f, -0.55f), new Vector2(0.45f, -0.05f), new Vector2(-0.45f, -0.05f) })),
                        Poly(p, new[] { new Vector2(-0.35f, -0.45f), new Vector2(0.35f, -0.45f), new Vector2(0.35f, -0.15f), new Vector2(-0.35f, -0.15f) }));
                case "spider":
                    return p =>
                    {
                        float d = Mathf.Min(Circle(new Vector2(p.x, p.y * 0.85f), new Vector2(0f, -0.12f), 0.3f), Circle(p, new Vector2(0f, 0.3f), 0.17f));
                        for (int s2 = -1; s2 <= 1; s2 += 2)
                            for (int k = 0; k < 4; k++)
                            {
                                float y0 = 0.22f - k * 0.17f;
                                var knee = new Vector2(s2 * 0.52f, y0 + 0.22f - k * 0.1f);
                                var foot = new Vector2(s2 * 0.8f, y0 - 0.25f - k * 0.08f);
                                d = Mathf.Min(d, Mathf.Min(Seg(p, new Vector2(s2 * 0.12f, y0), knee, 0.055f), Seg(p, knee, foot, 0.05f)));
                            }
                        d = Mathf.Min(d, Seg(p, new Vector2(0f, 0.45f), new Vector2(0f, 0.95f), 0.03f));
                        return d;
                    };
                case "library":
                    return p =>
                    {
                        float d = float.MaxValue;
                        for (int i = 0; i < 3; i++)
                        {
                            var c = new Vector2(-0.48f + i * 0.48f, -0.3f + (i == 1 ? 0.18f : 0f));
                            float r = i == 1 ? 0.34f : 0.28f;
                            d = Mathf.Min(d, Circle(new Vector2((p.x - c.x) * 0.85f, p.y - c.y), Vector2.zero, r));
                            d = Mathf.Min(d, Seg(p, c + new Vector2(0f, r * 0.8f), c + new Vector2(0.06f, r + 0.18f), 0.06f));
                        }
                        return d;
                    };
                case "moon":
                    return p => Mathf.Max(Circle(p, Vector2.zero, 0.62f), -Circle(p, new Vector2(0.32f, 0.22f), 0.5f));
                case "sun":
                    return p =>
                    {
                        float d = Circle(p, Vector2.zero, 0.32f);
                        for (int i = 0; i < 8; i++)
                        {
                            float a = i * Mathf.PI / 4f;
                            var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                            d = Mathf.Min(d, Seg(p, dir * 0.5f, dir * 0.78f, 0.08f));
                        }
                        return d;
                    };
                case "portal":
                    return p => Mathf.Min(Ring(p, Vector2.zero, 0.62f, 0.08f),
                        Mathf.Min(Arc(p, Vector2.zero, 0.38f, 0.07f, 0.3f, 3.6f), Circle(p, Vector2.zero, 0.12f)));
                case "eye":
                    return p =>
                    {
                        float lens = Mathf.Max(Circle(p, new Vector2(0, -0.5f), 0.92f), Circle(p, new Vector2(0, 0.5f), 0.92f));
                        return Mathf.Min(Mathf.Abs(lens) - 0.07f, Circle(p, Vector2.zero, 0.2f));
                    };
                case "pin":
                    return p => Mathf.Min(Mathf.Max(Circle(p, new Vector2(0, 0.2f), 0.42f), -Circle(p, new Vector2(0, 0.2f), 0.16f)),
                        Poly(p, new[] { new Vector2(-0.33f, 0.0f), new Vector2(0.33f, 0.0f), new Vector2(0f, -0.75f) }));
                case "sparkle":
                {
                    var s1 = Scale(StencilLibrary.Star(Vector2.zero, 1f, 0.22f, 4, 0f), 0.62f, new Vector2(-0.15f, -0.1f));
                    var s2 = Scale(StencilLibrary.Star(Vector2.zero, 1f, 0.22f, 4, 0f), 0.3f, new Vector2(0.5f, 0.5f));
                    return p => Mathf.Min(Poly(p, s1), Poly(p, s2));
                }
                case "music":
                    return p => Mathf.Min(Mathf.Min(Circle(new Vector2(p.x, p.y * 1.3f), new Vector2(-0.35f, -0.7f), 0.22f), Circle(new Vector2(p.x, p.y * 1.3f), new Vector2(0.4f, -0.5f), 0.22f)),
                        Mathf.Min(Mathf.Min(Seg(p, new Vector2(-0.16f, -0.5f), new Vector2(-0.16f, 0.6f), 0.07f), Seg(p, new Vector2(0.58f, -0.35f), new Vector2(0.58f, 0.75f), 0.07f)),
                            Seg(p, new Vector2(-0.16f, 0.6f), new Vector2(0.58f, 0.75f), 0.1f)));
                case "bat":
                {
                    var b = Scale(StencilLibrary.Bat(Vector2.zero, 2f, 0f), 0.85f, Vector2.zero);
                    return p => Poly(p, b);
                }
                case "ghost":
                {
                    var g = Scale(CarveTools.StampPolygon(StampShape.Ghost, 0.04f), 36f, new Vector2(0, -0.05f));
                    return p => Mathf.Max(Poly(p, g), -Mathf.Min(Circle(p, new Vector2(-0.2f, 0.25f), 0.1f), Circle(p, new Vector2(0.2f, 0.25f), 0.1f)));
                }
                case "spinL":
                    return p => Mathf.Min(Arc(p, Vector2.zero, 0.55f, 0.09f, 0.6f, 5.2f),
                        Poly(p, new[] { new Vector2(0.25f, 0.62f), new Vector2(0.75f, 0.6f), new Vector2(0.5f, 0.18f) }));
                case "spinR":
                    return p => Mathf.Min(Arc(new Vector2(-p.x, p.y), Vector2.zero, 0.55f, 0.09f, 0.6f, 5.2f),
                        Poly(new Vector2(-p.x, p.y), new[] { new Vector2(0.25f, 0.62f), new Vector2(0.75f, 0.6f), new Vector2(0.5f, 0.18f) }));
                case "trash":
                    // A bin with its lid and slats: remove this (a stencil, a saved pumpkin).
                    return Svg(48, 48, 3.4f, "M11 14h26 M18 14V8h12v6 M14 19l2 23h16l2-23 M21 22v14 M27 22v14");
                case "hand":
                    return p => Mathf.Min(Circle(p, new Vector2(0, -0.25f), 0.42f),
                        Mathf.Min(Mathf.Min(Seg(p, new Vector2(-0.3f, 0f), new Vector2(-0.38f, 0.62f), 0.1f), Seg(p, new Vector2(-0.08f, 0.05f), new Vector2(-0.1f, 0.78f), 0.1f)),
                            Mathf.Min(Seg(p, new Vector2(0.14f, 0.05f), new Vector2(0.16f, 0.72f), 0.1f), Seg(p, new Vector2(0.34f, -0.05f), new Vector2(0.4f, 0.5f), 0.09f))));
                case "camera":
                    return p =>
                    {
                        float body = Poly(p, new[] { new Vector2(-0.75f, -0.5f), new Vector2(0.75f, -0.5f), new Vector2(0.75f, 0.32f), new Vector2(-0.75f, 0.32f) });
                        float bump = Poly(p, new[] { new Vector2(-0.3f, 0.3f), new Vector2(0.3f, 0.3f), new Vector2(0.2f, 0.52f), new Vector2(-0.2f, 0.52f) });
                        // Body with the lens ring cut out, and the lens glass inside it.
                        float d = Mathf.Max(Mathf.Min(body, bump), -Ring(p, new Vector2(0f, -0.1f), 0.24f, 0.06f));
                        return Mathf.Min(d, Circle(p, new Vector2(0f, -0.1f), 0.12f));
                    };
                case "cube":
                    return p =>
                    {
                        var top = new Vector2(0f, 0.72f);
                        var c = new Vector2(0f, 0.05f);
                        var l = new Vector2(-0.62f, 0.38f); var r = new Vector2(0.62f, 0.38f);
                        var bl = new Vector2(-0.62f, -0.32f); var br = new Vector2(0.62f, -0.32f);
                        var bottom = new Vector2(0f, -0.66f);
                        float w = 0.07f;
                        float d = Seg(p, top, l, w);
                        d = Mathf.Min(d, Seg(p, top, r, w));
                        d = Mathf.Min(d, Seg(p, l, c, w));
                        d = Mathf.Min(d, Seg(p, r, c, w));
                        d = Mathf.Min(d, Seg(p, c, bottom, w));
                        d = Mathf.Min(d, Seg(p, l, bl, w));
                        d = Mathf.Min(d, Seg(p, r, br, w));
                        d = Mathf.Min(d, Seg(p, bl, bottom, w));
                        d = Mathf.Min(d, Seg(p, br, bottom, w));
                        return d;
                    };
                case "speaker":
                    return p =>
                    {
                        float body = Poly(p, new[] { new Vector2(-0.7f, -0.22f), new Vector2(-0.38f, -0.22f), new Vector2(0.02f, -0.6f), new Vector2(0.02f, 0.6f), new Vector2(-0.38f, 0.22f), new Vector2(-0.7f, 0.22f) });
                        float w1 = Arc(p, new Vector2(0.05f, 0f), 0.32f, 0.065f, -0.85f, 0.85f);
                        float w2 = Arc(p, new Vector2(0.05f, 0f), 0.58f, 0.065f, -0.9f, 0.9f);
                        return Mathf.Min(body, Mathf.Min(w1, w2));
                    };
                case "globe":
                    return p =>
                    {
                        var e = new Vector2(p.x / 0.3f, p.y / 0.62f);
                        float meridian = Mathf.Abs(e.magnitude - 1f) * 0.3f - 0.065f;
                        float rim = Ring(p, Vector2.zero, 0.62f, 0.075f);
                        float lines = Mathf.Min(Seg(p, new Vector2(-0.6f, 0f), new Vector2(0.6f, 0f), 0.06f), Seg(p, new Vector2(0f, -0.6f), new Vector2(0f, 0.6f), 0.06f));
                        return Mathf.Min(Mathf.Min(rim, meridian), lines);
                    };
                case "candle":
                    return p => Mathf.Min(Poly(p, new[] { new Vector2(-0.25f, -0.8f), new Vector2(0.25f, -0.8f), new Vector2(0.25f, 0.15f), new Vector2(-0.25f, 0.15f) }),
                        Mathf.Min(Circle(new Vector2(p.x, (p.y - 0.45f) * 0.6f), Vector2.zero, 0.14f), Seg(p, new Vector2(0, 0.15f), new Vector2(0, 0.3f), 0.04f)));
                default:
                    return p => Circle(p, Vector2.zero, 0.5f);
            }
        }
    }

    /// <summary>Flattens SVG path data into polylines (enough of the syntax for icons).</summary>
    public static class SvgPath
    {
        public static List<List<Vector2>> Parse(string d)
        {
            var lines = new List<List<Vector2>>();
            List<Vector2> cur = null;
            var tokens = Tokenize(d);
            int i = 0;
            char cmd = 'M';
            Vector2 pos = Vector2.zero, start = Vector2.zero, lastCtrl = Vector2.zero;
            char lastCmd = ' ';
            float Num() => float.Parse(tokens[i++], System.Globalization.CultureInfo.InvariantCulture);
            bool IsNum(int k) => k < tokens.Count && !char.IsLetter(tokens[k][0]);
            while (i < tokens.Count)
            {
                if (!IsNum(i)) cmd = tokens[i++][0];
                bool rel = char.IsLower(cmd);
                char c = char.ToUpperInvariant(cmd);
                Vector2 Pt(Vector2 v) => rel ? pos + v : v;
                switch (c)
                {
                    case 'M':
                        pos = Pt(new Vector2(Num(), Num()));
                        start = pos;
                        cur = new List<Vector2> { pos };
                        lines.Add(cur);
                        // Further pairs after a move are lines.
                        cmd = rel ? 'l' : 'L';
                        break;
                    case 'L':
                        pos = Pt(new Vector2(Num(), Num()));
                        cur.Add(pos);
                        break;
                    case 'H':
                        pos = new Vector2(rel ? pos.x + Num() : Num(), pos.y);
                        cur.Add(pos);
                        break;
                    case 'V':
                        pos = new Vector2(pos.x, rel ? pos.y + Num() : Num());
                        cur.Add(pos);
                        break;
                    case 'C':
                    {
                        var c1 = Pt(new Vector2(Num(), Num()));
                        var c2 = Pt(new Vector2(Num(), Num()));
                        var e = Pt(new Vector2(Num(), Num()));
                        for (int k = 1; k <= 16; k++)
                        {
                            float t = k / 16f, u = 1f - t;
                            cur.Add(u * u * u * pos + 3f * u * u * t * c1 + 3f * u * t * t * c2 + t * t * t * e);
                        }
                        lastCtrl = c2;
                        pos = e;
                        break;
                    }
                    case 'Q':
                    case 'T':
                    {
                        var c1 = c == 'Q' ? Pt(new Vector2(Num(), Num())) : (lastCmd == 'Q' || lastCmd == 'T' ? 2f * pos - lastCtrl : pos);
                        var e = Pt(new Vector2(Num(), Num()));
                        for (int k = 1; k <= 12; k++)
                        {
                            float t = k / 12f, u = 1f - t;
                            cur.Add(u * u * pos + 2f * u * t * c1 + t * t * e);
                        }
                        lastCtrl = c1;
                        pos = e;
                        break;
                    }
                    case 'A':
                    {
                        float rx = Mathf.Abs(Num()), ry = Mathf.Abs(Num()), rot = Num() * Mathf.Deg2Rad;
                        bool large = Num() != 0f, sweep = Num() != 0f;
                        var e = Pt(new Vector2(Num(), Num()));
                        Arc(cur, pos, e, rx, ry, rot, large, sweep);
                        pos = e;
                        break;
                    }
                    case 'Z':
                        cur?.Add(start);
                        pos = start;
                        break;
                    default:
                        i++;
                        break;
                }
                lastCmd = c;
            }
            return lines;
        }

        /// <summary>SVG endpoint arc to points (the spec's centre conversion).</summary>
        static void Arc(List<Vector2> into, Vector2 p0, Vector2 p1, float rx, float ry, float phi, bool large, bool sweep)
        {
            if (rx < 1e-5f || ry < 1e-5f) { into.Add(p1); return; }
            float cp = Mathf.Cos(phi), sp = Mathf.Sin(phi);
            var d = (p0 - p1) * 0.5f;
            float x1 = cp * d.x + sp * d.y, y1 = -sp * d.x + cp * d.y;
            float lambda = x1 * x1 / (rx * rx) + y1 * y1 / (ry * ry);
            if (lambda > 1f) { rx *= Mathf.Sqrt(lambda); ry *= Mathf.Sqrt(lambda); }
            float num = rx * rx * ry * ry - rx * rx * y1 * y1 - ry * ry * x1 * x1;
            float den = rx * rx * y1 * y1 + ry * ry * x1 * x1;
            float coef = Mathf.Sqrt(Mathf.Max(0f, num / Mathf.Max(den, 1e-9f))) * (large == sweep ? -1f : 1f);
            float cxp = coef * rx * y1 / ry, cyp = -coef * ry * x1 / rx;
            var mid = (p0 + p1) * 0.5f;
            var c = new Vector2(cp * cxp - sp * cyp + mid.x, sp * cxp + cp * cyp + mid.y);
            float Ang(Vector2 u, Vector2 v) => Mathf.Atan2(u.x * v.y - u.y * v.x, Vector2.Dot(u, v));
            var a = new Vector2((x1 - cxp) / rx, (y1 - cyp) / ry);
            var b = new Vector2((-x1 - cxp) / rx, (-y1 - cyp) / ry);
            float t0 = Ang(Vector2.right, a), dt = Ang(a, b);
            if (!sweep && dt > 0f) dt -= Mathf.PI * 2f;
            if (sweep && dt < 0f) dt += Mathf.PI * 2f;
            int n = Mathf.Max(4, Mathf.CeilToInt(Mathf.Abs(dt) / (Mathf.PI / 24f)));
            for (int k = 1; k <= n; k++)
            {
                float t = t0 + dt * k / n;
                float ex = rx * Mathf.Cos(t), ey = ry * Mathf.Sin(t);
                into.Add(new Vector2(cp * ex - sp * ey + c.x, sp * ex + cp * ey + c.y));
            }
        }

        static List<string> Tokenize(string d)
        {
            var t = new List<string>();
            var sb = new System.Text.StringBuilder();
            void Flush() { if (sb.Length > 0) { t.Add(sb.ToString()); sb.Clear(); } }
            for (int i = 0; i < d.Length; i++)
            {
                char ch = d[i];
                if (char.IsLetter(ch) && ch != 'e') { Flush(); t.Add(ch.ToString()); }
                else if (ch == ',' || char.IsWhiteSpace(ch)) Flush();
                else if (ch == '-' && sb.Length > 0 && sb[sb.Length - 1] != 'e') { Flush(); sb.Append(ch); }
                else if (ch == '.' && sb.ToString().Contains(".")) { Flush(); sb.Append(ch); }
                else sb.Append(ch);
            }
            Flush();
            return t;
        }
    }

    public static class UIText
    {
        /// <param name="text">English text; shown translated (<see cref="Loc"/>) and re-translated when the
        /// language changes unless <paramref name="localize"/> is false (the caller manages it).</param>
        public static TextMeshPro Make(Transform parent, string text, float height, Color color, bool title = false,
            TextAlignmentOptions align = TextAlignmentOptions.Center, float width = 0.2f, bool localize = true)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshPro>();
            var assets = PumpkinAssets.Instance;
            var font = title ? assets?.titleFont : assets?.bodyFont;
            if (font != null) tmp.font = font;
            tmp.text = Loc.Tr(text);
            if (localize && !string.IsNullOrEmpty(text)) Loc.OnChanged(tmp, () => tmp.text = Loc.Tr(text));
            // TextMeshPro (3D): fontSize 10 is ~1 world unit tall, so height (m) * 10.
            tmp.fontSize = height * 10f / 0.72f;
            tmp.color = color;
            tmp.alignment = align;
            tmp.enableWordWrapping = true;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.rectTransform.sizeDelta = new Vector2(width, height * 2.4f);
            tmp.renderer.shadowCastingMode = ShadowCastingMode.Off;
            tmp.renderer.receiveShadows = false;
            tmp.sortingOrder = 10;
            go.AddComponent<FallbackGlyphKeeper>();
            return tmp;
        }
    }

    /// <summary>
    /// TextMeshPro hides a text's fallback-font sub-meshes when its main renderer goes out of view and
    /// shows them again when that renderer comes back. A label drawn entirely from the fallback (all
    /// Chinese) has an empty main mesh that never comes back, so its glyphs would vanish for good the
    /// first time you looked away. Unity still culls the sub-meshes itself.
    /// </summary>
    [RequireComponent(typeof(TextMeshPro))]
    public sealed class FallbackGlyphKeeper : MonoBehaviour
    {
        TextMeshPro m_Text;

        void Awake() => m_Text = GetComponent<TextMeshPro>();

        void LateUpdate()
        {
            if (m_Text == null || !m_Text.renderer.enabled) return;
            for (int i = 0; i < transform.childCount; i++)
            {
                if (!transform.GetChild(i).TryGetComponent<TMP_SubMesh>(out var sub)) continue;
                var r = sub.renderer;
                if (r != null && !r.enabled) r.enabled = true;
            }
        }
    }

    /// <summary>A rounded-rect surface drawn with the UIPanel shader.</summary>
    public sealed class UISurface : MonoBehaviour
    {
        static Material s_Mat;
        static Mesh s_Quad;
        MeshRenderer m_Renderer;
        MaterialPropertyBlock m_Mpb;
        public Vector2 Size;
        public float Pad = 0.012f;
        public float Radius = 0.01f;
        public Color Top = UITheme.ButtonTop, Bottom = UITheme.ButtonBottom, Rim = UITheme.Rim;
        public Color Glow = new Color(1f, 0.5f, 0.1f, 0f);
        public Texture Icon;
        public Color IconColor = new Color(1, 1, 1, 0);
        public Rect IconRect = new Rect(0.25f, 0.25f, 0.5f, 0.5f);
        public float RimWidth = 0.0015f, Mist, Press, Opacity = 1f;
        /// <summary>How far the hover/selection glow reaches beyond the edge (m); capped inside the padding.</summary>
        public float GlowWidth = 0.004f;

        public static UISurface Create(Transform parent, string name, Vector2 size, float radius, int queueOffset = 0)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var s = go.AddComponent<UISurface>();
            s.Size = size;
            s.Radius = radius;
            if (s_Quad == null) s_Quad = ProcMesh.Quad("UIQuad", 1f, 1f);
            go.AddComponent<MeshFilter>().sharedMesh = s_Quad;
            s.m_Renderer = go.AddComponent<MeshRenderer>();
            if (s_Mat == null) s_Mat = PumpkinAssets.NewMaterial("PumpkinCarving/UIPanel", "UIPanel");
            s.m_Renderer.sharedMaterial = s_Mat;
            s.m_Renderer.shadowCastingMode = ShadowCastingMode.Off;
            s.m_Renderer.receiveShadows = false;
            s.m_Renderer.sortingOrder = queueOffset;
            s.m_Mpb = new MaterialPropertyBlock();
            s.Apply();
            return s;
        }

        public void Apply()
        {
            transform.localScale = new Vector3(Size.x + Pad * 2f, Size.y + Pad * 2f, 1f);
            m_Mpb.Clear();
            m_Mpb.SetVector("_Size", new Vector4(Size.x, Size.y, Pad, Radius));
            m_Mpb.SetColor("_Top", Top);
            m_Mpb.SetColor("_Bottom", Bottom);
            m_Mpb.SetColor("_Rim", Rim);
            m_Mpb.SetColor("_Glow", Glow);
            if (Icon != null) m_Mpb.SetTexture("_Icon", Icon);
            m_Mpb.SetColor("_IconColor", Icon != null ? IconColor : new Color(0, 0, 0, 0));
            m_Mpb.SetVector("_IconRect", new Vector4(IconRect.x, IconRect.y, IconRect.width, IconRect.height));
            m_Mpb.SetVector("_Params", new Vector4(RimWidth, Mist, Press, Opacity));
            m_Mpb.SetFloat("_GlowWidth", GlowWidth);
            m_Renderer.SetPropertyBlock(m_Mpb);
        }

        public void SetVisible(bool v) => m_Renderer.enabled = v;
    }

    /// <summary>
    /// Spatial button: press it with a fingertip (poke), or look/point at it and pinch/trigger.
    /// The panel faces the user along -Z; pokes travel along +Z.
    /// </summary>
    public sealed class UIButton3D : MonoBehaviour, IPointerTarget
    {
        public UISurface Surface { get; private set; }
        public TextMeshPro Label { get; private set; }
        public Action OnClick;
        public bool Toggled { get; private set; }
        public bool Interactable = true;
        public Color AccentTop = UITheme.ActiveTop, AccentBottom = UITheme.ActiveBottom;
        /// <summary>Resting fill; a primary call to action uses the accent colours even when not toggled.</summary>
        public Color BaseTop = UITheme.ButtonTop, BaseBottom = UITheme.ButtonBottom;
        /// <summary>Breathing outer glow that draws the eye to a button (0 = off).</summary>
        public float Pulse;
        public Color LabelColor = UITheme.Text, LabelActiveColor = UITheme.TextDark;
        public Color IconTint = UITheme.Text;
        /// <summary>Hover / press glow colour (the flame buttons glow in their own colour).</summary>
        public Color GlowColor = new Color(1f, 0.55f, 0.15f);
        /// <summary>Called every frame while the button is held down (pinch, trigger or a pushed fingertip).</summary>
        public Action<float> WhileHeld;
        /// <summary>Pressed right now (held by a ray or a fingertip).</summary>
        public bool Held { get; private set; }
        public int Priority => 10;
        UISurface m_SwitchTrack, m_SwitchKnob;
        float m_SwitchPos;
        const float k_SwitchW = 0.019f, k_SwitchH = 0.0105f;

        Vector2 m_Size;
        float m_Hover, m_HoverTarget, m_Press, m_Flash;
        bool m_RayPressed;
        readonly HashSet<Pointer> m_Hovering = new HashSet<Pointer>();
        readonly Dictionary<Pointer, float> m_PokeDepth = new Dictionary<Pointer, float>();
        Transform m_Visual;
        float m_Cooldown;

        /// <param name="inlineIcon">
        /// Icon to the left of the label, the pair centred in the button (otherwise the icon sits
        /// above the label, or fills the button when there is no label).
        /// </param>
        public static UIButton3D Create(Transform parent, string name, Vector2 size, string label, Texture icon = null,
            float textHeight = 0.011f, bool inlineIcon = false, bool iconRight = false)
        {
            var go = new GameObject("Button_" + name);
            go.transform.SetParent(parent, false);
            var b = go.AddComponent<UIButton3D>();
            b.m_Size = size;
            b.m_TextHeight = textHeight;
            b.m_Inline = inlineIcon && icon != null && !string.IsNullOrEmpty(label);
            b.m_IconRight = iconRight;
            b.m_Visual = new GameObject("Visual").transform;
            b.m_Visual.SetParent(go.transform, false);
            b.Surface = UISurface.Create(b.m_Visual, "Surface", size, Mathf.Min(size.x, size.y) * 0.28f, 1);
            b.Surface.Pad = 0.01f;
            var col = go.AddComponent<BoxCollider>();
            col.size = new Vector3(size.x, size.y, 0.02f);
            col.center = new Vector3(0, 0, 0.004f);
            if (icon != null)
            {
                b.Surface.Icon = icon;
                b.Surface.IconColor = UITheme.Text;
            }
            if (!string.IsNullOrEmpty(label))
            {
                b.Label = UIText.Make(b.m_Visual, label, textHeight, UITheme.Text, false, TextAlignmentOptions.Capline, size.x * 0.94f, false);
                b.m_FontSize = b.Label.fontSize;
                b.m_LabelKey = label;
                Loc.OnChanged(b, () => b.ApplyLabel(true));
            }
            b.Layout();
            b.Surface.Apply();
            return b;
        }

        float m_TextHeight, m_FontSize;
        bool m_Inline, m_IconRight;
        string m_LabelKey;

        /// <summary>Positions icon and label. Labels are centred on their cap height, so they sit in the
        /// optical middle regardless of descenders.</summary>
        void Layout()
        {
            var icon = Surface.Icon;
            var size = m_Size;
            // An on/off switch takes the right end; centre the rest in what's left.
            float shift = 0f;
            if (m_SwitchTrack != null)
            {
                size.x -= k_SwitchW + 0.008f;
                shift = -(k_SwitchW + 0.008f) / 2f;
            }
            if (Label == null)
            {
                if (icon == null) return;
                float s = Mathf.Min(size.y, size.x) * 0.66f;
                Surface.IconRect = new Rect(0.5f - s / size.x / 2f, 0.5f - s / size.y / 2f, s / size.x, s / size.y);
                return;
            }
            float capH = m_TextHeight * 0.96f;
            if (m_Inline)
            {
                float iconS = Mathf.Min(size.y * 0.64f, size.x * 0.3f);
                float gap = size.y * 0.18f;
                float avail = size.x - size.y * 0.36f - iconS - gap;
                Label.enableWordWrapping = false;
                Label.fontSize = m_FontSize;
                float textW = Label.GetPreferredValues(Label.text).x;
                if (textW > avail)
                {
                    Label.fontSize = m_FontSize * avail / textW;
                    textW = avail;
                }
                float x0 = -(iconS + gap + textW) / 2f;
                float iconX = (m_IconRight ? -x0 - iconS : x0) + shift;
                float textX = (m_IconRight ? x0 + textW / 2f : x0 + iconS + gap + textW / 2f) + shift;
                Surface.IconRect = new Rect(iconX / m_Size.x + 0.5f, 0.5f - iconS / 2f / size.y, iconS / m_Size.x, iconS / size.y);
                Label.alignment = TextAlignmentOptions.Capline;
                Label.rectTransform.sizeDelta = new Vector2(textW + 0.004f, size.y);
                Label.transform.localPosition = new Vector3(textX, 0f, -0.0015f);
                return;
            }
            FitLabel();
            if (icon != null)
            {
                // Icon above the label; centre the pair vertically.
                float iconH = Mathf.Min(size.y * 0.5f, size.x * 0.6f);
                float gap = size.y * 0.1f;
                float top = (iconH + gap + capH) / 2f;
                Surface.IconRect = new Rect(0.5f - iconH / size.x / 2f, 0.5f + (top - iconH) / size.y, iconH / size.x, iconH / size.y);
                Label.transform.localPosition = new Vector3(0f, top - iconH - gap - capH / 2f, -0.0015f);
            }
            else
            {
                Label.transform.localPosition = new Vector3(shift, 0f, -0.0015f);
            }
        }

        /// <summary>The label's size as laid out (after shrinking to fit).</summary>
        public float LabelFontSize => Label != null ? Label.fontSize : 0f;

        /// <summary>Caps the label's size (so a row of buttons can share one size).</summary>
        public void LimitLabelSize(float fontSize)
        {
            if (Label == null || fontSize >= m_FontSize) return;
            m_FontSize = fontSize;
            Layout();
        }

        /// <summary>Adds an on/off switch at the right end, so a toggle's state reads at a glance.</summary>
        public void AddSwitch()
        {
            if (m_SwitchTrack != null) return;
            m_SwitchTrack = UISurface.Create(m_Visual, "SwitchTrack", new Vector2(k_SwitchW, k_SwitchH), k_SwitchH * 0.5f, 2);
            m_SwitchTrack.Pad = 0.002f;
            m_SwitchTrack.GlowWidth = 0f;
            m_SwitchTrack.transform.localPosition = new Vector3(m_Size.x / 2f - 0.006f - k_SwitchW / 2f, 0f, -0.001f);
            m_SwitchKnob = UISurface.Create(m_SwitchTrack.transform.parent, "SwitchKnob", new Vector2(k_SwitchH * 0.72f, k_SwitchH * 0.72f), k_SwitchH * 0.36f, 3);
            m_SwitchKnob.Pad = 0.001f;
            m_SwitchKnob.GlowWidth = 0f;
            m_SwitchKnob.Top = m_SwitchKnob.Bottom = Color.white;
            m_SwitchKnob.Rim = new Color(0, 0, 0, 0);
            m_SwitchPos = Toggled ? 1f : 0f;
            Layout();
            Refresh();
        }

        void RefreshSwitch()
        {
            if (m_SwitchTrack == null) return;
            m_SwitchPos = Mathf.MoveTowards(m_SwitchPos, Toggled ? 1f : 0f, Time.deltaTime * 8f);
            var on = new Color(0.36f, 0.86f, 0.42f, 1f);
            var off = new Color(0.08f, 0.04f, 0.1f, 0.95f);
            m_SwitchTrack.Top = m_SwitchTrack.Bottom = Color.Lerp(off, on, m_SwitchPos);
            m_SwitchTrack.Rim = Toggled ? new Color(0.1f, 0.3f, 0.12f, 0.8f) : new Color(1f, 0.85f, 0.7f, 0.6f);
            m_SwitchTrack.Opacity = Interactable ? 1f : 0.55f;
            m_SwitchTrack.Apply();
            var c = m_SwitchTrack.transform.localPosition;
            float travel = (k_SwitchW - k_SwitchH) / 2f;
            m_SwitchKnob.transform.localPosition = new Vector3(c.x + Mathf.Lerp(-travel, travel, m_SwitchPos), c.y, c.z - 0.0008f);
            m_SwitchKnob.Top = m_SwitchKnob.Bottom = Toggled ? Color.white : new Color(0.85f, 0.78f, 0.9f, 1f);
            m_SwitchKnob.Apply();
        }

        public void SetToggled(bool on)
        {
            Toggled = on;
            Refresh();
        }

        /// <summary>Sets the label from its English text (translated here).</summary>
        public void SetLabel(string s)
        {
            if (Label == null || m_LabelKey == s) return;
            m_LabelKey = s;
            ApplyLabel(false);
        }

        void ApplyLabel(bool force)
        {
            string text = Loc.Tr(m_LabelKey);
            if (Label == null || (!force && Label.text == text)) return;
            Label.text = text;
            // Stacked labels keep their position (some callers move them); only the size adapts.
            if (m_Inline) Layout(); else FitLabel();
        }

        /// <summary>One line, shrunk if it would overflow (translations run longer or shorter than English).</summary>
        void FitLabel()
        {
            Label.enableWordWrapping = false;
            Label.fontSize = m_FontSize;
            float fit = m_Size.x * 0.88f, w = Label.GetPreferredValues(Label.text).x;
            if (w > fit) Label.fontSize = m_FontSize * fit / w;
        }

        public void SetIcon(Texture t)
        {
            Surface.Icon = t;
            Refresh();
        }

        void Refresh()
        {
            bool accent = Toggled && m_SwitchTrack == null;
            Surface.Top = accent ? AccentTop : BaseTop;
            Surface.Bottom = accent ? AccentBottom : BaseBottom;
            Surface.Rim = accent ? new Color(1f, 0.9f, 0.6f, 0.8f) : UITheme.Rim;
            if (m_Hover > 0.01f && Interactable)
            {
                // The button you're aiming at lights up before you click: a brighter face and a
                // bright rim, not just the glow around it.
                float k = m_Hover;
                Surface.Top = Color.Lerp(Surface.Top, accent ? Color.Lerp(AccentTop, Color.white, 0.35f) : new Color(0.48f, 0.27f, 0.58f, 0.98f), k * 0.8f);
                Surface.Bottom = Color.Lerp(Surface.Bottom, accent ? AccentTop : new Color(0.3f, 0.15f, 0.4f, 0.98f), k * 0.8f);
                Surface.Rim = Color.Lerp(Surface.Rim, new Color(1f, 0.88f, 0.55f, 1f), k);
                Surface.RimWidth = Mathf.Lerp(0.0015f, 0.0026f, k);
            }
            else Surface.RimWidth = 0.0015f;
            Surface.IconColor = accent ? (IconTint == UITheme.Text ? UITheme.TextDark : IconTint) : (Interactable ? IconTint : UITheme.TextDim);
            if (Label != null) Label.color = accent ? LabelActiveColor : (Interactable ? LabelColor : UITheme.TextDim);
            float breath = Pulse > 0f && Interactable ? Pulse * (0.55f + 0.45f * Mathf.Sin(Time.time * 3.2f)) : 0f;
            float glow = Mathf.Max(Mathf.Max(m_Hover * 0.9f, m_Flash), breath);
            Surface.Glow = new Color(GlowColor.r, GlowColor.g, GlowColor.b, glow);
            Surface.Press = m_Press;
            Surface.Opacity = Interactable ? 1f : 0.55f;
            Surface.Apply();
            RefreshSwitch();
        }

        void Click(Pointer p)
        {
            if (!Interactable || m_Cooldown > 0f) return;
            m_Cooldown = 0.25f;
            m_Flash = 1.2f;
            AudioDirector.Instance?.Play(Sfx.Click, transform.position, Toggled ? 0.9f : 1.05f, 0.55f);
            if (p != null) InputHub.Instance?.Platform?.Haptic(p.IsRight, 0.25f, 0.02f);
            OnClick?.Invoke();
        }

        /// <summary>Programmatic press (autopilot / keyboard shortcuts).</summary>
        public void SimulateClick() => Click(null);

        void Update()
        {
            m_Cooldown -= Time.deltaTime;
            var hub = InputHub.Instance;
            float poke = 0f;
            bool pokeHeld = false;
            if (hub != null && Interactable)
            {
                foreach (var p in hub.All)
                {
                    if (!p.Active || !p.HasTip) { m_PokeDepth.Remove(p); continue; }
                    var local = transform.InverseTransformPoint(p.Tip);
                    bool over = Mathf.Abs(local.x) < m_Size.x * 0.5f + 0.004f && Mathf.Abs(local.y) < m_Size.y * 0.5f + 0.004f;
                    if (!over || local.z < -0.04f || local.z > 0.03f) { m_PokeDepth.Remove(p); continue; }
                    // Track approach from the front; click when the finger pushes past the surface.
                    if (!m_PokeDepth.TryGetValue(p, out float prev))
                    {
                        if (local.z < -0.004f) m_PokeDepth[p] = local.z;
                        continue;
                    }
                    poke = Mathf.Max(poke, Mathf.InverseLerp(-0.012f, 0.004f, local.z));
                    if (local.z >= -0.001f) pokeHeld = true;
                    if (prev < -0.001f && local.z >= 0.0f) Click(p);
                    m_PokeDepth[p] = local.z;
                }
            }
            Held = Interactable && (m_RayPressed || pokeHeld);
            if (Held && WhileHeld != null) WhileHeld(Time.deltaTime);
            m_HoverTarget = m_Hovering.Count > 0 ? 1f : Mathf.Max(0f, poke > 0f ? 0.8f : 0f);
            m_Hover = Mathf.MoveTowards(m_Hover, m_HoverTarget, Time.deltaTime * 8f);
            float pressTarget = Mathf.Max(poke, m_RayPressed ? 1f : 0f);
            m_Press = Mathf.MoveTowards(m_Press, pressTarget, Time.deltaTime * 12f);
            m_Flash = Mathf.MoveTowards(m_Flash, 0f, Time.deltaTime * 3f);
            m_Visual.localPosition = new Vector3(0, 0, m_Press * 0.004f);
            float s = 1f + m_Hover * 0.03f - m_Press * 0.02f + m_Flash * 0.02f;
            m_Visual.localScale = new Vector3(s, s, 1f);
            Refresh();
        }

        public void OnHover(Pointer p, in RaycastHit hit)
        {
            if (m_Hovering.Add(p) && Interactable) AudioDirector.Instance?.Play(Sfx.Hover, transform.position, 1f, 0.25f);
        }
        public void OnHoverExit(Pointer p) => m_Hovering.Remove(p);
        public void OnSelect(Pointer p, in RaycastHit hit) => m_RayPressed = true;
        public void OnDrag(Pointer p) { }
        public void OnRelease(Pointer p)
        {
            m_RayPressed = false;
            if (m_Hovering.Contains(p) || (p.Hover as UIButton3D) == this) Click(p);
        }

        void OnDisable()
        {
            m_Hovering.Clear();
            m_PokeDepth.Clear();
            m_RayPressed = false;
        }
    }
}
