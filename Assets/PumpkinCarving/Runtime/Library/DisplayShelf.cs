using System.Collections.Generic;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>
    /// Shows the saved pumpkins you've picked to display, around the carving station on the same
    /// surface (behind it and to either side), carved side towards you and lit if they were. In
    /// Spooky Hollow they join the pumpkin patch instead.
    /// </summary>
    public sealed class DisplayShelf : MonoBehaviour
    {
        public const int MaxShown = 3;

        sealed class Shown
        {
            public string Id;
            public Pumpkin Pumpkin;
            public float FrontU;
        }

        readonly List<Shown> m_Shown = new List<Shown>();
        PumpkinApp m_App;

        public static DisplayShelf Create(PumpkinApp app)
        {
            var go = new GameObject("DisplayShelf");
            go.transform.SetParent(app.transform, false);
            var s = go.AddComponent<DisplayShelf>();
            s.m_App = app;
            return s;
        }

        /// <summary>Rebuilds the displayed pumpkins from the library (call after it changes).</summary>
        public void Refresh()
        {
            var lib = PumpkinLibrary.Instance;
            var want = new List<LibraryEntry>();
            if (lib != null)
                foreach (var e in lib.Entries)
                    if (e.Displayed && want.Count < MaxShown && e.Id != m_App.CurrentEntryId) want.Add(e);
            // Drop the ones no longer wanted.
            for (int i = m_Shown.Count - 1; i >= 0; i--)
            {
                if (want.Exists(e => e.Id == m_Shown[i].Id)) continue;
                if (m_Shown[i].Pumpkin != null) Destroy(m_Shown[i].Pumpkin.gameObject);
                m_Shown.RemoveAt(i);
            }
            foreach (var e in want)
            {
                var existing = m_Shown.Find(s => s.Id == e.Id);
                if (existing != null && existing.Pumpkin != null) { Light(existing.Pumpkin, e); continue; }
                var pk = Build(e, transform, 1);
                if (pk == null) continue;
                m_Shown.Add(new Shown { Id = e.Id, Pumpkin = pk, FrontU = e.FrontU });
            }
        }

        /// <summary>A saved pumpkin as a decorative (non-carvable) one.</summary>
        public static Pumpkin Build(LibraryEntry e, Transform parent, int detail)
        {
            var lib = PumpkinLibrary.Instance;
            var summary = lib != null ? lib.Summary(e) : null;
            if (summary == null) return null;
            var pk = Pumpkin.Create("Display_" + e.Id, PumpkinVariety.Params(e.PumpkinKind, e.Seed), false, detail, parent);
            PumpkinVariety.Apply(pk, e.PumpkinKind);
            pk.StaticMask = summary;
            Light(pk, e);
            return pk;
        }

        static void Light(Pumpkin pk, LibraryEntry e)
        {
            pk.Candle.SetStyle((FlameStyle)e.Flame);
            pk.Candle.SetLit(e.Lit, true);
            pk.Candle.gameObject.SetActive(e.Lit);
        }

        /// <summary>Turns a pumpkin about its stem so shell u = <paramref name="frontU"/> faces <paramref name="towards"/>.</summary>
        public static Quaternion Facing(float frontU, Vector3 towards)
        {
            float phi = frontU * MathUtil.TwoPi;
            var local = new Vector3(Mathf.Cos(phi), 0f, Mathf.Sin(phi));
            towards.y = 0f;
            if (towards.sqrMagnitude < 1e-6f) return Quaternion.identity;
            return Quaternion.FromToRotation(local, towards.normalized);
        }

        void LateUpdate()
        {
            if (m_App.Bench == null || m_App.Environment == null) return;
            bool show = m_App.Environment.Mode == WorldMode.Passthrough && !m_App.Environment.Transitioning && !(m_App.Placement != null && m_App.Placement.Active);
            var bench = m_App.Bench.transform;
            var head = m_App.Head.transform.position;
            for (int i = 0; i < m_Shown.Count; i++)
            {
                var pk = m_Shown[i].Pumpkin;
                if (pk == null) continue;
                if (pk.gameObject.activeSelf != show) pk.gameObject.SetActive(show);
                if (!show) continue;
                // Behind the station: left, right, then further back, on the station's surface.
                var to = head - bench.position;
                to.y = 0f;
                to = to.sqrMagnitude > 1e-4f ? to.normalized : -bench.forward;
                var right = Vector3.Cross(Vector3.up, -to);
                // On the left and behind: the panel and the tool tray have the right-hand side.
                Vector3 off = i == 0 ? -right * 0.36f - to * 0.06f : i == 1 ? -right * 0.3f - to * 0.42f : -to * 0.6f;
                var pos = bench.position + off;
                pos.y = bench.position.y + pk.BottomOffset * pk.transform.lossyScale.y;
                var rot = Facing(m_Shown[i].FrontU, head - pos);
                float k = MathUtil.Damp(4f, Time.deltaTime);
                pk.transform.SetPositionAndRotation(Vector3.Lerp(pk.transform.position == Vector3.zero ? pos : pk.transform.position, pos, k), Quaternion.Slerp(pk.transform.rotation, rot, k));
            }
        }
    }
}
