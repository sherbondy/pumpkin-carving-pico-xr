using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PumpkinCarving
{
    public enum WorldMode { Passthrough, Immersive }

    /// <summary>
    /// Orchestrates the look of the world:
    ///  - Passthrough (your room) by day, or relit for Halloween night: the camera feed is dimmed
    ///    and desaturated (PICO VST effect), a cool moonlight overlay is composited through the eye
    ///    buffer's alpha, and candle light / the jack-o'-lantern projection land on real surfaces.
    ///  - Immersive "Spooky Hollow": revealed in an expanding ember ring that starts at the pumpkin.
    /// </summary>
    public sealed class EnvironmentDirector : MonoBehaviour
    {
        public static EnvironmentDirector Instance { get; private set; }

        public WorldMode Mode { get; private set; } = WorldMode.Passthrough;
        public bool Night { get; private set; }
        public bool Decorations { get; private set; } = true;
        /// <summary>The dangling spider (some people would rather not).</summary>
        public bool Spiders { get; private set; } = true;
        public bool Transitioning { get; private set; }
        public event Action Changed;

        IXRPlatform m_Platform;
        Camera m_Camera;
        LightingRig m_Rig;
        SpookyHollow m_Hollow;
        HalloweenDecor m_Decor;
        Workbench m_Bench;
        UniversalRenderPipelineAsset m_Urp;
        float m_Overlay;              // 0..1 night overlay strength (passthrough)
        float m_OverlayTarget;
        static readonly int k_Overlay = Shader.PropertyToID("_PC_PassthroughOverlay");

        // Moonlight overlay composited over passthrough (premultiplied): dims and cools the room.
        static readonly Color k_NightTint = new Color(0.012f, 0.022f, 0.075f);
        const float k_NightAlpha = 0.82f;

        public void Init(IXRPlatform platform, Camera cam, LightingRig rig, Workbench bench)
        {
            Instance = this;
            m_Platform = platform;
            m_Camera = cam;
            m_Rig = rig;
            m_Bench = bench;
            m_Urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            m_Decor = HalloweenDecor.Build(transform);
            m_Decor.SetCenter(bench.transform);
            Spiders = PlayerPrefs.GetInt(k_SpiderPref, 1) == 1;
            m_Decor.SpidersOn = Spiders;
            // Spooks don't wait for nightfall.
            m_Decor.Show(Decorations);
            m_Rig.JackFocus = bench.transform;
            ApplyImmediate();
        }

        void ApplyImmediate()
        {
            m_Platform.SetPassthrough(true);
            m_Platform.SetFoveation(false);
            m_Rig.SetMood(LightingMood.Room, 0f);
            m_Rig.RevealRadius = -1f;
            SetShadowDistance(3.5f);
            UpdateCameraClear();
        }

        void SetShadowDistance(float d)
        {
            // Runtime-only: in the editor this would dirty the project's URP asset.
            if (m_Urp != null && !Application.isEditor) m_Urp.shadowDistance = d;
        }

        const float k_SupportRevealRadius = 2.5f;

        public void SetNight(bool night, float duration = 2.5f)
        {
            if (Night == night) return;
            Night = night;
            if (Mode == WorldMode.Passthrough)
            {
                m_Rig.SetMood(night ? LightingMood.RoomNight : LightingMood.Room, duration);
                m_OverlayTarget = night ? 1f : 0f;
                // Toggling again mid-fade reverses from the current level instead of fighting it.
                if (m_NightFade != null) StopCoroutine(m_NightFade);
                m_NightFade = StartCoroutine(FadePassthroughNight(night, duration));
            }
            else
            {
                var mood = LightingMood.Hollow;
                if (!night)
                {
                    // "Twilight" in the hollow: a little brighter and warmer.
                    mood.exposure = 1.35f;
                    mood.sky = new Color(0.18f, 0.16f, 0.28f);
                    mood.equator = new Color(0.14f, 0.10f, 0.16f);
                    mood.sunIntensity = 0.8f;
                }
                m_Rig.SetMood(mood, duration);
            }
            Ambience();
            if (night) AudioDirector.Instance?.PlayUI(Sfx.Whoosh, 0.7f, 0.35f);
            Changed?.Invoke();
        }

        public void SetDecorations(bool on)
        {
            Decorations = on;
            m_Decor.Show(on);
            Changed?.Invoke();
        }

        public void SetSpiders(bool on)
        {
            Spiders = on;
            PlayerPrefs.SetInt(k_SpiderPref, on ? 1 : 0);
            PlayerPrefs.Save();
            m_Decor.SpidersOn = on;
            Changed?.Invoke();
        }

        const string k_SpiderPref = "PumpkinCarving.Spiders";

        Coroutine m_NightFade;
        float m_PassthroughNight;

        IEnumerator FadePassthroughNight(bool night, float duration)
        {
            float start = m_PassthroughNight, end = night ? 1f : 0f;
            for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.01f, duration))
            {
                SetPassthroughNight(Mathf.Lerp(start, end, MathUtil.EaseInOutCubic(t)));
                yield return null;
            }
            SetPassthroughNight(end);
            m_NightFade = null;
        }

        void SetPassthroughNight(float v)
        {
            m_PassthroughNight = v;
            m_Platform.SetPassthroughNight(v);
        }

        public void SetMode(WorldMode mode)
        {
            if (Mode == mode || Transitioning) return;
            StartCoroutine(mode == WorldMode.Immersive ? EnterImmersive() : ExitImmersive());
        }

        /// <summary>Your saved pumpkins changed (saved, removed, restored): the patch follows straight away.</summary>
        public void RefreshHollowLibrary()
        {
            if (m_Hollow == null || Mode != WorldMode.Immersive) return;
            m_Hollow.ApplyLibrary(PumpkinLibrary.Instance, PumpkinApp.Instance != null ? PumpkinApp.Instance.CurrentEntryId : null);
        }

        IEnumerator EnterImmersive()
        {
            Transitioning = true;
            if (m_Hollow == null)
            {
                m_Hollow = SpookyHollow.Build(transform, m_Bench.transform.position);
                yield return null;
            }
            m_Hollow.gameObject.SetActive(true);
            // Your saved pumpkins glow in the patch.
            m_Hollow.ApplyLibrary(PumpkinLibrary.Instance, PumpkinApp.Instance != null ? PumpkinApp.Instance.CurrentEntryId : null);
            m_Decor.InHollow = m_Hollow;
            m_Hollow.transform.position = new Vector3(0f, 0f, 0f);
            Mode = WorldMode.Immersive;
            var center = m_Bench.PumpkinCenter;
            m_Rig.RevealCenter = center;
            m_Rig.RevealRadius = 0f;
            m_Rig.SetMood(LightingMood.Hollow, 2.4f);
            Night = true;
            SetShadowDistance(12f);
            m_Platform.SetFoveation(true);
            m_Bench.SetShadowCatcher(false);
            SurfaceManager.Instance?.SetReceiversVisible(false);
            m_Decor.Show(Decorations);
            AudioDirector.Instance?.Play(Sfx.Whoosh, center, 0.8f);
            AudioDirector.Instance?.Play(Sfx.Sparkle, center, 0.8f);
            Changed?.Invoke();

            const float duration = 3.2f;
            for (float t = 0f; t < 1f; t += Time.deltaTime / duration)
            {
                // Ease-in so the ember ring starts slow near the pumpkin and then races outwards.
                m_Rig.RevealRadius = Mathf.Lerp(0f, 140f, t * t * t);
                // The stump replaces the real table only once the ember ring has swept past it.
                if (m_Rig.RevealRadius > k_SupportRevealRadius) m_Bench.SetVirtualSupport(true);
                SetPassthroughNight(Mathf.Clamp01(t * 3f));
                yield return null;
            }
            m_Rig.RevealRadius = -1f;
            m_Bench.SetVirtualSupport(true);
            m_Platform.SetPassthrough(false);
            Ambience();
            Transitioning = false;
            Changed?.Invoke();
        }

        IEnumerator ExitImmersive()
        {
            Transitioning = true;
            m_Platform.SetPassthrough(true);
            var center = m_Bench.PumpkinCenter;
            m_Rig.RevealCenter = center;
            AudioDirector.Instance?.Play(Sfx.Whoosh, center, 1.1f);
            const float duration = 2.4f;
            for (float t = 0f; t < 1f; t += Time.deltaTime / duration)
            {
                float e = 1f - t;
                m_Rig.RevealRadius = Mathf.Lerp(0f, 140f, e * e * e);
                if (m_Rig.RevealRadius < k_SupportRevealRadius) m_Bench.SetVirtualSupport(false);
                yield return null;
            }
            m_Rig.RevealRadius = -1f;
            m_Hollow.gameObject.SetActive(false);
            Mode = WorldMode.Passthrough;
            SetShadowDistance(3.5f);
            m_Platform.SetFoveation(false);
            m_Bench.SetShadowCatcher(true);
            m_Bench.SetVirtualSupport(false);
            SurfaceManager.Instance?.SetReceiversVisible(true);
            // Return to the room in whatever day/night state was chosen.
            m_Rig.SetMood(Night ? LightingMood.RoomNight : LightingMood.Room, 1.2f);
            m_OverlayTarget = Night ? 1f : 0f;
            SetPassthroughNight(Night ? 1f : 0f);
            m_Decor.InHollow = null;
            Ambience();
            Transitioning = false;
            Changed?.Invoke();
        }

        void Ambience()
        {
            var audio = AudioDirector.Instance;
            if (audio == null) return;
            bool spooky = Mode == WorldMode.Immersive || Night;
            audio.SetLoop(Loop.Wind, spooky ? 0.22f : 0f, null, 1f, false);
            audio.SetLoop(Loop.Crickets, spooky ? 0.18f : 0.0f, null, 1f, false);
            audio.SetLoop(Loop.Music, spooky ? audio.MusicVolume : audio.MusicVolume * 0.55f, null, 1f, false);
        }

        public void StartAmbience() => Ambience();

        void UpdateCameraClear()
        {
            if (m_Camera == null) return;
            bool immersiveOpaque = Mode == WorldMode.Immersive && !Transitioning;
            m_Overlay = Mathf.MoveTowards(m_Overlay, m_OverlayTarget, Time.deltaTime / 2.5f);
            float a = (Mode == WorldMode.Passthrough || Transitioning) ? m_Overlay * k_NightAlpha : 0f;
            var tint = k_NightTint * a / Mathf.Max(k_NightAlpha, 1e-3f);
            // Premultiplied clear: final = rgb + (1 - a) * passthrough.
            m_Camera.backgroundColor = immersiveOpaque ? new Color(0.01f, 0.01f, 0.02f, 1f) : new Color(tint.r, tint.g, tint.b, a);
            Shader.SetGlobalVector(k_Overlay, new Vector4(tint.r, tint.g, tint.b, a));
        }

        void LateUpdate() => UpdateCameraClear();

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
