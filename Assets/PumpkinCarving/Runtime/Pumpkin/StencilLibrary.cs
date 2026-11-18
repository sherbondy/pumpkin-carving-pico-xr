using System.Collections.Generic;
using UnityEngine;

namespace PumpkinCarving
{
    public enum StencilOp
    {
        EtchLine,   // peel the rind along a line (glows faintly)
        EtchFill,   // peel an area
        ShaveFill,  // scoop flesh away so the wall glows through (shading technique)
        EraseFill,  // leave this area intact (silhouettes inside a shaded area)
        CutLine,    // knife kerf along a line
        CutFill,    // cut all the way through; the piece pops out
    }

    public sealed class StencilShape
    {
        public StencilOp Op;
        public Vector2[] Points;     // design space, meters; +y towards the stem
        public float Depth = 0.78f;  // for shave fills (fraction of the wall)
        public float Width = 0.0024f;// for lines (radius in m)

        public bool IsFill => Op == StencilOp.CutFill || Op == StencilOp.ShaveFill || Op == StencilOp.EraseFill || Op == StencilOp.EtchFill;
    }

    public sealed class StencilDesign
    {
        public string Id;
        public string Name;
        public string Blurb;
        public readonly List<StencilShape> Shapes = new List<StencilShape>();

        public StencilDesign Add(StencilOp op, Vector2[] pts, float depth = 0.78f, float width = 0.0024f)
        {
            Shapes.Add(new StencilShape { Op = op, Points = pts, Depth = depth, Width = width });
            return this;
        }

        /// <summary>The design whose original it is (for rotated copies).</summary>
        public StencilDesign Source;
        public float Angle;

        /// <summary>A copy turned by <paramref name="degrees"/> (anticlockwise as you face it).</summary>
        public StencilDesign Rotated(float degrees)
        {
            var src = Source ?? this;
            if (Mathf.Approximately(Mathf.Repeat(degrees, 360f), 0f)) return src;
            var r = new StencilDesign { Id = src.Id, Name = src.Name, Blurb = src.Blurb, Source = src, Angle = degrees };
            float a = degrees * Mathf.Deg2Rad, c = Mathf.Cos(a), sn = Mathf.Sin(a);
            foreach (var shape in src.Shapes)
            {
                var pts = new Vector2[shape.Points.Length];
                for (int i = 0; i < pts.Length; i++)
                {
                    var p = shape.Points[i];
                    pts[i] = new Vector2(c * p.x - sn * p.y, sn * p.x + c * p.y);
                }
                r.Shapes.Add(new StencilShape { Op = shape.Op, Points = pts, Depth = shape.Depth, Width = shape.Width });
            }
            return r;
        }
    }

    /// <summary>
    /// The classic carving patterns, authored as vector shapes in surface meters (sized for a
    /// ~29 cm pumpkin; they wrap around the front like a taped paper stencil).
    /// </summary>
    public static class StencilLibrary
    {
        static List<StencilDesign> s_All;

        public static IReadOnlyList<StencilDesign> All => s_All ??= Build();

        public static StencilDesign Get(string id)
        {
            foreach (var d in All) if (d.Id == id) return d;
            return All[0];
        }

        static List<StencilDesign> Build()
        {
            return new List<StencilDesign>
            {
                ClassicJack(),
                FrightNight(),
                Ghost(),
                WitchMoon(),
                Bats(),
                Kitty(),
                Skull(),
                SpiderWeb(),
            };
        }

        // ---- Designs ------------------------------------------------------------------------------

        static StencilDesign ClassicJack()
        {
            var d = new StencilDesign { Id = "classic", Name = "Classic Jack", Blurb = "Triangle eyes and a toothy grin." };
            var eye = new[] { new Vector2(-0.074f, 0.010f), new Vector2(-0.022f, 0.010f), new Vector2(-0.046f, 0.062f) };
            d.Add(StencilOp.CutFill, eye);
            d.Add(StencilOp.CutFill, MirrorX(eye));
            d.Add(StencilOp.CutFill, new[] { new Vector2(-0.014f, -0.010f), new Vector2(0.014f, -0.010f), new Vector2(0f, 0.016f) });
            d.Add(StencilOp.CutFill, ToothyMouth(0.088f, -0.027f, 0.016f, 0.048f,
                new[] { (-0.033f, 0.017f, 0.015f), (0.033f, 0.017f, 0.015f) },
                new[] { (0f, 0.019f, 0.014f) }));
            return d;
        }

        static StencilDesign FrightNight()
        {
            var d = new StencilDesign { Id = "fright", Name = "Fright Night", Blurb = "Angry eyes and a fanged grin." };
            var eye = new[] { new Vector2(-0.082f, 0.050f), new Vector2(-0.020f, 0.022f), new Vector2(-0.034f, -0.004f), new Vector2(-0.066f, 0.010f) };
            d.Add(StencilOp.CutFill, eye);
            d.Add(StencilOp.CutFill, MirrorX(eye));
            d.Add(StencilOp.CutFill, new[] { new Vector2(-0.013f, -0.004f), new Vector2(0.013f, -0.004f), new Vector2(0f, -0.024f) });
            // Jagged mouth: fangs down from the top, teeth up from the bottom.
            var pts = new List<Vector2>();
            const float w = 0.092f;
            int topTeeth = 7;
            for (int i = 0; i <= topTeeth * 2; i++)
            {
                float x = Mathf.Lerp(-w, w, i / (float)(topTeeth * 2));
                float k = 1f - (x / w) * (x / w);
                float y = -0.030f - 0.012f * k;
                if (i % 2 == 1 && i > 1 && i < topTeeth * 2 - 1) y -= 0.017f * (0.6f + 0.4f * k);
                pts.Add(new Vector2(x, y));
            }
            int botTeeth = 6;
            for (int i = botTeeth * 2; i >= 0; i--)
            {
                float x = Mathf.Lerp(-w * 0.94f, w * 0.94f, i / (float)(botTeeth * 2));
                float k = 1f - (x / w) * (x / w);
                float y = -0.040f - 0.044f * k;
                if (i % 2 == 1) y += 0.013f * k;
                pts.Add(new Vector2(x, y));
            }
            d.Add(StencilOp.CutFill, pts.ToArray());
            // Furrowed brow lines.
            d.Add(StencilOp.EtchLine, new[] { new Vector2(-0.085f, 0.068f), new Vector2(-0.05f, 0.058f), new Vector2(-0.018f, 0.038f) }, width: 0.0022f);
            d.Add(StencilOp.EtchLine, MirrorX(new[] { new Vector2(-0.085f, 0.068f), new Vector2(-0.05f, 0.058f), new Vector2(-0.018f, 0.038f) }), width: 0.0022f);
            return d;
        }

        static StencilDesign Ghost()
        {
            var d = new StencilDesign { Id = "ghost", Name = "Boo!", Blurb = "A shaded ghost that glows softly." };
            var body = new List<Vector2>();
            // Rounded head.
            for (int i = 0; i <= 20; i++)
            {
                float a = Mathf.Lerp(Mathf.PI, 0f, i / 20f);
                body.Add(new Vector2(Mathf.Cos(a) * 0.046f, 0.030f + Mathf.Sin(a) * 0.046f));
            }
            // Right side with a little waving arm.
            body.Add(new Vector2(0.050f, 0.004f));
            body.Add(new Vector2(0.072f, 0.016f));
            body.Add(new Vector2(0.078f, 0.008f));
            body.Add(new Vector2(0.056f, -0.014f));
            body.Add(new Vector2(0.054f, -0.052f));
            // Wavy hem.
            for (int i = 0; i <= 24; i++)
            {
                float x = Mathf.Lerp(0.054f, -0.054f, i / 24f);
                float y = -0.058f - 0.012f * Mathf.Sin(i / 24f * Mathf.PI * 4f) - 0.006f * Mathf.Sin(i / 24f * Mathf.PI);
                body.Add(new Vector2(x, y));
            }
            body.Add(new Vector2(-0.054f, -0.020f));
            body.Add(new Vector2(-0.074f, -0.004f));
            body.Add(new Vector2(-0.070f, 0.006f));
            body.Add(new Vector2(-0.048f, -0.002f));
            d.Add(StencilOp.ShaveFill, body.ToArray(), depth: 0.72f);
            d.Add(StencilOp.CutFill, Ellipse(new Vector2(-0.018f, 0.036f), 0.0095f, 0.015f, 0f, 20));
            d.Add(StencilOp.CutFill, Ellipse(new Vector2(0.018f, 0.036f), 0.0095f, 0.015f, 0f, 20));
            d.Add(StencilOp.CutFill, Ellipse(new Vector2(0f, 0.002f), 0.012f, 0.017f, 0f, 22));
            // Little floating stars.
            d.Add(StencilOp.CutFill, Star(new Vector2(-0.090f, 0.055f), 0.011f, 0.0045f, 5, 0.2f));
            d.Add(StencilOp.CutFill, Star(new Vector2(0.088f, 0.058f), 0.009f, 0.0038f, 5, -0.3f));
            return d;
        }

        static StencilDesign WitchMoon()
        {
            var d = new StencilDesign { Id = "witch", Name = "Witch's Moon", Blurb = "A witch silhouetted against a glowing moon." };
            d.Add(StencilOp.ShaveFill, Ellipse(new Vector2(0.004f, 0.004f), 0.066f, 0.066f, 0f, 64), depth: 0.82f);
            // Witch on a broomstick, flying left to right (kept intact against the glowing moon).
            var witch = new[]
            {
                // broom handle (lower left to upper right)
                new Vector2(-0.078f, -0.034f), new Vector2(-0.076f, -0.039f), new Vector2(-0.010f, -0.016f),
                // bristles
                new Vector2(0.020f, -0.030f), new Vector2(0.052f, -0.040f), new Vector2(0.046f, -0.026f),
                new Vector2(0.058f, -0.030f), new Vector2(0.046f, -0.016f), new Vector2(0.056f, -0.010f),
                new Vector2(0.026f, -0.010f), new Vector2(0.004f, -0.004f),
                // cape billowing behind
                new Vector2(0.024f, 0.006f), new Vector2(0.040f, 0.022f), new Vector2(0.030f, 0.020f),
                new Vector2(0.038f, 0.034f), new Vector2(0.016f, 0.024f),
                // hat brim and tall crooked hat
                new Vector2(0.004f, 0.034f), new Vector2(0.018f, 0.040f), new Vector2(0.004f, 0.044f),
                new Vector2(0.006f, 0.064f), new Vector2(0.018f, 0.078f), new Vector2(-0.004f, 0.066f),
                new Vector2(-0.010f, 0.044f), new Vector2(-0.026f, 0.040f), new Vector2(-0.012f, 0.036f),
                // face with pointy nose and chin
                new Vector2(-0.020f, 0.030f), new Vector2(-0.016f, 0.026f), new Vector2(-0.022f, 0.020f),
                new Vector2(-0.012f, 0.018f),
                // arm reaching to the broom
                new Vector2(-0.022f, 0.008f), new Vector2(-0.030f, -0.004f), new Vector2(-0.026f, -0.010f),
                new Vector2(-0.016f, -0.004f), new Vector2(-0.012f, -0.012f), new Vector2(-0.040f, -0.022f),
            };
            d.Add(StencilOp.EraseFill, witch);
            d.Add(StencilOp.CutFill, Star(new Vector2(-0.092f, 0.050f), 0.012f, 0.005f, 5, 0.1f));
            d.Add(StencilOp.CutFill, Star(new Vector2(0.090f, 0.056f), 0.009f, 0.0037f, 5, -0.25f));
            d.Add(StencilOp.CutFill, Star(new Vector2(0.088f, -0.050f), 0.008f, 0.0033f, 5, 0.4f));
            d.Add(StencilOp.CutFill, Star(new Vector2(-0.088f, -0.046f), 0.007f, 0.003f, 5, -0.1f));
            return d;
        }

        static StencilDesign Bats()
        {
            var d = new StencilDesign { Id = "bats", Name = "Bat Swarm", Blurb = "Bats flutter past a crescent moon." };
            d.Add(StencilOp.ShaveFill, Crescent(new Vector2(-0.058f, 0.030f), 0.034f, new Vector2(0.016f, 0.010f), 0.030f), depth: 0.8f);
            d.Add(StencilOp.CutFill, Bat(new Vector2(0.012f, -0.006f), 0.13f, 0.05f));
            d.Add(StencilOp.CutFill, Bat(new Vector2(0.066f, 0.054f), 0.052f, -0.25f));
            d.Add(StencilOp.CutFill, Bat(new Vector2(-0.068f, -0.050f), 0.046f, 0.3f));
            d.Add(StencilOp.CutFill, Bat(new Vector2(0.078f, -0.052f), 0.036f, -0.15f));
            return d;
        }

        static StencilDesign Kitty()
        {
            var d = new StencilDesign { Id = "kitty", Name = "Black Cat", Blurb = "Glowing cat eyes and whiskers." };
            // Head outline with ears, etched.
            var head = new List<Vector2>();
            for (int i = 0; i <= 28; i++)
            {
                float a = Mathf.Lerp(-0.15f * Mathf.PI, 1.15f * Mathf.PI, i / 28f);
                head.Add(new Vector2(Mathf.Cos(a) * 0.066f, -0.004f - Mathf.Sin(a) * 0.052f));
            }
            head.Add(new Vector2(-0.058f, 0.030f));
            head.Add(new Vector2(-0.062f, 0.082f));
            head.Add(new Vector2(-0.024f, 0.050f));
            head.Add(new Vector2(0.024f, 0.050f));
            head.Add(new Vector2(0.062f, 0.082f));
            head.Add(new Vector2(0.058f, 0.030f));
            head.Add(head[0]);
            d.Add(StencilOp.EtchLine, head.ToArray(), width: 0.0026f);
            var eye = Almond(new Vector2(-0.027f, 0.010f), 0.018f, 0.010f, 0.18f);
            d.Add(StencilOp.CutFill, eye);
            d.Add(StencilOp.CutFill, MirrorX(eye));
            d.Add(StencilOp.CutFill, new[] { new Vector2(-0.008f, -0.012f), new Vector2(0.008f, -0.012f), new Vector2(0f, -0.022f) });
            d.Add(StencilOp.EtchLine, new[] { new Vector2(0f, -0.022f), new Vector2(0f, -0.030f), new Vector2(-0.008f, -0.036f), new Vector2(-0.016f, -0.032f) }, width: 0.002f);
            d.Add(StencilOp.EtchLine, new[] { new Vector2(0f, -0.030f), new Vector2(0.008f, -0.036f), new Vector2(0.016f, -0.032f) }, width: 0.002f);
            for (int s = -1; s <= 1; s += 2)
            for (int k = 0; k < 3; k++)
            {
                float y = -0.016f - k * 0.008f;
                d.Add(StencilOp.CutLine, new[] { new Vector2(s * 0.022f, y + 0.002f), new Vector2(s * 0.056f, y + 0.006f - k * 0.006f), new Vector2(s * 0.086f, y + 0.004f - k * 0.012f) }, width: 0.0014f);
            }
            return d;
        }

        static StencilDesign Skull()
        {
            var d = new StencilDesign { Id = "skull", Name = "Grinning Skull", Blurb = "Hollow eyes and rattling teeth." };
            var cranium = new List<Vector2>();
            for (int i = 0; i <= 30; i++)
            {
                float a = Mathf.Lerp(Mathf.PI * -0.12f, Mathf.PI * 1.12f, i / 30f);
                cranium.Add(new Vector2(Mathf.Cos(a) * 0.072f, 0.012f + Mathf.Sin(a) * 0.062f));
            }
            cranium.Add(new Vector2(-0.058f, -0.030f));
            cranium.Add(new Vector2(-0.044f, -0.040f));
            cranium.Add(new Vector2(-0.040f, -0.072f));
            cranium.Add(new Vector2(0.040f, -0.072f));
            cranium.Add(new Vector2(0.044f, -0.040f));
            cranium.Add(new Vector2(0.058f, -0.030f));
            cranium.Add(cranium[0]);
            d.Add(StencilOp.EtchLine, cranium.ToArray(), width: 0.0028f);
            d.Add(StencilOp.ShaveFill, Ellipse(new Vector2(0f, -0.004f), 0.064f, 0.050f, 0f, 40), depth: 0.35f);
            var eye = Ellipse(new Vector2(-0.031f, 0.014f), 0.022f, 0.019f, -0.25f, 26);
            d.Add(StencilOp.CutFill, eye);
            d.Add(StencilOp.CutFill, MirrorX(eye));
            d.Add(StencilOp.CutFill, new[] { new Vector2(0f, -0.004f), new Vector2(-0.011f, -0.028f), new Vector2(-0.003f, -0.025f), new Vector2(0f, -0.030f), new Vector2(0.003f, -0.025f), new Vector2(0.011f, -0.028f) });
            for (int i = 0; i < 6; i++)
            {
                float x = -0.035f + i * 0.014f;
                d.Add(StencilOp.CutFill, RoundedRect(new Vector2(x, -0.052f), 0.0105f, 0.017f, 0.003f));
            }
            d.Add(StencilOp.EtchLine, new[] { new Vector2(0.040f, 0.060f), new Vector2(0.034f, 0.046f), new Vector2(0.042f, 0.038f), new Vector2(0.036f, 0.030f) }, width: 0.0016f);
            return d;
        }

        static StencilDesign SpiderWeb()
        {
            var d = new StencilDesign { Id = "web", Name = "Spider's Web", Blurb = "A dangling spider in an etched web." };
            var hub = new Vector2(-0.030f, 0.060f);
            int spokes = 8;
            var spokeDirs = new Vector2[spokes];
            for (int i = 0; i < spokes; i++)
            {
                float a = Mathf.Lerp(-Mathf.PI * 0.95f, -Mathf.PI * 0.05f, i / (float)(spokes - 1));
                spokeDirs[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                d.Add(StencilOp.EtchLine, new[] { hub, hub + spokeDirs[i] * 0.10f }, width: 0.0016f);
            }
            for (int ring = 1; ring <= 4; ring++)
            {
                float r = ring * 0.022f;
                var arc = new List<Vector2>();
                for (int i = 0; i < spokes; i++)
                {
                    arc.Add(hub + spokeDirs[i] * r);
                    if (i < spokes - 1)
                    {
                        var mid = (spokeDirs[i] + spokeDirs[i + 1]).normalized;
                        arc.Add(hub + mid * r * 0.86f); // sagging silk between spokes
                    }
                }
                d.Add(StencilOp.EtchLine, arc.ToArray(), width: 0.0014f);
            }
            var spider = new Vector2(0.040f, -0.030f);
            d.Add(StencilOp.EtchLine, new[] { new Vector2(0.040f, 0.074f), spider + new Vector2(0f, 0.022f) }, width: 0.0012f);
            d.Add(StencilOp.CutFill, Ellipse(spider + new Vector2(0f, -0.006f), 0.016f, 0.019f, 0f, 24));
            d.Add(StencilOp.CutFill, Ellipse(spider + new Vector2(0f, 0.017f), 0.009f, 0.008f, 0f, 18));
            for (int s = -1; s <= 1; s += 2)
            for (int k = 0; k < 4; k++)
            {
                float y = 0.012f - k * 0.008f;
                var p0 = spider + new Vector2(s * 0.010f, y);
                var p1 = spider + new Vector2(s * (0.030f + k * 0.002f), y + 0.014f - k * 0.004f);
                var p2 = spider + new Vector2(s * (0.040f + k * 0.003f), y - 0.010f - k * 0.006f);
                d.Add(StencilOp.CutLine, new[] { p0, p1, p2 }, width: 0.0016f);
            }
            return d;
        }

        // ---- Shape helpers ------------------------------------------------------------------------

        public static Vector2[] MirrorX(Vector2[] pts)
        {
            var r = new Vector2[pts.Length];
            for (int i = 0; i < pts.Length; i++) r[pts.Length - 1 - i] = new Vector2(-pts[i].x, pts[i].y);
            return r;
        }

        public static Vector2[] Ellipse(Vector2 c, float rx, float ry, float rot, int n)
        {
            var r = new Vector2[n];
            float cs = Mathf.Cos(rot), sn = Mathf.Sin(rot);
            for (int i = 0; i < n; i++)
            {
                float a = i / (float)n * MathUtil.TwoPi;
                var p = new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry);
                r[i] = c + new Vector2(cs * p.x - sn * p.y, sn * p.x + cs * p.y);
            }
            return r;
        }

        public static Vector2[] Star(Vector2 c, float ro, float ri, int points, float rot)
        {
            var r = new Vector2[points * 2];
            for (int i = 0; i < points * 2; i++)
            {
                float a = rot + Mathf.PI / 2f + i * Mathf.PI / points;
                float rad = (i % 2 == 0) ? ro : ri;
                r[i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rad;
            }
            return r;
        }

        public static Vector2[] Almond(Vector2 c, float halfLen, float halfH, float tilt)
        {
            var pts = new List<Vector2>();
            int n = 14;
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n;
                pts.Add(new Vector2(Mathf.Lerp(-halfLen, halfLen, t), Mathf.Sin(t * Mathf.PI) * halfH));
            }
            for (int i = n - 1; i > 0; i--)
            {
                float t = i / (float)n;
                pts.Add(new Vector2(Mathf.Lerp(-halfLen, halfLen, t), -Mathf.Sin(t * Mathf.PI) * halfH * 0.8f));
            }
            float cs = Mathf.Cos(tilt), sn = Mathf.Sin(tilt);
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                pts[i] = c + new Vector2(cs * p.x - sn * p.y, sn * p.x + cs * p.y);
            }
            return pts.ToArray();
        }

        public static Vector2[] RoundedRect(Vector2 c, float w, float h, float r)
        {
            var pts = new List<Vector2>();
            float hw = w / 2f - r, hh = h / 2f - r;
            Vector2[] corners = { new Vector2(hw, hh), new Vector2(-hw, hh), new Vector2(-hw, -hh), new Vector2(hw, -hh) };
            for (int k = 0; k < 4; k++)
            for (int i = 0; i <= 4; i++)
            {
                float a = (k + i / 4f) * Mathf.PI / 2f;
                pts.Add(c + corners[k] + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
            }
            return pts.ToArray();
        }

        /// <summary>Circle (c, r) minus the overlapping "bite" circle (c + bite, rb).</summary>
        public static Vector2[] Crescent(Vector2 c, float r, Vector2 bite, float rb)
        {
            var bc = c + bite;
            float d = bite.magnitude;
            // Intersection points of the two circles.
            float a = (r * r - rb * rb + d * d) / (2f * d);
            float h = Mathf.Sqrt(Mathf.Max(0f, r * r - a * a));
            var dir = bite / d;
            var mid = c + dir * a;
            var perp = new Vector2(-dir.y, dir.x);
            var p1 = mid + perp * h;
            var p2 = mid - perp * h;
            float a1 = Mathf.Atan2(p1.y - c.y, p1.x - c.x);
            float a2 = Mathf.Atan2(p2.y - c.y, p2.x - c.x);
            // Outer arc on the big circle from p1 to p2, going the long way (away from the bite).
            float sweep = Mathf.Repeat(a2 - a1, MathUtil.TwoPi);
            var pts = new List<Vector2>();
            const int n = 40;
            for (int i = 0; i <= n; i++)
            {
                float t = a1 + sweep * i / n;
                pts.Add(c + new Vector2(Mathf.Cos(t), Mathf.Sin(t)) * r);
            }
            // Inner arc on the bite circle from p2 back to p1 (the part inside the big circle).
            float b1 = Mathf.Atan2(p2.y - bc.y, p2.x - bc.x);
            float b2 = Mathf.Atan2(p1.y - bc.y, p1.x - bc.x);
            float bs = Mathf.Repeat(b2 - b1, MathUtil.TwoPi) - MathUtil.TwoPi;
            for (int i = 1; i < n; i++)
            {
                float t = b1 + bs * i / n;
                pts.Add(bc + new Vector2(Mathf.Cos(t), Mathf.Sin(t)) * rb);
            }
            return pts.ToArray();
        }

        /// <summary>Bat silhouette: body, ears and scalloped wings. span = wingtip to wingtip.</summary>
        public static Vector2[] Bat(Vector2 c, float span, float rot)
        {
            float s = span / 2f;
            var half = new List<Vector2>
            {
                new Vector2(0f, 0.20f), new Vector2(0.05f, 0.24f), new Vector2(0.07f, 0.36f), new Vector2(0.10f, 0.20f),
                new Vector2(0.14f, 0.16f), new Vector2(0.30f, 0.30f), new Vector2(0.55f, 0.36f), new Vector2(0.80f, 0.30f),
                new Vector2(1.00f, 0.12f), new Vector2(0.86f, 0.06f), new Vector2(0.80f, -0.10f), new Vector2(0.66f, -0.02f),
                new Vector2(0.56f, -0.16f), new Vector2(0.42f, -0.06f), new Vector2(0.30f, -0.18f), new Vector2(0.20f, -0.06f),
                new Vector2(0.10f, -0.10f), new Vector2(0.05f, -0.24f), new Vector2(0f, -0.28f),
            };
            var pts = new List<Vector2>();
            foreach (var p in half) pts.Add(p);
            for (int i = half.Count - 2; i >= 1; i--) pts.Add(new Vector2(-half[i].x, half[i].y));
            float cs = Mathf.Cos(rot), sn = Mathf.Sin(rot);
            var r = new Vector2[pts.Count];
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i] * s;
                r[i] = c + new Vector2(cs * p.x - sn * p.y, sn * p.x + cs * p.y);
            }
            return r;
        }

        /// <summary>Grin with rectangular teeth. Teeth tuples are (centerX, height, width).</summary>
        public static Vector2[] ToothyMouth(float halfWidth, float topY, float topCurve, float bottomCurve,
            (float x, float h, float w)[] topTeeth, (float x, float h, float w)[] bottomTeeth)
        {
            float Top(float x) { float k = 1f - (x / halfWidth) * (x / halfWidth); return topY - topCurve * k; }
            float Bottom(float x) { float k = 1f - (x / halfWidth) * (x / halfWidth); return topY - 0.004f - bottomCurve * k; }

            var pts = new List<Vector2>();
            var xs = new List<float>();
            for (int i = 0; i <= 24; i++) xs.Add(Mathf.Lerp(-halfWidth, halfWidth, i / 24f));
            foreach (var t in topTeeth) { xs.Add(t.x - t.w / 2f); xs.Add(t.x + t.w / 2f); }
            xs.Sort();
            foreach (float x in xs)
            {
                float y = Top(x);
                foreach (var t in topTeeth)
                {
                    if (Mathf.Abs(x - (t.x - t.w / 2f)) < 1e-5f) { pts.Add(new Vector2(x, y)); y -= t.h; }
                    else if (Mathf.Abs(x - (t.x + t.w / 2f)) < 1e-5f) { pts.Add(new Vector2(x, y - t.h)); }
                    else if (x > t.x - t.w / 2f && x < t.x + t.w / 2f) y -= t.h;
                }
                pts.Add(new Vector2(x, y));
            }
            var bx = new List<float>();
            for (int i = 1; i < 24; i++) bx.Add(Mathf.Lerp(-halfWidth, halfWidth, i / 24f));
            foreach (var t in bottomTeeth) { bx.Add(t.x - t.w / 2f); bx.Add(t.x + t.w / 2f); }
            bx.Sort();
            bx.Reverse();
            foreach (float x in bx)
            {
                float y = Bottom(x);
                foreach (var t in bottomTeeth)
                {
                    if (Mathf.Abs(x - (t.x + t.w / 2f)) < 1e-5f) { pts.Add(new Vector2(x, y)); y += t.h; }
                    else if (Mathf.Abs(x - (t.x - t.w / 2f)) < 1e-5f) { pts.Add(new Vector2(x, y + t.h)); }
                    else if (x > t.x - t.w / 2f && x < t.x + t.w / 2f) y += t.h;
                }
                pts.Add(new Vector2(x, y));
            }
            return pts.ToArray();
        }
    }
}
