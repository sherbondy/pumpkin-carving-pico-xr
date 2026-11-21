using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>
    /// The small up/down arrow just above Move: drag it up or down to raise or lower the carving
    /// platform (so you needn't bend over a low table), without moving it sideways. Pinch or
    /// trigger and drag (a ray, or gaze + pinch with the hand doing the moving), or take hold of it
    /// directly. On a table it lifts the turntable onto a riser; on the floor it changes the stump.
    /// </summary>
    public sealed class HeightHandle : MonoBehaviour, IPointerTarget
    {
        public const float Width = 0.026f, Tall = 0.034f;
        public int Priority => 10;
        public UISurface Surface { get; private set; }
        public bool Dragging => m_Drag != null;

        Workbench m_Bench;
        Pointer m_Drag;
        bool m_Direct;
        float m_StartPedestal, m_StartY, m_LastTick;
        Vector3 m_PlanePoint, m_PlaneNormal;
        float m_Hover;
        readonly System.Collections.Generic.HashSet<Pointer> m_Hovering = new System.Collections.Generic.HashSet<Pointer>();

        public static HeightHandle Create(Transform parent, Workbench bench)
        {
            var go = new GameObject("HeightHandle");
            go.transform.SetParent(parent, false);
            var h = go.AddComponent<HeightHandle>();
            h.m_Bench = bench;
            h.Surface = UISurface.Create(go.transform, "Surface", new Vector2(Width, Tall), Width * 0.45f, 1);
            h.Surface.Pad = 0.008f;
            h.Surface.Top = UITheme.ActiveTop;
            h.Surface.Bottom = UITheme.ActiveBottom;
            h.Surface.Icon = IconFactory.Get("updown");
            h.Surface.IconColor = UITheme.TextDark;
            h.Surface.IconRect = new Rect(0.12f, 0.12f, 0.76f, 0.76f);
            h.Surface.Apply();
            var col = go.AddComponent<BoxCollider>();
            col.size = new Vector3(Width + 0.01f, Tall + 0.01f, 0.02f);
            col.center = new Vector3(0f, 0f, 0.004f);
            return h;
        }

        /// <summary>How high the platform may go, for where it stands (a table, or the floor).</summary>
        void Range(out float min, out float max)
        {
            bool floor = m_Bench.transform.position.y < 0.3f;
            min = floor ? 0.3f : 0f;
            max = floor ? 1.25f : 0.45f;
        }

        float PointerY(Pointer p)
        {
            if (m_Direct) return p.GrabPoint.y;
            if (p.DragFromHand) return p.DragAnchor.y;
            // Where the ray crosses the upright plane the handle started in, facing you.
            var plane = new Plane(m_PlaneNormal, m_PlanePoint);
            return plane.Raycast(p.Ray, out float t) ? p.Ray.GetPoint(t).y : m_StartY;
        }

        void Begin(Pointer p, bool direct)
        {
            m_Drag = p;
            m_Direct = direct;
            m_StartPedestal = m_Bench.PedestalHeight;
            var head = InputHub.Instance != null && InputHub.Instance.Head != null ? InputHub.Instance.Head.transform.position : transform.position - transform.forward;
            var n = head - transform.position;
            n.y = 0f;
            m_PlaneNormal = n.sqrMagnitude > 1e-4f ? n.normalized : -transform.forward;
            m_PlanePoint = transform.position;
            m_StartY = PointerY(p);
            m_LastTick = m_StartPedestal;
            AudioDirector.Instance?.Play(Sfx.Snap, transform.position, 1.2f, 0.35f);
            InputHub.Instance?.Platform?.Haptic(p.IsRight, 0.3f, 0.03f);
        }

        void Drag(Pointer p)
        {
            Range(out float min, out float max);
            float h = Mathf.Clamp(m_StartPedestal + (PointerY(p) - m_StartY), min, max);
            if (Mathf.Abs(h - m_Bench.PedestalHeight) > 0.0005f) m_Bench.SetPedestal(h, m_Bench.OnRealSurface);
            // A tick every couple of centimetres.
            if (Mathf.Abs(h - m_LastTick) > 0.02f)
            {
                m_LastTick = h;
                AudioDirector.Instance?.Play(Sfx.Snap, transform.position, 1.5f + h * 0.4f, 0.15f);
                InputHub.Instance?.Platform?.Haptic(p.IsRight, 0.15f, 0.01f);
            }
        }

        void End()
        {
            if (m_Drag == null) return;
            m_Drag = null;
            AudioDirector.Instance?.Play(Sfx.Thunk, transform.position, 1.3f, 0.3f);
        }

        void Update()
        {
            var hub = InputHub.Instance;
            // Taken hold of directly (a pinch or grip right on it).
            if (m_Drag == null && hub != null)
            {
                foreach (var p in hub.All)
                {
                    if (!p.Active || !p.GrabDown) continue;
                    if (ToolRack.Instance != null && ToolRack.Instance.IsHolding(p)) continue;
                    var local = transform.InverseTransformPoint(p.GrabPoint);
                    if (Mathf.Abs(local.x) < Width && Mathf.Abs(local.y) < Tall && Mathf.Abs(local.z) < 0.035f) { Begin(p, true); break; }
                }
            }
            if (m_Drag != null && m_Direct)
            {
                if (!m_Drag.Active || !m_Drag.Grab) End();
                else Drag(m_Drag);
            }
            // Editor: the arrow keys too, while pointing at it.
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && m_Hovering.Count > 0)
            {
                float dir = (kb.upArrowKey.isPressed ? 1f : 0f) - (kb.downArrowKey.isPressed ? 1f : 0f);
                if (dir != 0f)
                {
                    Range(out float min, out float max);
                    m_Bench.SetPedestal(Mathf.Clamp(m_Bench.PedestalHeight + dir * 0.25f * Time.deltaTime, min, max), m_Bench.OnRealSurface);
                }
            }
            float target = m_Drag != null ? 1.2f : m_Hovering.Count > 0 ? 1f : 0f;
            m_Hover = Mathf.MoveTowards(m_Hover, target, Time.deltaTime * 8f);
            Surface.Glow = new Color(1f, 0.6f, 0.2f, Mathf.Max(0.25f, m_Hover * 0.9f));
            float s = 1f + m_Hover * 0.06f;
            transform.localScale = new Vector3(s, s, 1f);
            Surface.Apply();
        }

        void OnDisable()
        {
            m_Drag = null;
            m_Hovering.Clear();
        }

        public void OnHover(Pointer p, in RaycastHit hit)
        {
            if (m_Hovering.Add(p)) AudioDirector.Instance?.Play(Sfx.Hover, transform.position, 1.1f, 0.25f);
        }

        public void OnHoverExit(Pointer p) => m_Hovering.Remove(p);
        public void OnSelect(Pointer p, in RaycastHit hit) { if (m_Drag == null) Begin(p, false); }
        public void OnDrag(Pointer p) { if (p == m_Drag && !m_Direct) Drag(p); }
        public void OnRelease(Pointer p) { if (p == m_Drag && !m_Direct) End(); }
    }
}
