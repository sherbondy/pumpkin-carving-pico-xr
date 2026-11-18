using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>
    /// The 1.1 segments of the README film (see Film() and Docs/make-media.sh): the marker and its
    /// regions, the sawing knife, region-bound gouge, an angled drill, the tool tray, the pumpkin
    /// kinds, photo designs, the Library and its display, and the Hollow's patch, hands and spider.
    /// </summary>
    public sealed partial class AutoPilot
    {
        Pumpkin m_FilmPk;
        Vector2 m_FilmCenter;

        Vector2 FilmUV(Vector2 d) => m_FilmPk.Shape.DesignToUV(d, m_FilmCenter);
        Vector3 FilmAt(Vector2 d, float depth) { var uv = FilmUV(d); return m_FilmPk.SurfacePoint(uv) - m_FilmPk.SurfaceNormal(uv) * depth; }
        Vector3 FilmIn(Vector2 d) => -m_FilmPk.SurfaceNormal(FilmUV(d));
        Vector3 FilmUp(Vector2 d) => Vector3.ProjectOnPlane(Vector3.up, m_FilmPk.SurfaceNormal(FilmUV(d))).normalized;

        static List<Vector2> FilmCircle(Vector2 c, float r, int n = 64)
        {
            var pts = new List<Vector2>();
            for (int i = 0; i <= n; i++)
            {
                float a = i / (float)n * MathUtil.TwoPi;
                pts.Add(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
            }
            return pts;
        }

        /// <summary>A scripted fingertip tool along a design path: in from 2 cm out, along, out again.</summary>
        IEnumerator FilmTrace(List<Vector2> path, float seconds, float depth, Func<float, Vector3> extra = null, Func<Vector2, Vector3> axis = null)
        {
            var dir0 = axis != null ? axis(path[0]) : FilmIn(path[0]);
            for (float t = 0f; t < 0.25f; t += Time.deltaTime)
            {
                m_Pointer.Tip = FilmAt(path[0], 0f) + dir0 * Mathf.Lerp(-0.02f, depth, t / 0.25f);
                m_Pointer.TipForward = dir0;
                m_Pointer.TipUp = FilmUp(path[0]);
                yield return null;
            }
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float k = Mathf.Clamp01(t / seconds) * (path.Count - 1);
                int i = Mathf.Min((int)k, path.Count - 2);
                var d = Vector2.Lerp(path[i], path[i + 1], k - i);
                var dir = axis != null ? axis(d) : FilmIn(d);
                m_Pointer.Tip = FilmAt(d, 0f) + dir * depth + (extra != null ? extra(t) : Vector3.zero);
                m_Pointer.TipForward = dir;
                m_Pointer.TipUp = FilmUp(d);
                yield return null;
            }
            var dirN = axis != null ? axis(path[path.Count - 1]) : FilmIn(path[path.Count - 1]);
            for (float t = 0f; t < 0.2f; t += Time.deltaTime)
            {
                m_Pointer.Tip = FilmAt(path[path.Count - 1], 0f) + dirN * Mathf.Lerp(depth, -0.03f, t / 0.2f);
                yield return null;
            }
            m_Pointer.Tip = FilmAt(path[path.Count - 1], -0.08f);
            yield return Wait(0.2f);
        }

        /// <summary>A film still <paramref name="after"/> seconds from now, taken once that frame's hands are queued.</summary>
        void LateStill(string name, float after)
        {
            var stepper = GetComponent<LateStepper>();
            if (stepper == null) stepper = gameObject.AddComponent<LateStepper>();
            StartCoroutine(Later());
            IEnumerator Later()
            {
                yield return Wait(after);
                stepper.Pending = () => Still(name);
            }
        }

        /// <summary>Marker regions, the sawing knife, the gouge kept inside a region, an angled drill, then the tray.</summary>
        IEnumerator FilmTools()
        {
            var bench = m_App.Bench;
            m_FilmPk = bench.Pumpkin;
            m_FilmCenter = m_App.FrontUV();
            m_App.SetFingertipTools(true, false);
            m_App.Panel.ShowTab(CarvingPanel.Tab.Carve);
            m_App.Input.Scripted = m_Pointer;
            m_Pointer.Active = true;
            m_Pointer.HasTip = true;
            m_Pointer.Select = false;
            m_Pointer.Grab = false;
            m_Pointer.Ray = new Ray(m_App.Head.transform.position + Vector3.up * 3f, Vector3.up);

            // The marker: a circle and a wavy blob, each closing into a dotted region.
            Pose(Front(0.5f, 0.12f, -16f));
            Mark("marker", "NEW  ·  Draw it first: closed marker lines become dotted regions");
            Orbit(0.5f, 0.44f, 0.12f, 0.1f, -16f, -4f, 6.0f);
            m_App.Carving.SelectTool(CarveTool.Marker);
            var ringC = new Vector2(-0.045f, 0.02f);
            yield return FilmTrace(FilmCircle(ringC, 0.026f), 1.6f, 0.0006f);
            var blob = new List<Vector2>();
            for (int i = 0; i <= 60; i++)
            {
                float a = i / 60f * MathUtil.TwoPi;
                float r = 0.022f + 0.007f * Mathf.Sin(a * 5f);
                blob.Add(new Vector2(0.048f, 0.0f) + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
            }
            yield return FilmTrace(blob, 1.6f, 0.0006f);
            yield return Wait(1.3f);
            Still("02a_marker_regions");

            // The knife: stabbed in 4 mm off the line at a slant, then sawn round; the line pulls
            // the cut onto it and the disc pops out.
            Mark("saw", "NEW  ·  Stab the knife in and saw along the line");
            MoveTo(Front(0.62f, 0.17f, -30f), 0.8f);
            yield return Wait(0.8f);
            Orbit(0.62f, 0.56f, 0.17f, 0.13f, -30f, -14f, 8.7f);
            m_App.Carving.SelectTool(CarveTool.Knife);
            var slant = (Quaternion.AngleAxis(20f, FilmUp(ringC)) * FilmIn(ringC)).normalized;
            yield return FilmTrace(FilmCircle(ringC, 0.026f + 0.004f, 96), 7.0f, 0.034f,
                t => slant * (Mathf.Sin(t * MathUtil.TwoPi * 3.5f) * 0.007f) + m_FilmPk.transform.right * (Mathf.Sin(t * 2.3f) * 0.003f),
                d => slant);
            m_Pointer.HasTip = false; // the knife off the fingertip for the still
            yield return Wait(1.6f);
            Still("02_knife_pop");
            m_Pointer.HasTip = true;

            // The gouge zig-zags over a box bigger than the blob: only its inside is scooped.
            Mark("gouge", "NEW  ·  The gouge and etcher stay inside your lines");
            MoveTo(Front(0.4f, 0.1f, 16f), 1.0f);
            m_App.Carving.SelectTool(CarveTool.Gouge);
            m_App.Carving.GougeDepth = 0.6f;
            var zig = new List<Vector2>();
            for (int i = 0; i <= 9; i++)
            {
                float y = -0.03f + i * 0.0066f;
                zig.Add(new Vector2(i % 2 == 0 ? 0.015f : 0.082f, y));
                zig.Add(new Vector2(i % 2 == 0 ? 0.082f : 0.015f, y));
            }
            yield return FilmTrace(zig, 5.0f, 0.012f);
            yield return Wait(0.6f);
            Still("03_gouge_region");

            // The drill pushed in at 45°: the tunnel keeps that angle.
            Mark("drill", "NEW  ·  Tools cut at the angle you hold them");
            m_App.Carving.SelectTool(CarveTool.Drill);
            var drillAt = new Vector2(-0.02f, -0.06f);
            var drillAxis = (Quaternion.AngleAxis(45f, FilmUp(drillAt)) * FilmIn(drillAt)).normalized;
            var hole = FilmAt(drillAt, 0f);
            var outward = -FilmIn(drillAt);
            var side = hole + outward * 0.2f + Vector3.Cross(Vector3.up, outward).normalized * 0.14f + Vector3.up * 0.04f;
            MoveTo(new Pose(side, Quaternion.LookRotation(hole - side, Vector3.up)), 1.0f);
            yield return Wait(0.6f);
            yield return FilmTrace(new List<Vector2> { drillAt, drillAt }, 1.8f, 0.04f, null, d => drillAxis);
            yield return Wait(0.7f);
            Still("04_drill_angle");

            // The tray: the knife picked up by its handle, carried to the pumpkin, then let go over
            // the tray, where it snaps back into its slot.
            m_Pointer.HasTip = false;
            m_App.SetFingertipTools(false, false);
            var rack = m_App.Rack;
            FloatingTool knife = null;
            foreach (var t in rack.Tools) if (t.Tool == CarveTool.Knife) knife = t;
            var tray = rack.Tray;
            var mid = Vector3.Lerp(bench.PumpkinCenter, tray.position, 0.5f);
            var view = mid + m_Front * 0.62f + Vector3.up * 0.28f;
            MoveTo(new Pose(view, Quaternion.LookRotation(mid + Vector3.down * 0.03f - view, Vector3.up)), 1.2f);
            yield return Wait(1.4f);
            Mark("rack", "NEW  ·  Tools wait on a tray. Let go over it and they snap back");
            var grabAt = knife.transform.position - knife.transform.forward * (knife.Length - 0.04f);
            m_Pointer.GrabPoint = grabAt;
            m_Pointer.GrabRotation = knife.transform.rotation;
            yield return null;
            m_Pointer.Grab = true;
            yield return null;
            Debug.Log($"[Film] knife picked up: {knife.HeldBy != null}");
            var start = m_Pointer.GrabPoint;
            var startRot = m_Pointer.GrabRotation;
            var lifted = bench.PumpkinCenter + (tray.position - bench.PumpkinCenter) * 0.62f + m_Front * 0.1f + Vector3.up * 0.1f;
            var toPumpkin = bench.PumpkinCenter - lifted;
            toPumpkin.y = 0f;
            var liftRot = Quaternion.LookRotation(toPumpkin.normalized + Vector3.down * 0.25f, Vector3.up);
            for (float t = 0f; t < 1.3f; t += Time.deltaTime)
            {
                float e = MathUtil.EaseInOutCubic(t / 1.3f);
                m_Pointer.GrabPoint = Vector3.Lerp(start, lifted, e) + Vector3.up * Mathf.Sin(e * Mathf.PI) * 0.05f;
                m_Pointer.GrabRotation = Quaternion.Slerp(startRot, liftRot, e);
                yield return null;
            }
            yield return Wait(0.6f);
            Still("05a_tool_held");
            var over = tray.TransformPoint(new Vector3(0.05f, 0.1f, -0.01f));
            start = m_Pointer.GrabPoint;
            var heldRot = m_Pointer.GrabRotation;
            for (float t = 0f; t < 1.1f; t += Time.deltaTime)
            {
                float e = MathUtil.EaseInOutCubic(t / 1.1f);
                m_Pointer.GrabPoint = Vector3.Lerp(start, over, e);
                m_Pointer.GrabRotation = Quaternion.Slerp(heldRot, startRot, e);
                yield return null;
            }
            m_Pointer.Grab = false;
            yield return null;
            Debug.Log($"[Film] knife let go over the tray: docked={knife.Docked}");
            yield return Wait(1.2f);
            Still("05_tray_snap");
            m_Pointer.Active = false;
            m_App.Input.Scripted = null;
        }

        /// <summary>A new pumpkin of each kind from the Library tab, ending on a classic one.</summary>
        IEnumerator FilmKinds()
        {
            m_App.Panel.ShowTab(CarvingPanel.Tab.Library);
            m_App.Bench.SpinTo(0f);
            MoveTo(PanelAndPumpkin(0.66f), 1.3f);
            yield return Wait(1.5f);
            Mark("kinds", "NEW  ·  Seven kinds of pumpkin");
            var buttons = m_App.Panel.KindButtons;
            var kinds = PumpkinVariety.All;
            int classic = Array.IndexOf(kinds, PumpkinKind.Classic);
            for (int n = 1; n <= kinds.Length; n++)
            {
                int i = (classic + n) % kinds.Length;
                yield return Press(buttons[i], 0.3f);
                yield return Wait(kinds[i] == PumpkinKind.Classic ? 0.5f : 0.75f);
                if (kinds[i] == PumpkinKind.Warty) Still("06_kinds_warty");
                if (kinds[i] == PumpkinKind.Ghost) Still("06_kinds_ghost");
            }
            ReleasePointer();
            yield return Wait(0.8f);
        }

        /// <summary>A photo from the gallery (the test picture in the Editor), its designs, then the Glow one carved.</summary>
        IEnumerator FilmPhoto()
        {
            m_App.Panel.ShowTab(CarvingPanel.Tab.Stencils);
            MoveTo(PanelView(0.42f), 1.2f);
            yield return Wait(1.4f);
            Mark("photo", "NEW  ·  Put a photo on it, or carve a design made from it");
            yield return Press(m_App.Panel.PastePhotoButton, 0.6f);
            ReleasePointer();
            float guard = 0f;
            while (!m_App.Panel.PhotoStripOpen && guard < 10f) { guard += Time.deltaTime; yield return null; }
            yield return Wait(1.0f);
            Still("07_photo_strip");
            yield return Press(m_App.Panel.PhotoCards[1], 0.7f);
            ReleasePointer();
            MoveTo(Front(0.55f, 0.15f, -8f), 1.3f);
            yield return Wait(1.6f);
            Still("07b_photo_print");
            Orbit(0.55f, 0.6f, 0.15f, 0.18f, -8f, 12f, 7f);
            m_App.AutoCarveCurrent();
            yield return Wait(3.5f);
            m_App.Auto.Skip();
            guard = 0f;
            while (m_App.Auto.Running && guard < 15f) { guard += Time.deltaTime; yield return null; }
            yield return Wait(2.0f);
            Still("07c_photo_carved");
        }

        /// <summary>Save the lit pumpkin, show two saved ones beside the station, then a wide look.</summary>
        IEnumerator FilmLibrary()
        {
            m_App.Panel.ShowTab(CarvingPanel.Tab.Library);
            MoveTo(PanelView(0.42f), 1.2f);
            yield return Wait(1.4f);
            Mark("library", "NEW  ·  Save pumpkins to your Library and show them off");
            yield return Press(m_App.Panel.SaveButton, 0.6f);
            yield return Wait(0.9f);
            var shows = m_App.Panel.ShowButtons;
            for (int i = 0; i < Mathf.Min(3, shows.Count); i++)
            {
                if (!shows[i].gameObject.activeInHierarchy) continue;
                yield return Press(shows[i], 0.45f);
                yield return Wait(0.35f);
            }
            ReleasePointer();
            yield return Wait(0.6f);
            Still("08_library_tab");
            MoveTo(Front(1.15f, 0.42f, 24f), 2.0f);
            yield return Wait(2.6f);
            Still("09_display_shelf");
        }

        /// <summary>In the Hollow: your pumpkins in the patch, your glowing hands, the spider on the lamppost.</summary>
        IEnumerator FilmHollowNew()
        {
            var c = m_App.Bench.PumpkinCenter;
            // The patch behind the station, where your saved pumpkins stand lit.
            var p0 = c + Vector3.up * 0.9f + m_Front * 0.3f;
            Pose(new Pose(p0, Quaternion.LookRotation(m_Front + Vector3.down * 0.25f)));
            Mark("patch", "NEW  ·  Your saved pumpkins glow in the Spooky Hollow patch");
            var p1 = c + Vector3.up * 0.8f + m_Front * 0.55f + Vector3.Cross(Vector3.up, m_Front) * 0.25f;
            MoveTo(new Pose(p1, Quaternion.LookRotation(m_Front + Vector3.down * 0.32f)), 4.0f);
            yield return Wait(2.6f);
            Still("10b_hollow_patch");
            yield return Wait(1.6f);

            // Your hands, reaching for the pumpkin.
            Pose(Front(0.62f, 0.3f));
            Mark("hands", "NEW  ·  Your hands stay in sight: real in your room, glowing here");
            HandVisuals.UseTestPoses = true;
            LateStill("10c_hands", 2.2f);
            yield return HoldHands(2.4f, false, 0.0f, true);
            yield return HoldHands(2.0f, false, 0.04f, true);
            HandVisuals.UseTestPoses = false;

            // The spider, hanging from the lantern post's arm.
            var hollow = FindFirstObjectByType<SpookyHollow>();
            if (hollow != null)
            {
                var a = hollow.SpiderAnchor;
                var look = a + Vector3.down * 0.42f;
                var to = look - c;
                to.y = 0f;
                var eye = look - to.normalized * 1.45f - Vector3.up * 0.1f;
                if (m_Recorder != null) m_Recorder.FieldOfView = 44f;
                Pose(new Pose(eye, Quaternion.LookRotation(look - eye)));
                Mark("spider", "NEW  ·  A spider dangles from the lamppost. Turn Spiders off on the World tab");
                Glide(new Pose(eye + to.normalized * 0.3f, Quaternion.LookRotation(look - eye)), 40f, 3.4f);
                yield return Wait(2.2f);
                Still("10d_spider");
                yield return Wait(1.4f);
                if (m_Recorder != null) m_Recorder.FieldOfView = 50f;
            }
        }
    }
}
