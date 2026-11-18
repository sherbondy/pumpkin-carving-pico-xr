using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PumpkinCarving
{
    /// <summary>A carved-out piece that pops out of the pumpkin and tumbles with physics.</summary>
    public sealed class PumpkinChunk : MonoBehaviour
    {
        public static readonly List<PumpkinChunk> Live = new List<PumpkinChunk>();
        const int MaxLive = 40;

        static Material s_SkinMat, s_FleshMat;
        float m_Age;
        float m_Life = 24f;
        Vector3 m_BaseScale;
        Mesh m_Mesh;
        public bool Persistent { get; set; }
        public Rigidbody Body { get; private set; }

        static Material SkinMat
        {
            get
            {
                if (s_SkinMat == null)
                {
                    s_SkinMat = PumpkinAssets.NewMaterial("PumpkinCarving/PumpkinShell", "ChunkSkin");
                    s_SkinMat.EnableKeyword("_CHUNK");
                    s_SkinMat.SetFloat("_Chunk", 1f);
                }
                return s_SkinMat;
            }
        }

        static Material FleshMat
        {
            get
            {
                if (s_FleshMat == null)
                {
                    s_FleshMat = PumpkinAssets.NewMaterial("PumpkinCarving/PumpkinFlesh", "ChunkFlesh");
                    s_FleshMat.EnableKeyword("_CHUNK");
                    s_FleshMat.SetFloat("_Chunk", 1f);
                }
                return s_FleshMat;
            }
        }

        /// <summary>Creates the chunk in the pumpkin's frame and launches it.</summary>
        public static PumpkinChunk Spawn(Pumpkin pumpkin, ChunkData data, bool physics)
        {
            // Recentre so the chunk spins about its own middle.
            for (int i = 0; i < data.Positions.Count; i++) data.Positions[i] -= data.Centroid;
            var mesh = data.ToMesh();

            var go = new GameObject(data.IsLid ? "PumpkinLid" : "PumpkinChunk") { layer = data.IsLid ? 0 : 2 };
            go.transform.SetPositionAndRotation(pumpkin.transform.TransformPoint(data.Centroid), pumpkin.transform.rotation);
            go.transform.localScale = pumpkin.transform.lossyScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { SkinMat, FleshMat };
            mr.shadowCastingMode = ShadowCastingMode.On;
            var mpb = new MaterialPropertyBlock();
            mpb.SetFloat("_Variant", pumpkin.Variant);
            mpb.SetVector("_Shape", pumpkin.Shape.ShaderShape);
            if (pumpkin.SkinBake != null) mpb.SetTexture("_SkinBake", pumpkin.SkinBake);
            mpb.SetVector("_SkinA", pumpkin.SkinA);
            mpb.SetVector("_SkinB", pumpkin.SkinB);
            mpb.SetVector("_SkinParams", pumpkin.SkinParams);
            mr.SetPropertyBlock(mpb);

            var chunk = go.AddComponent<PumpkinChunk>();
            chunk.m_Mesh = mesh;
            chunk.m_BaseScale = go.transform.localScale;

            var b = mesh.bounds;
            var col = go.AddComponent<BoxCollider>();
            col.center = b.center;
            col.size = Vector3.Max(b.size, Vector3.one * 0.004f);
            if (pumpkin.ShellCollider != null) Physics.IgnoreCollision(col, pumpkin.ShellCollider);

            if (physics)
            {
                var rb = go.AddComponent<Rigidbody>();
                float volume = data.Area * pumpkin.Shape.Thickness;
                rb.mass = Mathf.Clamp(volume * 900f, 0.005f, 0.6f);
                rb.linearDamping = 0.05f;
                rb.angularDamping = 0.2f;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                var outward = pumpkin.transform.TransformDirection(data.OutwardNormal).normalized;
                var flat = Vector3.ProjectOnPlane(outward, Vector3.up);
                rb.linearVelocity = outward * Random.Range(0.55f, 0.85f) + flat.normalized * 0.35f + Vector3.up * Random.Range(0.75f, 1.05f);
                rb.angularVelocity = Random.onUnitSphere * Random.Range(2f, 7f);
                chunk.Body = rb;
            }

            Live.Add(chunk);
            while (Live.Count > MaxLive)
            {
                var oldest = Live[0];
                Live.RemoveAt(0);
                if (oldest != null && !oldest.Persistent) oldest.m_Age = Mathf.Max(oldest.m_Age, oldest.m_Life - 0.8f);
            }
            return chunk;
        }

        void Update()
        {
            if (Persistent) return;
            m_Age += Time.deltaTime;
            if (transform.position.y < -5f) { Destroy(gameObject); return; }
            float fade = Mathf.InverseLerp(m_Life, m_Life - 0.8f, m_Age);
            if (m_Age > m_Life - 0.8f)
                transform.localScale = m_BaseScale * Mathf.Max(0.001f, MathUtil.EaseOutCubic(fade));
            if (m_Age >= m_Life) Destroy(gameObject);
        }

        void OnDestroy()
        {
            Live.Remove(this);
            ObjectUtil.SafeDestroy(m_Mesh);
        }

        public static void ClearAll()
        {
            foreach (var c in Live.ToArray())
                if (c != null) ObjectUtil.SafeDestroy(c.gameObject);
            Live.Clear();
        }
    }
}
