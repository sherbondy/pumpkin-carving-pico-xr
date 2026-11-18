using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace PumpkinCarving
{
    public sealed partial class AutoPilot
    {
        /// <summary>
        /// Pumpkin kinds and the library (Editor): each variety, two carved pumpkins saved (one lit),
        /// both displayed beside the station, the first loaded back (its lid re-seated), the Library
        /// tab, and Spooky Hollow's patch showing them as lanterns.
        /// </summary>
        IEnumerator LibraryCheck()
        {
            var lib = m_App.Library;
            if (Application.isEditor)
                foreach (var e in new List<LibraryEntry>(lib.Entries)) lib.Delete(e);

            // Every kind of pumpkin.
            foreach (var kind in PumpkinVariety.All)
            {
                m_App.NewPumpkin(kind);
                yield return Wait(0.8f);
                Pose(Front(0.62f, 0.16f));
                yield return Wait(0.2f);
                yield return Shot("lib_kind_" + kind);
            }

            // A warty pumpkin, auto-carved and lit, saved.
            m_App.NewPumpkin(PumpkinKind.Warty);
            yield return Wait(0.8f);
            m_App.TransferStencil(StencilLibrary.Get("classic"));
            yield return Wait(0.3f);
            m_App.AutoCarveCurrent();
            while (m_App.Auto.Running) { m_App.Auto.Skip(); yield return null; }
            yield return Wait(1.0f);
            m_App.ToggleCandle();
            yield return Wait(6.5f);
            m_App.SaveCurrent(true);
            yield return Wait(1.5f);
            string first = m_App.CurrentEntryId;
            // A ghost pumpkin with a different face, saved (the switch saves it).
            m_App.NewPumpkin(PumpkinKind.Ghost);
            yield return Wait(0.8f);
            m_App.TransferStencil(StencilLibrary.Get("skull"));
            yield return Wait(0.3f);
            m_App.AutoCarveCurrent();
            while (m_App.Auto.Running) { m_App.Auto.Skip(); yield return null; }
            yield return Wait(1.0f);
            m_App.NewPumpkin(PumpkinKind.Blue);
            yield return Wait(2.0f);
            Debug.Log($"[Library] entries={lib.Entries.Count}");
            foreach (var e in lib.Entries) lib.SetDisplayed(e, true);
            yield return Wait(1.0f);
            Pose(Wide());
            yield return Wait(0.6f);
            yield return Shot("lib_displayed");

            // Load the first back: carving, lid and candle as they were.
            m_App.LoadPumpkin(lib.Find(first));
            yield return Wait(2.5f);
            Pose(Front(0.6f, 0.25f));
            yield return Wait(0.3f);
            yield return Shot("lib_loaded");
            m_App.Panel.ShowTab(CarvingPanel.Tab.Library);
            yield return Wait(0.6f);
            var panel = m_App.Panel.transform;
            ShotPose("lib_tab", panel.position - panel.forward * 0.42f, panel.position, 50f);
            yield return Wait(0.3f);
            yield return Shot("lib_tab");

            // The Hollow's patch.
            m_App.NewPumpkin(PumpkinKind.Classic);
            yield return Wait(1.0f);
            m_App.Environment.SetMode(WorldMode.Immersive);
            while (m_App.Environment.Transitioning) yield return null;
            yield return Wait(1.0f);
            var c = m_App.Bench.PumpkinCenter;
            Pose(new Pose(c + new Vector3(0f, 0.9f, 0f) - m_Front * 0.3f, Quaternion.LookRotation(-m_Front + Vector3.down * 0.25f)));
            yield return Wait(0.5f);
            yield return Shot("lib_hollow_patch");
            Pose(new Pose(c + new Vector3(0f, 0.9f, 0f) + m_Front * 0.3f, Quaternion.LookRotation(m_Front + Vector3.down * 0.25f)));
            yield return Wait(0.5f);
            yield return Shot("lib_hollow_patch_back");
        }
    }
}
