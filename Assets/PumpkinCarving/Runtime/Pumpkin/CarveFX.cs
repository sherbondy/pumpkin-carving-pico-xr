using UnityEngine;
using UnityEngine.Rendering;

namespace PumpkinCarving
{
    /// <summary>Particle effects: pumpkin debris, magic sparkles, candle embers and smoke.</summary>
    public sealed class CarveFX : MonoBehaviour
    {
        public static CarveFX Instance { get; private set; }

        ParticleSystem m_Debris, m_Sparkle, m_Smoke, m_Seeds;

        void Awake()
        {
            Instance = this;
            m_Debris = MakeDebris();
            m_Seeds = MakeSeeds();
            m_Sparkle = MakeGlowSystem("Sparkles", 0);
            m_Smoke = MakeSmoke();
        }

        static Material ParticleMat(int mode)
        {
            var m = PumpkinAssets.NewMaterial("PumpkinCarving/Particle", mode == 0 ? "ParticleAdd" : "ParticleAlpha");
            m.SetFloat("_Mode", mode);
            if (mode == 0)
            {
                m.SetFloat("_Src", (float)BlendMode.One); m.SetFloat("_Dst", (float)BlendMode.One);
                m.SetFloat("_SrcA", (float)BlendMode.Zero); m.SetFloat("_DstA", (float)BlendMode.One);
            }
            else
            {
                m.SetFloat("_Src", (float)BlendMode.One); m.SetFloat("_Dst", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_SrcA", (float)BlendMode.One); m.SetFloat("_DstA", (float)BlendMode.OneMinusSrcAlpha);
            }
            return m;
        }

        ParticleSystem MakeDebris()
        {
            var go = new GameObject("PumpkinDebris");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.55f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.0025f, 0.0065f);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2f);
            main.gravityModifier = 1f;
            main.maxParticles = 600;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.55f, 0.1f), new Color(1f, 0.82f, 0.4f));
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 35f;
            shape.radius = 0.004f;
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.separateAxes = true;
            rot.x = new ParticleSystem.MinMaxCurve(-8f, 8f);
            rot.y = new ParticleSystem.MinMaxCurve(-8f, 8f);
            rot.z = new ParticleSystem.MinMaxCurve(-8f, 8f);
            var col = ps.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.World;
            col.mode = ParticleSystemCollisionMode.Collision3D;
            col.quality = ParticleSystemCollisionQuality.Low;
            col.dampen = 0.6f;
            col.bounce = 0.25f;
            col.lifetimeLoss = 0.1f;
            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 1), new Keyframe(0.85f, 1), new Keyframe(1, 0)));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            var b = new MeshBuilder();
            ProcMesh.AddBox(b, Vector3.zero, new Vector3(1f, 0.6f, 0.8f), Quaternion.identity, Color.white);
            r.mesh = b.ToMesh("DebrisMesh");
            var mat = PumpkinAssets.NewMaterial("PumpkinCarving/EnvLit", "Debris");
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Rough", 0.45f);
            mat.SetFloat("_Wrap", 0.5f);
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return ps;
        }

        ParticleSystem MakeSeeds()
        {
            var ps = MakeDebris();
            ps.gameObject.name = "PumpkinSeeds";
            var main = ps.main;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.95f, 0.9f, 0.7f), new Color(1f, 0.95f, 0.8f));
            main.startSize = new ParticleSystem.MinMaxCurve(0.006f, 0.009f);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.mesh = ProcMesh.Sphere("Seed", 0.5f, 8, 5);
            ps.transform.localScale = Vector3.one;
            return ps;
        }

        ParticleSystem MakeGlowSystem(string name, int mode)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.3f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.01f, 0.028f);
            main.gravityModifier = -0.05f;
            main.maxParticles = 400;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.8f, 0.4f), new Color(0.7f, 1f, 0.6f));
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.02f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.15f), new GradientAlphaKey(0, 1) });
            col.color = g;
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.15f;
            noise.frequency = 1.2f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sharedMaterial = ParticleMat(mode);
            r.shadowCastingMode = ShadowCastingMode.Off;
            return ps;
        }

        ParticleSystem MakeSmoke()
        {
            var ps = MakeGlowSystem("Smoke", 1);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.06f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.05f);
            main.gravityModifier = -0.04f;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.6f, 0.6f, 0.65f, 0.35f), new Color(0.75f, 0.75f, 0.8f, 0.25f));
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0.6f, 1, 2.6f));
            return ps;
        }

        static void Emit(ParticleSystem ps, Vector3 pos, Vector3 dir, int count)
        {
            if (ps == null) return;
            ps.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(dir.sqrMagnitude > 1e-6f ? dir : Vector3.up));
            ps.Emit(count);
        }

        public void Debris(Vector3 pos, Vector3 normal, int count = 3) => Emit(m_Debris, pos, normal, count);
        public void Burst(Vector3 pos, Vector3 normal, int count = 20)
        {
            Emit(m_Debris, pos, normal, count);
            Emit(m_Seeds, pos, normal, Mathf.Max(1, count / 6));
        }
        public void Sparkle(Vector3 pos, int count = 12) => Emit(m_Sparkle, pos, Vector3.up, count);
        public void Smoke(Vector3 pos, int count = 6) => Emit(m_Smoke, pos, Vector3.up, count);

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
