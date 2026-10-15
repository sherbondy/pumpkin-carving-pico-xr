using System.Collections.Generic;
using UnityEngine;

namespace PumpkinCarving
{
    public enum CarveTool { Knife, Gouge, Etcher, Drill, Stamp, Regrow }

    public enum StampShape { Star, Moon, Bat, Heart, Ghost, Spider }

    public sealed class ToolSpec
    {
        public CarveTool Id;
        public string Name;
        public string Hint;
        public float Radius;        // meters at size 1
        public bool Cuts;           // cuts through (triggers island check)
        public bool SingleShot;     // acts once per press (drill, stamp)
        public Loop Sound;
    }

    public static class CarveTools
    {
        public static readonly ToolSpec[] All =
        {
            new ToolSpec { Id = CarveTool.Knife, Name = "Knife", Hint = "Cut all the way through. Close a shape and it pops out!", Radius = 0.0017f, Cuts = true, Sound = Loop.Knife },
            new ToolSpec { Id = CarveTool.Gouge, Name = "Gouge", Hint = "Scoop the flesh thin so light glows through.", Radius = 0.0075f, Sound = Loop.Gouge },
            new ToolSpec { Id = CarveTool.Etcher, Name = "Etcher", Hint = "Peel the skin for delicate glowing lines.", Radius = 0.0024f, Sound = Loop.Etch },
            new ToolSpec { Id = CarveTool.Drill, Name = "Drill", Hint = "Pop perfect round holes. Tap to drill.", Radius = 0.0065f, Cuts = true, SingleShot = true, Sound = Loop.Knife },
            new ToolSpec { Id = CarveTool.Stamp, Name = "Stamps", Hint = "Press a cookie-cutter shape right through.", Radius = 0.02f, Cuts = true, SingleShot = true, Sound = Loop.Knife },
            new ToolSpec { Id = CarveTool.Regrow, Name = "Regrow", Hint = "A little magic to heal mistakes.", Radius = 0.01f, Sound = Loop.Etch },
        };

        public static ToolSpec Get(CarveTool t) => All[(int)t];

        public static readonly string[] StampNames = { "Star", "Moon", "Bat", "Heart", "Ghost", "Spider" };

        /// <summary>Stamp outline in design space (meters, +y = towards the stem), unit size ≈ 4 cm.</summary>
        public static Vector2[] StampPolygon(StampShape s, float size)
        {
            float k = size / 0.04f;
            Vector2[] pts;
            switch (s)
            {
                case StampShape.Moon:
                    pts = StencilLibrary.Crescent(Vector2.zero, 0.019f, new Vector2(0.009f, 0.006f), 0.016f);
                    break;
                case StampShape.Bat:
                    pts = StencilLibrary.Bat(Vector2.zero, 0.046f, 0f);
                    break;
                case StampShape.Heart:
                    pts = Heart(0.019f);
                    break;
                case StampShape.Ghost:
                    pts = GhostShape(0.017f);
                    break;
                case StampShape.Spider:
                    pts = StencilLibrary.Star(Vector2.zero, 0.02f, 0.006f, 8, 0.2f);
                    break;
                default:
                    pts = StencilLibrary.Star(Vector2.zero, 0.02f, 0.008f, 5, 0f);
                    break;
            }
            for (int i = 0; i < pts.Length; i++) pts[i] *= k;
            return pts;
        }

        static Vector2[] Heart(float r)
        {
            var pts = new List<Vector2>();
            for (int i = 0; i < 48; i++)
            {
                float t = i / 48f * MathUtil.TwoPi;
                float x = 16f * Mathf.Pow(Mathf.Sin(t), 3f);
                float y = 13f * Mathf.Cos(t) - 5f * Mathf.Cos(2f * t) - 2f * Mathf.Cos(3f * t) - Mathf.Cos(4f * t);
                pts.Add(new Vector2(x, y + 2f) * (r / 16f));
            }
            return pts.ToArray();
        }

        static Vector2[] GhostShape(float r)
        {
            var pts = new List<Vector2>();
            for (int i = 0; i <= 16; i++)
            {
                float a = Mathf.Lerp(0f, Mathf.PI, i / 16f);
                pts.Add(new Vector2(Mathf.Cos(a) * r, r * 0.3f + Mathf.Sin(a) * r));
            }
            for (int i = 0; i <= 12; i++)
            {
                float x = Mathf.Lerp(-r, r, i / 12f);
                pts.Add(new Vector2(x, -r * 1.05f + 0.25f * r * Mathf.Sin(i / 12f * Mathf.PI * 3f)));
            }
            return pts.ToArray();
        }

        // ---- Tool models (tip at origin, body along -Z) -------------------------------------------

        public static GameObject BuildModel(CarveTool tool, StampShape stamp, Transform parent)
        {
            var root = new GameObject("Tool_" + tool);
            root.transform.SetParent(parent, false);
            var metal = Mat(new Color(0.78f, 0.80f, 0.84f), 6, 0.28f, 0.6f);
            var wood = Mat(new Color(0.55f, 0.34f, 0.18f), 1, 0.6f, 0.04f);
            var orange = Mat(new Color(0.95f, 0.38f, 0.05f), 0, 0.4f, 0.05f);
            var dark = Mat(new Color(0.08f, 0.07f, 0.09f), 0, 0.5f, 0.05f);

            switch (tool)
            {
                case CarveTool.Knife:
                {
                    var b = new MeshBuilder();
                    // Tapered serrated blade.
                    int n = 16;
                    for (int i = 0; i < n; i++)
                    {
                        float z0 = -i * 0.0045f, z1 = -(i + 1) * 0.0045f;
                        float h0 = Mathf.Lerp(0.002f, 0.014f, i / (float)n), h1 = Mathf.Lerp(0.002f, 0.014f, (i + 1) / (float)n);
                        float serr = (i % 2 == 0) ? 0.0008f : 0f;
                        ProcMesh.AddBox(b, new Vector3(0, (h0 + h1) * 0.25f - serr * 0.5f, (z0 + z1) * 0.5f), new Vector3(0.0012f, (h0 + h1) * 0.5f + serr, 0.0046f), Quaternion.identity, Color.white);
                    }
                    Part(root, "Blade", b.ToMesh("Blade"), metal);
                    var hb = new MeshBuilder();
                    ProcMesh.AddRoundedBox(hb, new Vector3(0, 0.005f, -0.115f), new Vector3(0.013f, 0.02f, 0.085f), 0.006f, Quaternion.identity, Color.white);
                    Part(root, "Handle", hb.ToMesh("Handle"), orange);
                    break;
                }
                case CarveTool.Gouge:
                {
                    var scoop = new MeshBuilder();
                    var path = new List<Vector3>();
                    var rad = new List<float>();
                    for (int i = 0; i <= 6; i++) { path.Add(new Vector3(0, 0, -i * 0.008f)); rad.Add(Mathf.Lerp(0.0055f, 0.0025f, i / 6f)); }
                    ProcMesh.AddTube(scoop, path, rad, 10, Color.white);
                    Part(root, "Scoop", scoop.ToMesh("Scoop"), metal);
                    Part(root, "Handle", ProcMesh.Tube("Handle", new[] { new Vector3(0, 0, -0.045f), new Vector3(0, 0, -0.13f) }, new[] { 0.008f, 0.0095f }, 14, Color.white), wood);
                    break;
                }
                case CarveTool.Etcher:
                {
                    Part(root, "Tip", ProcMesh.Tube("Tip", new[] { Vector3.zero, new Vector3(0, 0, -0.02f) }, new[] { 0.0004f, 0.0035f }, 10, Color.white, false), metal);
                    Part(root, "Body", ProcMesh.Tube("Body", new[] { new Vector3(0, 0, -0.02f), new Vector3(0, 0, -0.12f) }, new[] { 0.0055f, 0.0065f }, 14, Color.white), dark);
                    Part(root, "Band", ProcMesh.Tube("Band", new[] { new Vector3(0, 0, -0.028f), new Vector3(0, 0, -0.036f) }, new[] { 0.0062f, 0.0062f }, 14, Color.white), orange);
                    break;
                }
                case CarveTool.Drill:
                {
                    var bit = new MeshBuilder();
                    var path = new List<Vector3>();
                    var rad = new List<float>();
                    for (int i = 0; i <= 24; i++)
                    {
                        float a = i * 1.2f;
                        path.Add(new Vector3(Mathf.Cos(a) * 0.0018f, Mathf.Sin(a) * 0.0018f, -i * 0.0022f));
                        rad.Add(0.0022f);
                    }
                    ProcMesh.AddTube(bit, path, rad, 8, Color.white);
                    Part(root, "Bit", bit.ToMesh("Bit"), metal);
                    Part(root, "Handle", ProcMesh.Tube("Handle", new[] { new Vector3(0, 0, -0.052f), new Vector3(0, 0, -0.12f) }, new[] { 0.0085f, 0.0105f }, 14, Color.white), orange);
                    break;
                }
                case CarveTool.Stamp:
                {
                    var poly = StampPolygon(stamp, 0.034f);
                    var ring = new MeshBuilder();
                    for (int i = 0; i < poly.Length; i++)
                    {
                        var a = poly[i];
                        var c = poly[(i + 1) % poly.Length];
                        var mid = (a + c) * 0.5f;
                        float len = (c - a).magnitude;
                        float ang = Mathf.Atan2(c.y - a.y, c.x - a.x) * Mathf.Rad2Deg;
                        ProcMesh.AddBox(ring, new Vector3(mid.x, mid.y, -0.006f), new Vector3(len + 0.0008f, 0.0009f, 0.012f), Quaternion.Euler(0, 0, ang), Color.white);
                    }
                    Part(root, "Cutter", ring.ToMesh("Cutter"), metal);
                    var knob = new MeshBuilder();
                    ProcMesh.AddRoundedBox(knob, new Vector3(0, 0, -0.022f), new Vector3(0.02f, 0.02f, 0.02f), 0.008f, Quaternion.identity, Color.white);
                    Part(root, "Knob", knob.ToMesh("Knob"), orange);
                    break;
                }
                default:
                {
                    Part(root, "Stick", ProcMesh.Tube("Stick", new[] { new Vector3(0, 0, -0.012f), new Vector3(0, 0, -0.17f) }, new[] { 0.0035f, 0.005f }, 10, Color.white), dark);
                    var star = new MeshBuilder();
                    var pts = StencilLibrary.Star(Vector2.zero, 0.012f, 0.005f, 5, 0f);
                    int c = star.AddVertex(Vector3.zero, Vector3.back, Vector2.zero, Color.white);
                    foreach (var p in pts) star.AddVertex(new Vector3(p.x, p.y, 0), Vector3.back, Vector2.zero, Color.white);
                    for (int i = 0; i < pts.Length; i++)
                    {
                        star.AddTriangle(c, c + 1 + i, c + 1 + (i + 1) % pts.Length);
                        star.AddTriangle(c, c + 1 + (i + 1) % pts.Length, c + 1 + i);
                    }
                    var glow = Mat(new Color(1f, 0.85f, 0.4f), 0, 0.3f, 0.04f);
                    glow.SetColor("_Emission", new Color(1.2f, 0.8f, 0.3f));
                    Part(root, "Star", star.ToMesh("Star"), glow);
                    break;
                }
            }
            return root;
        }

        static Material Mat(Color c, int pattern, float rough, float f0)
        {
            var m = PumpkinAssets.NewMaterial("PumpkinCarving/EnvLit", "ToolMat");
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Pattern", pattern);
            m.SetFloat("_PatternScale", 3f);
            m.SetFloat("_Rough", rough);
            m.SetFloat("_F0", f0);
            m.SetFloat("_JackReceive", 0.6f);
            return m;
        }

        static void Part(GameObject root, string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}
