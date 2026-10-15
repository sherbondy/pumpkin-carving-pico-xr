using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PumpkinCarving
{
    /// <summary>Tags a collider as a real-world surface.</summary>
    public sealed class SurfaceTag : MonoBehaviour
    {
        public DetectedSurface Surface;
    }

    /// <summary>
    /// Mirrors detected real-world planes as invisible physics surfaces (pieces bounce on your real
    /// table) and as light receivers drawn over passthrough (contact shadows, candle light and the
    /// jack-o'-lantern projection on real walls and tables).
    /// </summary>
    public sealed class SurfaceManager : MonoBehaviour
    {
        public static SurfaceManager Instance { get; private set; }
        public const int SurfaceLayer = 0;

        IXRPlatform m_Platform;
        Material m_Receiver;
        readonly Dictionary<System.Guid, GameObject> m_Objects = new Dictionary<System.Guid, GameObject>();
        bool m_ReceiversVisible = true;
        GameObject m_Floor;

        public void Init(IXRPlatform platform)
        {
            Instance = this;
            m_Platform = platform;
            m_Receiver = PumpkinAssets.NewMaterial("PumpkinCarving/MRReceiver", "SurfaceReceiver");
            m_Receiver.SetFloat("_ShadowStrength", 0.5f);
            platform.SurfacesChanged += Rebuild;
            // Virtual floor at the tracking-origin floor height (always available).
            m_Floor = new GameObject("VirtualFloor");
            m_Floor.transform.SetParent(transform, false);
            var col = m_Floor.AddComponent<BoxCollider>();
            col.size = new Vector3(60f, 0.1f, 60f);
            col.center = new Vector3(0, -0.05f, 0);
            m_Floor.AddComponent<SurfaceTag>().Surface = new DetectedSurface { Kind = SurfaceKind.Floor, Normal = Vector3.up, Rotation = Quaternion.Euler(90, 0, 0) };
            Rebuild();
        }

        public IEnumerable<DetectedSurface> Surfaces => m_Platform != null ? m_Platform.Surfaces : null;

        public void SetReceiversVisible(bool on)
        {
            m_ReceiversVisible = on;
            foreach (var go in m_Objects.Values)
                if (go != null && go.TryGetComponent<MeshRenderer>(out var mr)) mr.enabled = on;
        }

        void Rebuild()
        {
            var seen = new HashSet<System.Guid>();
            foreach (var s in m_Platform.Surfaces)
            {
                seen.Add(s.Id);
                if (!m_Objects.TryGetValue(s.Id, out var go) || go == null)
                {
                    go = new GameObject("Surface_" + s.Kind);
                    go.transform.SetParent(transform, false);
                    go.AddComponent<MeshFilter>();
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = m_Receiver;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.enabled = m_ReceiversVisible;
                    go.AddComponent<MeshCollider>();
                    go.AddComponent<SurfaceTag>();
                    m_Objects[s.Id] = go;
                }
                go.GetComponent<SurfaceTag>().Surface = s;
                var mesh = BuildMesh(s);
                var mf = go.GetComponent<MeshFilter>();
                if (mf.sharedMesh != null) Destroy(mf.sharedMesh);
                mf.sharedMesh = mesh;
                go.GetComponent<MeshCollider>().sharedMesh = mesh;
            }
            var stale = new List<System.Guid>();
            foreach (var kv in m_Objects) if (!seen.Contains(kv.Key)) stale.Add(kv.Key);
            foreach (var id in stale)
            {
                if (m_Objects[id] != null) Destroy(m_Objects[id]);
                m_Objects.Remove(id);
            }
        }

        // Width of the soft border where light and shadow fade out before a plane's edge, so the
        // relight never ends in a hard line where detection stopped short of the real edge.
        const float k_Feather = 0.09f;

        static Mesh BuildMesh(DetectedSurface s)
        {
            Vector3[] outline;
            int[] tris;
            if (s.Vertices != null && s.Vertices.Length >= 3 && s.Triangles != null && s.Triangles.Length >= 3)
            {
                outline = s.Vertices;
                tris = s.Triangles;
            }
            else
            {
                // Quad from centre/extents in the plane's local XY.
                var right = s.Rotation * Vector3.right * s.Extents.x;
                var up = s.Rotation * Vector3.up * s.Extents.y;
                var c = s.Center;
                outline = new[] { c - right - up, c + right - up, c + right + up, c - right + up };
                tris = new[] { 0, 1, 2, 0, 2, 3 };
            }

            // Inner copy scaled about the centroid (an affine map, so the plane's own
            // triangulation stays valid) at full strength; the original outline at zero.
            var centroid = Vector3.zero;
            foreach (var v in outline) centroid += v;
            centroid /= outline.Length;
            float minHalf = Mathf.Max(0.05f, Mathf.Min(s.Extents.x, s.Extents.y));
            float k = Mathf.Clamp(1f - k_Feather / minHalf, 0.45f, 0.95f);

            var b = new MeshBuilder();
            int n = outline.Length;
            var solid = Color.white;
            var clear = new Color(1f, 1f, 1f, 0f);
            for (int i = 0; i < n; i++) b.AddVertex(centroid + (outline[i] - centroid) * k, s.Normal, new Vector2(0.5f, 0.5f), solid);
            for (int i = 0; i < n; i++) b.AddVertex(outline[i], s.Normal, new Vector2(0.5f, 0.5f), clear);

            void Tri(int a, int c, int d)
            {
                var nrm = Vector3.Cross(b.Positions[c] - b.Positions[a], b.Positions[d] - b.Positions[a]);
                if (Vector3.Dot(nrm, s.Normal) >= 0f) b.AddTriangle(a, c, d); else b.AddTriangle(a, d, c);
            }
            for (int i = 0; i + 2 < tris.Length; i += 3) Tri(tris[i], tris[i + 1], tris[i + 2]);
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Tri(i, j, n + j);
                Tri(i, n + j, n + i);
            }
            var mesh = b.ToMesh("Surface");
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Raycast against real surfaces (and the virtual floor).</summary>
        public bool Raycast(Ray ray, out RaycastHit hit, out DetectedSurface surface)
        {
            surface = null;
            hit = default;
            var hits = Physics.RaycastAll(ray, 15f, Physics.DefaultRaycastLayers | (1 << 2), QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            foreach (var h in hits)
            {
                var tag = h.collider.GetComponent<SurfaceTag>();
                if (tag == null || h.distance >= best) continue;
                best = h.distance;
                hit = h;
                surface = tag.Surface;
            }
            return surface != null;
        }

        void OnDestroy()
        {
            if (m_Platform != null) m_Platform.SurfacesChanged -= Rebuild;
            if (Instance == this) Instance = null;
        }
    }
}
