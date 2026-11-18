using System.Collections;
using UnityEngine;

namespace PumpkinCarving
{
    public sealed partial class AutoPilot
    {
        /// <summary>
        /// Photo designs (Editor: the generated test picture): the Stencils tab's photo strip, the
        /// photo printed on the skin, then the Glow, Silhouette and Outline designs carved (and lit).
        /// </summary>
        IEnumerator PhotoCheck()
        {
            var panel = m_App.Panel;
            panel.ShowTab(CarvingPanel.Tab.Stencils);
            yield return Wait(0.5f);
            var photoButton = panel.transform.Find("Page_Stencils/Button_PastePhoto")?.GetComponent<UIButton3D>();
            photoButton?.SimulateClick();
            // On a headset someone picks the photo in the system picker, so allow time for that.
            float t = 0f, limit = m_App.Platform.IsDevice ? 90f : 10f;
            while (!panel.PhotoStripOpen && t < limit) { t += Time.unscaledDeltaTime; yield return null; }
            Debug.Log($"[PhotoCheck] strip open={panel.PhotoStripOpen} after {t:F1}s designs={panel.PhotoCards.Count}");
            yield return Wait(0.6f);
            var pt = panel.transform;
            ShotPose("photo_strip", pt.position - pt.forward * 0.42f, pt.position, 50f);
            yield return Wait(0.3f);
            yield return Shot("photo_strip");
            Pose(Front(0.55f, 0.15f));
            yield return Wait(0.4f);
            yield return Shot("photo_printed");

            string[] designs = { "Glow", "Silhouette", "Outline" };
            for (int i = 0; i < designs.Length; i++)
            {
                if (i > 0) { m_App.NewPumpkin(PumpkinKind.Classic); yield return Wait(1f); }
                panel.PhotoCards[i + 1].SimulateClick();
                yield return Wait(0.5f);
                Pose(Front(0.55f, 0.15f));
                yield return Wait(0.3f);
                yield return Shot($"photo_{designs[i]}_print");
                m_App.AutoCarveCurrent();
                while (m_App.Auto.Running) yield return null;
                yield return Wait(1.5f);
                yield return Shot($"photo_{designs[i]}_carved");
                if (i == 0)
                {
                    m_App.ToggleCandle();
                    yield return Wait(6.5f);
                    Pose(Front(0.55f, 0.15f));
                    yield return Wait(0.3f);
                    yield return Shot("photo_Glow_lit");
                    m_App.ToggleCandle();
                    m_App.ToggleNight();
                    yield return Wait(2.5f);
                }
            }
        }
    }
}
