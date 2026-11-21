using System.Collections.Generic;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>
    /// Shows where a controller (or a hand's own aim ray) points on the menus: a small dot on the
    /// panel with a faint ray back to the controller, and the button under it lit up before you
    /// click. Eye gaze gets no dot (it would chase your eyes). Kept quiet while carving: nothing over
    /// the pumpkin, nothing while that hand holds a tool.
    /// </summary>
    public sealed class PointerCursors : MonoBehaviour
    {
        public static PointerCursors Instance { get; private set; }
        /// <summary>Show a dot for the mouse too (autopilot captures; the Editor has its own cursor).</summary>
        public static bool IncludeMouse;

        sealed class Cursor
        {
            public Transform Dot, Ray;
            public Material DotMat, RayMat;
            public float Shown;
        }

        InputHub m_Input;
        readonly Dictionary<Pointer, Cursor> m_Cursors = new Dictionary<Pointer, Cursor>();
        static readonly RaycastHit[] s_Hits = new RaycastHit[16];
        static Mesh s_Disc, s_Ring, s_Rod;

        public static PointerCursors Create(Transform parent, InputHub input)
        {
            var go = new GameObject("PointerCursors");
            go.transform.SetParent(parent, false);
            var c = go.AddComponent<PointerCursors>();
            c.m_Input = input;
            Instance = c;
            return c;
        }

        Cursor Make(Pointer p)
        {
            if (s_Disc == null)
            {
                s_Disc = RingMesh(0f, 1f, 24);
                s_Ring = RingMesh(0.72f, 1f, 32);
                s_Rod = ProcMesh.Tube("CursorRay", new[] { Vector3.zero, Vector3.forward }, new[] { 1f, 1f }, 6, Color.white, false);
            }
            var c = new Cursor();
            var dot = new GameObject("Dot_" + p.Kind);
            dot.transform.SetParent(transform, false);
            c.DotMat = Mat(new Color(1f, 0.97f, 0.9f, 1f));
            var core = new GameObject("Core");
            core.transform.SetParent(dot.transform, false);
            core.transform.localScale = Vector3.one * 0.0026f;
            core.AddComponent<MeshFilter>().sharedMesh = s_Disc;
            var coreR = core.AddComponent<MeshRenderer>();
            coreR.sharedMaterial = c.DotMat;
            coreR.sortingOrder = 30;
            var ring = new GameObject("Ring");
            ring.transform.SetParent(dot.transform, false);
            ring.transform.localScale = Vector3.one * 0.0062f;
            ring.AddComponent<MeshFilter>().sharedMesh = s_Ring;
            var ringR = ring.AddComponent<MeshRenderer>();
            ringR.sharedMaterial = Mat(new Color(1f, 0.6f, 0.2f, 0.95f));
            ringR.sortingOrder = 29;
            c.Dot = dot.transform;
            var ray = new GameObject("Ray_" + p.Kind);
            ray.transform.SetParent(transform, false);
            ray.AddComponent<MeshFilter>().sharedMesh = s_Rod;
            c.RayMat = Mat(new Color(1f, 0.92f, 0.8f, 0.16f));
            ray.AddComponent<MeshRenderer>().sharedMaterial = c.RayMat;
            c.Ray = ray.transform;
            dot.SetActive(false);
            ray.SetActive(false);
            m_Cursors[p] = c;
            return c;
        }

        static Material Mat(Color c)
        {
            var m = PumpkinAssets.NewMaterial("PumpkinCarving/Unlit", "Cursor");
            m.SetColor("_Color", c);
            // Premultiplied alpha over whatever is behind (the panel, passthrough).
            m.SetFloat("_Src", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_Dst", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcA", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_DstA", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            // Over the panel (which draws at Transparent+100) and its labels.
            m.renderQueue = 3200;
            return m;
        }

        static Mesh RingMesh(float r0, float r1, int n)
        {
            var b = new MeshBuilder();
            for (int i = 0; i <= n; i++)
            {
                float a = i / (float)n * MathUtil.TwoPi;
                var d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                b.AddVertex(d * r0, Vector3.back, Vector2.zero, Color.white);
                b.AddVertex(d * r1, Vector3.back, Vector2.zero, Color.white);
            }
            for (int i = 0; i < n; i++)
            {
                int a = i * 2;
                b.AddTriangle(a, a + 2, a + 1);
                b.AddTriangle(a + 1, a + 2, a + 3);
            }
            return b.ToMesh("CursorRing");
        }

        /// <summary>A menu (panel, buttons, Move, the height arrow) the ray lands on first, if any.</summary>
        static bool MenuHit(Ray ray, out RaycastHit hit)
        {
            hit = default;
            int n = Physics.RaycastNonAlloc(ray, s_Hits, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            float best = float.MaxValue;
            bool menu = false;
            for (int i = 0; i < n; i++)
            {
                var h = s_Hits[i];
                if (h.distance >= best) continue;
                // Anything nearer that isn't a menu (the pumpkin, a tool) hides the dot.
                bool isMenu = h.collider.GetComponentInParent<UIButton3D>() != null || h.collider.GetComponentInParent<HeightHandle>() != null
                              || h.collider.GetComponentInParent<CarvingPanel>() != null;
                best = h.distance;
                hit = h;
                menu = isMenu;
            }
            return menu;
        }

        void LateUpdate()
        {
            if (m_Input == null) return;
            var rack = ToolRack.Instance;
            var ctrl = CarvingController.Instance;
            foreach (var p in m_Input.All)
            {
                if (p.Kind == PointerKind.Mouse && !IncludeMouse) continue;
                if (!m_Cursors.TryGetValue(p, out var c)) c = Make(p);
                bool show = p.Active && (!p.RayFromEyes || (IncludeMouse && p.Kind == PointerKind.Mouse)) && !(rack != null && rack.IsHolding(p)) && !(ctrl != null && ctrl.IsCarving && p.HasTip && p.NearTouch);
                RaycastHit hit = default;
                if (show) show = MenuHit(p.Ray, out hit);
                c.Shown = Mathf.MoveTowards(c.Shown, show ? 1f : 0f, Time.deltaTime * 10f);
                bool visible = c.Shown > 0.01f;
                if (c.Dot.gameObject.activeSelf != visible) c.Dot.gameObject.SetActive(visible);
                bool rayOn = visible && (p.IsController || (IncludeMouse && p.Kind == PointerKind.Mouse));
                if (c.Ray.gameObject.activeSelf != rayOn) c.Ray.gameObject.SetActive(rayOn);
                if (!visible) continue;
                if (show)
                {
                    var dir = p.Ray.direction.normalized;
                    var n = Vector3.Dot(hit.normal, dir) < 0f ? hit.normal : -dir;
                    c.Dot.SetPositionAndRotation(hit.point - dir * 0.003f, Quaternion.LookRotation(-n, Vector3.up));
                    // A little larger when pressed.
                    float s = (p.Select ? 0.8f : 1f) * Mathf.Lerp(0.6f, 1f, c.Shown);
                    float dist = Mathf.Max(hit.distance, 0.2f);
                    c.Dot.localScale = Vector3.one * s * Mathf.Clamp(dist / 0.6f, 0.7f, 1.8f);
                    if (rayOn)
                    {
                        // The faint ray stops short of the dot so the dot reads on its own.
                        float len = Mathf.Max(0f, hit.distance - 0.02f);
                        c.Ray.SetPositionAndRotation(p.Ray.origin, Quaternion.LookRotation(dir, Vector3.up));
                        c.Ray.localScale = new Vector3(0.0007f, 0.0007f, len);
                    }
                }
                c.DotMat.SetColor("_Color", new Color(1f, 0.97f, 0.9f, c.Shown));
            }
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
