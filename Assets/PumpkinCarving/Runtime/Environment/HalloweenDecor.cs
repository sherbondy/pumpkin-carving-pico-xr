using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PumpkinCarving
{
    /// <summary>
    /// Halloween set dressing that works in your real room (night relight) and in the hollow:
    /// circling bats, floating candles that light the space, friendly sheet ghosts, a dangling
    /// spider, low mist and embers drifting up from the lit jack-o'-lantern.
    /// </summary>
    public sealed class HalloweenDecor : MonoBehaviour
    {
        sealed class Bat
        {
            public Transform Root, WingL, WingR;
            public float Radius, Height, Speed, Phase, Wobble;
        }

        sealed class Floater
        {
            public Transform Root;
            public Candle Candle;
            public Vector3 Offset;
            public float Phase;
        }

        sealed class GhostActor
        {
            public Transform Root;
            public float Radius, Height, Speed, Phase;
        }

        readonly List<Bat> m_Bats = new List<Bat>();
        readonly List<Floater> m_Candles = new List<Floater>();
        readonly List<GhostActor> m_Ghosts = new List<GhostActor>();
        Transform m_Spider, m_Thread;
        ParticleSystem m_Mist, m_Embers;
        Transform m_Center;
        float m_NextFlap;
        float m_Visibility, m_Target;
        Vector3 m_SpiderAnchor;

        public bool Shown => m_Target > 0.5f;
        /// <summary>Show the dangling spider (its own toggle).</summary>
        public bool SpidersOn = true;
        /// <summary>Set while in Spooky Hollow: the spider hangs from its lantern post.</summary>
        public SpookyHollow InHollow;

        public static HalloweenDecor Build(Transform parent)
        {
            var go = new GameObject("HalloweenDecor");
            go.transform.SetParent(parent, false);
            var d = go.AddComponent<HalloweenDecor>();
            d.Generate();
            return d;
        }

        public void SetCenter(Transform center) => m_Center = center;

        float c0Y() => m_Center != null ? m_Center.position.y : 0f;

        /// <summary>The room's ceiling above a point (a detected ceiling plane, else a typical 2.4 m).</summary>
        static float CeilingHeight(Vector3 p)
        {
            float best = 2.4f;
            var platform = InputHub.Instance != null ? InputHub.Instance.Platform : null;
            if (platform != null)
                foreach (var s in platform.Surfaces)
                    if (s.Kind == SurfaceKind.Ceiling && s.Center.y > p.y + 0.3f && s.Center.y < 3.5f)
                        best = s.Center.y - 0.01f;
            return best;
        }

        public void Show(bool on)
        {
            m_Target = on ? 1f : 0f;
            if (on) gameObject.SetActive(true);
        }

        void Generate()
        {
            var dark = PumpkinAssets.NewMaterial("PumpkinCarving/EnvLit", "BatSkin");
            dark.SetColor("_BaseColor", new Color(0.06f, 0.045f, 0.06f));
            dark.SetFloat("_Rough", 0.6f);
            dark.SetFloat("_Cull", 0f);
            dark.SetFloat("_Translucency", 0.4f);
            var eyeMat = PumpkinAssets.NewMaterial("PumpkinCarving/Glow", "BatEye");
            eyeMat.SetColor("_Color", new Color(1f, 0.15f, 0.05f, 1f));
            eyeMat.SetFloat("_Size", 0.02f);
            eyeMat.SetFloat("_Falloff", 8f);
            eyeMat.SetFloat("_Core", 2f);
            var quad = ProcMesh.Quad("DecorQuad", 1f, 1f);
            var wingMesh = WingMesh();
            var body = ProcMesh.Sphere("BatBody", 1f, 10, 7);

            var rng = new System.Random(77);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            for (int i = 0; i < 7; i++)
            {
                var root = new GameObject("Bat").transform;
                root.SetParent(transform, false);
                var b = new GameObject("Body");
                b.transform.SetParent(root, false);
                b.transform.localScale = new Vector3(0.028f, 0.03f, 0.05f);
                b.AddComponent<MeshFilter>().sharedMesh = body;
                b.AddComponent<MeshRenderer>().sharedMaterial = dark;
                Transform Wing(float side)
                {
                    var w = new GameObject(side < 0 ? "WingL" : "WingR").transform;
                    w.SetParent(root, false);
                    w.localScale = new Vector3(side * 0.16f, 0.16f, 0.16f);
                    w.gameObject.AddComponent<MeshFilter>().sharedMesh = wingMesh;
                    var mr = w.gameObject.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = dark;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    return w;
                }
                var bat = new Bat
                {
                    Root = root, WingL = Wing(-1f), WingR = Wing(1f),
                    Radius = R(1.1f, 2.6f), Height = R(1.7f, 2.5f), Speed = R(0.5f, 0.9f) * (i % 2 == 0 ? 1f : -1f),
                    Phase = R(0, 10), Wobble = R(0.15f, 0.4f),
                };
                for (int e = 0; e < 2; e++)
                {
                    var eye = new GameObject("Eye");
                    eye.transform.SetParent(root, false);
                    eye.transform.localPosition = new Vector3(e == 0 ? -0.008f : 0.008f, 0.012f, 0.045f);
                    eye.AddComponent<MeshFilter>().sharedMesh = quad;
                    eye.AddComponent<MeshRenderer>().sharedMaterial = eyeMat;
                }
                m_Bats.Add(bat);
            }

            // Floating candles.
            for (int i = 0; i < 6; i++)
            {
                var root = new GameObject("FloatingCandle").transform;
                root.SetParent(transform, false);
                var c = root.gameObject.AddComponent<Candle>();
                c.Build(R(1.2f, 1.6f));
                c.SetLit(true, true);
                c.Brightness = 0.8f;
                float a = i / 6f * MathUtil.TwoPi + R(-0.3f, 0.3f);
                m_Candles.Add(new Floater
                {
                    Root = root, Candle = c, Phase = R(0, 10),
                    Offset = new Vector3(Mathf.Cos(a) * R(1.0f, 1.9f), R(1.55f, 2.1f), Mathf.Sin(a) * R(1.0f, 1.9f)),
                });
            }

            // Ghosts.
            var ghostMat = PumpkinAssets.NewMaterial("PumpkinCarving/Ghost", "Ghost");
            var ghostMesh = GhostMesh();
            for (int i = 0; i < 2; i++)
            {
                var g = new GameObject("Ghost").transform;
                g.SetParent(transform, false);
                g.gameObject.AddComponent<MeshFilter>().sharedMesh = ghostMesh;
                var mr = g.gameObject.AddComponent<MeshRenderer>();
                mr.sharedMaterial = ghostMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                var mpb = new MaterialPropertyBlock();
                mpb.SetFloat("_Seed", i * 3.7f);
                mr.SetPropertyBlock(mpb);
                m_Ghosts.Add(new GhostActor { Root = g, Radius = i == 0 ? 2.1f : 2.8f, Height = i == 0 ? 1.5f : 1.9f, Speed = i == 0 ? 0.22f : -0.17f, Phase = i * 2.4f });
            }

            BuildSpider(dark);
            m_Mist = MakeMist();
            m_Embers = MakeEmbers();
            gameObject.SetActive(false);
        }

        static Mesh WingMesh()
        {
            // Scalloped membrane spanning from the body (x = 0) out to x = 1.
            var b = new MeshBuilder();
            var top = new[] { new Vector2(0f, 0.05f), new Vector2(0.25f, 0.2f), new Vector2(0.55f, 0.28f), new Vector2(0.85f, 0.24f), new Vector2(1f, 0.1f) };
            var bottom = new[] { new Vector2(0f, -0.08f), new Vector2(0.25f, -0.04f), new Vector2(0.4f, -0.14f), new Vector2(0.6f, -0.02f), new Vector2(0.75f, -0.12f), new Vector2(0.9f, 0.0f), new Vector2(1f, 0.1f) };
            int c = b.AddVertex(new Vector3(0, 0, 0), Vector3.up, Vector2.zero, Color.white);
            var rim = new List<Vector2>(top);
            for (int i = bottom.Length - 2; i >= 0; i--) rim.Add(bottom[i]);
            foreach (var p in rim) b.AddVertex(new Vector3(p.x, 0, p.y), Vector3.up, p, Color.white);
            for (int i = 0; i < rim.Count - 1; i++) b.AddTriangle(c, c + 1 + i, c + 2 + i);
            return b.ToMesh("Wing");
        }

        static Mesh GhostMesh()
        {
            const float h = 0.42f;
            Vector2 Profile(float t)
            {
                // t = 0 at the hem, 1 at the crown.
                float y = Mathf.Lerp(-0.14f, h - 0.14f, t);
                float r;
                if (t > 0.72f) r = 0.13f * Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow((t - 0.72f) / 0.28f, 2f)));
                else r = Mathf.Lerp(0.2f, 0.13f, Mathf.Pow(t / 0.72f, 0.7f));
                return new Vector2(Mathf.Max(r, 0.0005f), y);
            }
            // The face is drawn per pixel in the Ghost shader from the UVs.
            return ProcMesh.Lathe("GhostSheet", Profile, 64, 40);
        }

        void BuildSpider(Material dark)
        {
            m_Spider = new GameObject("Spider").transform;
            m_Spider.SetParent(transform, false);
            var b = new MeshBuilder();
            b.Append(ProcMesh.Sphere("Abdomen", 1f, 12, 8), Matrix4x4.TRS(new Vector3(0, 0.012f, 0), Quaternion.identity, new Vector3(0.018f, 0.022f, 0.018f)), Color.white);
            b.Append(ProcMesh.Sphere("Head", 1f, 10, 6), Matrix4x4.TRS(new Vector3(0, -0.018f, 0), Quaternion.identity, Vector3.one * 0.011f), Color.white);
            for (int s = -1; s <= 1; s += 2)
            for (int k = 0; k < 4; k++)
            {
                float a = (k - 1.5f) * 0.45f;
                var root = new Vector3(s * 0.008f, -0.012f, 0);
                var knee = root + new Vector3(s * 0.03f, 0.02f, Mathf.Sin(a) * 0.03f);
                var foot = root + new Vector3(s * 0.05f, -0.03f, Mathf.Sin(a) * 0.05f);
                ProcMesh.AddTube(b, new[] { root, knee, foot }, new[] { 0.0018f, 0.0015f, 0.0008f }, 4, Color.white);
            }
            var go = m_Spider.gameObject;
            go.AddComponent<MeshFilter>().sharedMesh = b.ToMesh("Spider");
            go.AddComponent<MeshRenderer>().sharedMaterial = dark;
            m_Thread = new GameObject("Thread").transform;
            m_Thread.SetParent(transform, false);
            m_Thread.gameObject.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Tube("Thread", new[] { Vector3.zero, Vector3.up }, new[] { 0.0004f, 0.0004f }, 3, Color.white, false);
            var silk = PumpkinAssets.NewMaterial("PumpkinCarving/Unlit", "Silk");
            silk.SetColor("_Color", new Color(0.8f, 0.85f, 0.9f, 0.5f));
            m_Thread.gameObject.AddComponent<MeshRenderer>().sharedMaterial = silk;
        }

        ParticleSystem MakeMist()
        {
            var go = new GameObject("RoomMist");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(10f, 16f);
            main.startSpeed = 0.02f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 0.9f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.55f, 0.6f, 0.85f, 0.035f), new Color(0.5f, 0.7f, 0.65f, 0.055f));
            main.maxParticles = 40;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission;
            em.rateOverTime = 3f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(5f, 0.1f, 5f);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.3f), new GradientAlphaKey(1, 0.7f), new GradientAlphaKey(0, 1) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            var m = PumpkinAssets.NewMaterial("PumpkinCarving/Particle", "RoomMist");
            m.SetFloat("_Mode", 1);
            m.SetFloat("_Src", (float)BlendMode.One); m.SetFloat("_Dst", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcA", (float)BlendMode.One); m.SetFloat("_DstA", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_Softness", 1.5f);
            r.sharedMaterial = m;
            r.alignment = ParticleSystemRenderSpace.View;
            return ps;
        }

        ParticleSystem MakeEmbers()
        {
            var go = new GameObject("Embers");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.08f, 0.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.004f, 0.009f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.6f, 0.15f), new Color(1f, 0.35f, 0.05f));
            main.gravityModifier = -0.02f;
            main.maxParticles = 60;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission;
            em.rateOverTime = 4f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = 0.04f;
            sh.rotation = new Vector3(-90, 0, 0);
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.12f;
            noise.frequency = 1.5f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(new Color(1f, 0.3f, 0.1f), 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            var m = PumpkinAssets.NewMaterial("PumpkinCarving/Particle", "Embers");
            m.SetFloat("_Mode", 0);
            m.SetFloat("_Src", (float)BlendMode.One); m.SetFloat("_Dst", (float)BlendMode.One);
            m.SetFloat("_SrcA", (float)BlendMode.Zero); m.SetFloat("_DstA", (float)BlendMode.One);
            m.SetFloat("_Softness", 2f);
            m.SetFloat("_Intensity", 2f);
            r.sharedMaterial = m;
            return ps;
        }

        void Update()
        {
            m_Visibility = Mathf.MoveTowards(m_Visibility, m_Target, Time.deltaTime * 0.6f);
            if (m_Visibility <= 0f && m_Target <= 0f)
            {
                gameObject.SetActive(false);
                return;
            }
            float t = Time.time;
            var center = m_Center != null ? m_Center.position : Vector3.zero;
            var floorY = 0f;
            float vis = MathUtil.Smooth01(m_Visibility);
            var cam = Camera.main;

            foreach (var b in m_Bats)
            {
                float a = t * b.Speed + b.Phase;
                float r = b.Radius * (1f + 0.25f * Mathf.Sin(a * 1.7f));
                var pos = new Vector3(center.x + Mathf.Cos(a) * r, floorY + b.Height + Mathf.Sin(a * 2.3f) * b.Wobble, center.z + Mathf.Sin(a) * r);
                // Enter/exit by swooping from above.
                pos.y += (1f - vis) * 2.5f;
                var vel = new Vector3(-Mathf.Sin(a) * Mathf.Sign(b.Speed), Mathf.Cos(a * 2.3f) * 0.3f, Mathf.Cos(a) * Mathf.Sign(b.Speed));
                b.Root.SetPositionAndRotation(pos, Quaternion.LookRotation(vel.normalized, Vector3.up) * Quaternion.Euler(0, 0, Mathf.Sin(a * 3f) * 20f));
                float flap = Mathf.Sin(t * 16f + b.Phase * 3f) * 55f;
                b.WingL.localRotation = Quaternion.Euler(0, 0, flap);
                b.WingR.localRotation = Quaternion.Euler(0, 0, -flap);
                b.Root.localScale = Vector3.one * vis;
            }
            if (t > m_NextFlap && vis > 0.5f && m_Bats.Count > 0)
            {
                var bat = m_Bats[Random.Range(0, m_Bats.Count)];
                AudioDirector.Instance?.Play(Sfx.Flap, bat.Root.position, Random.Range(0.9f, 1.2f), 0.5f);
                m_NextFlap = t + Random.Range(3f, 7f);
            }

            var rig = LightingRig.Instance;
            foreach (var c in m_Candles)
            {
                var pos = new Vector3(center.x + c.Offset.x, floorY + c.Offset.y + Mathf.Sin(t * 0.8f + c.Phase) * 0.06f, center.z + c.Offset.z);
                pos.y += (1f - vis) * 0.8f;
                c.Root.position = pos;
                c.Root.rotation = Quaternion.Euler(Mathf.Sin(t * 0.6f + c.Phase) * 4f, 0, Mathf.Cos(t * 0.5f + c.Phase) * 4f);
                c.Candle.Brightness = 0.8f * vis;
                if (rig != null && vis > 0.05f) rig.AddPointGlow(c.Candle.FlamePosition, 1.6f, c.Candle.LightColor * 0.45f * c.Candle.Intensity);
            }

            foreach (var g in m_Ghosts)
            {
                float a = t * g.Speed + g.Phase;
                var pos = new Vector3(center.x + Mathf.Cos(a) * g.Radius, floorY + g.Height + Mathf.Sin(t * 0.9f + g.Phase) * 0.12f, center.z + Mathf.Sin(a) * g.Radius);
                g.Root.position = pos;
                // Turn to peek at the viewer every so often, otherwise face the direction of travel.
                var travel = new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a)) * Mathf.Sign(g.Speed);
                var toCam = cam != null ? Vector3.ProjectOnPlane(cam.transform.position - pos, Vector3.up).normalized : travel;
                float peek = MathUtil.Smooth01(Mathf.Sin(t * 0.35f + g.Phase) * 2f);
                var look = Vector3.Slerp(travel, toCam, peek);
                // Ghost face is on -Z.
                g.Root.rotation = Quaternion.LookRotation(-look, Vector3.up) * Quaternion.Euler(Mathf.Sin(t + g.Phase) * 6f, 0, 0);
                g.Root.localScale = Vector3.one * vis;
            }

            if (m_Spider != null)
            {
                bool show = SpidersOn;
                if (m_Spider.gameObject.activeSelf != show)
                {
                    m_Spider.gameObject.SetActive(show);
                    m_Thread.gameObject.SetActive(show);
                }
                if (show)
                {
                    // Hangs from something real and stays there: the lantern post's arm in the hollow,
                    // in your room from the ceiling beside the station (on your right, clear of the
                    // panel), so it never follows your view around.
                    Vector3 anchor;
                    float scale = 1f;
                    if (InHollow != null)
                    {
                        anchor = InHollow.SpiderAnchor;
                        scale = 1.6f;
                    }
                    else
                    {
                        var c = m_Center != null ? m_Center : transform;
                        anchor = c.position + c.right * 0.55f + c.forward * 0.18f;
                        anchor.y = CeilingHeight(anchor);
                    }
                    m_SpiderAnchor = anchor;
                    // Lowers itself slowly, pauses, climbs back a little; sways gently on the thread.
                    float cycle = 0.5f + 0.5f * Mathf.Sin(t * 0.3f);
                    float maxDrop = InHollow != null ? 0.75f : Mathf.Clamp(anchor.y - (c0Y() + 0.35f), 0.4f, 1.2f);
                    float drop = Mathf.Lerp(maxDrop * 0.45f, maxDrop, cycle) * vis + 0.05f;
                    var sway = new Vector3(Mathf.Sin(t * 1.1f), 0f, Mathf.Cos(t * 0.83f)) * (0.012f * drop);
                    var sp = anchor + Vector3.down * drop + sway;
                    m_Spider.localScale = Vector3.one * scale;
                    m_Spider.SetPositionAndRotation(sp, Quaternion.Euler(0f, Mathf.Sin(t * 0.25f) * 35f, 0f));
                    m_Thread.position = sp + Vector3.up * 0.03f * scale;
                    m_Thread.rotation = Quaternion.FromToRotation(Vector3.up, (anchor - m_Thread.position).normalized);
                    m_Thread.localScale = new Vector3(scale, Mathf.Max(0.001f, (anchor - m_Thread.position).magnitude), scale);
                }
            }

            if (m_Mist != null)
            {
                m_Mist.transform.position = new Vector3(center.x, floorY + 0.08f, center.z);
                if (vis > 0.3f && !m_Mist.isPlaying) m_Mist.Play();
                if (vis < 0.3f && m_Mist.isPlaying) m_Mist.Stop();
            }
            if (m_Embers != null)
            {
                var wb = CarvingController.Instance != null ? CarvingController.Instance.Target : null;
                bool lit = wb != null && wb.Candle != null && wb.Candle.Lit;
                if (lit)
                {
                    m_Embers.transform.position = wb.transform.position + Vector3.up * (wb.Shape.Ry * wb.transform.lossyScale.y + 0.01f);
                    if (!m_Embers.isPlaying) m_Embers.Play();
                }
                else if (m_Embers.isPlaying) m_Embers.Stop();
            }
        }
    }
}
