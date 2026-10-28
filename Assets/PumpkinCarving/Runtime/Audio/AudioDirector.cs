using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace PumpkinCarving
{
    public enum Sfx
    {
        Click, Hover, Pop, Drill, Stamp, Thunk, Ignite, Whoosh, Sparkle, Chime, Flap, Owl, Undo, Snap, BlowOut, Shutter,
    }

    public enum Loop { Knife, Gouge, Etch, Wind, Crickets, Crackle, Music }

    /// <summary>
    /// All audio is synthesised at startup (no audio assets): UI clicks, carving loops whose pitch
    /// follows the tool speed, pops, a match strike, and a night ambience with a music-box waltz.
    /// </summary>
    public sealed class AudioDirector : MonoBehaviour
    {
        public static AudioDirector Instance { get; private set; }

        readonly Dictionary<Sfx, AudioClip> m_Sfx = new Dictionary<Sfx, AudioClip>();
        readonly Dictionary<Loop, AudioClip> m_Loops = new Dictionary<Loop, AudioClip>();
        readonly Dictionary<Loop, AudioSource> m_LoopSources = new Dictionary<Loop, AudioSource>();
        readonly Dictionary<Loop, float> m_LoopTargets = new Dictionary<Loop, float>();
        readonly List<AudioSource> m_Pool = new List<AudioSource>();
        int m_Next;
        public bool Ready { get; private set; }
        public float MusicVolume { get; set; } = 0.32f;

        const string k_MusicPref = "PumpkinCarving.Music", k_SfxPref = "PumpkinCarving.Sounds";

        /// <summary>The music box waltz (remembered).</summary>
        public bool MusicOn
        {
            get => PlayerPrefs.GetInt(k_MusicPref, 1) == 1;
            set { PlayerPrefs.SetInt(k_MusicPref, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>
        /// Everything that isn't music: carving, clicks, pops, and the hollow's wind and crickets
        /// (remembered).
        /// </summary>
        public bool SoundsOn
        {
            get => m_SoundsOn;
            set
            {
                m_SoundsOn = value;
                PlayerPrefs.SetInt(k_SfxPref, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }
        bool m_SoundsOn = true;

        void Awake()
        {
            Instance = this;
            m_SoundsOn = PlayerPrefs.GetInt(k_SfxPref, 1) == 1;
            for (int i = 0; i < 10; i++)
            {
                var go = new GameObject("Sfx" + i);
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 1f;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.minDistance = 0.4f;
                src.maxDistance = 12f;
                src.dopplerLevel = 0f;
                m_Pool.Add(src);
            }
            StartCoroutine(Generate());
        }

        IEnumerator Generate()
        {
            var syn = new Synth(1031);
            m_Sfx[Sfx.Click] = Click(syn); yield return null;
            m_Sfx[Sfx.Hover] = Hover(); yield return null;
            m_Sfx[Sfx.Pop] = Pop(syn); yield return null;
            m_Sfx[Sfx.Drill] = Drill(syn); yield return null;
            m_Sfx[Sfx.Stamp] = StampSound(syn); yield return null;
            m_Sfx[Sfx.Thunk] = Thunk(); yield return null;
            m_Sfx[Sfx.Ignite] = Ignite(syn); yield return null;
            m_Sfx[Sfx.Whoosh] = Whoosh(syn); yield return null;
            m_Sfx[Sfx.Sparkle] = Sparkle(syn); yield return null;
            m_Sfx[Sfx.Chime] = Chime(); yield return null;
            m_Sfx[Sfx.Flap] = Flap(syn); yield return null;
            m_Sfx[Sfx.Owl] = Owl(); yield return null;
            m_Sfx[Sfx.Undo] = UndoSound(); yield return null;
            m_Sfx[Sfx.Snap] = Snap(syn); yield return null;
            m_Sfx[Sfx.BlowOut] = BlowOut(syn); yield return null;
            m_Sfx[Sfx.Shutter] = Shutter(syn); yield return null;
            m_Loops[Loop.Knife] = CarveLoop(syn, 1900f, 2.2f, 0.75f, "KnifeLoop"); yield return null;
            m_Loops[Loop.Gouge] = CarveLoop(syn, 850f, 1.4f, 0.55f, "GougeLoop"); yield return null;
            m_Loops[Loop.Etch] = CarveLoop(syn, 3600f, 3.0f, 0.9f, "EtchLoop"); yield return null;
            m_Loops[Loop.Wind] = Wind(syn); yield return null;
            m_Loops[Loop.Crickets] = Crickets(syn); yield return null;
            m_Loops[Loop.Crackle] = Crackle(syn); yield return null;
            m_Loops[Loop.Music] = MusicBox(); yield return null;
            Ready = true;
        }

        public void Play(Sfx s, Vector3 position, float pitch = 1f, float volume = 1f)
        {
            if (!m_SoundsOn || !m_Sfx.TryGetValue(s, out var clip) || clip == null) return;
            var src = m_Pool[m_Next];
            m_Next = (m_Next + 1) % m_Pool.Count;
            src.transform.position = position;
            src.pitch = pitch * Random.Range(0.96f, 1.04f);
            src.volume = volume;
            src.spatialBlend = 1f;
            src.PlayOneShot(clip, 1f);
        }

        public void PlayUI(Sfx s, float pitch = 1f, float volume = 0.6f)
        {
            var cam = Camera.main;
            Play(s, cam != null ? cam.transform.position + cam.transform.forward * 0.4f : Vector3.zero, pitch, volume);
        }

        /// <summary>Sets a loop's target volume (0 stops it). Spatial loops follow <paramref name="position"/>.</summary>
        public void SetLoop(Loop loop, float volume, Vector3? position = null, float pitch = 1f, bool spatial = true)
        {
            if (!m_Loops.TryGetValue(loop, out var clip) || clip == null) return;
            if (!m_LoopSources.TryGetValue(loop, out var src) || src == null)
            {
                var go = new GameObject("Loop_" + loop);
                go.transform.SetParent(transform, false);
                src = go.AddComponent<AudioSource>();
                src.clip = clip;
                src.loop = true;
                src.playOnAwake = false;
                src.volume = 0f;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.minDistance = 0.5f;
                src.maxDistance = 15f;
                src.dopplerLevel = 0f;
                m_LoopSources[loop] = src;
            }
            src.spatialBlend = spatial ? 1f : 0f;
            if (position.HasValue) src.transform.position = position.Value;
            src.pitch = pitch;
            m_LoopTargets[loop] = volume;
            if (volume > 0f && !src.isPlaying)
            {
                src.time = Random.Range(0f, clip.length * 0.9f);
                src.Play();
            }
        }

        void Update()
        {
            foreach (var kv in m_LoopSources)
            {
                var src = kv.Value;
                float target = m_LoopTargets.TryGetValue(kv.Key, out var t) ? t : 0f;
                if (kv.Key == Loop.Music) target *= MusicOn ? 1f : 0f;
                else if (!m_SoundsOn) target = 0f;
                float rate = kv.Key == Loop.Knife || kv.Key == Loop.Gouge || kv.Key == Loop.Etch ? 14f : 0.8f;
                src.volume = Mathf.MoveTowards(src.volume, target, Time.deltaTime * rate);
                if (src.volume <= 0.0001f && target <= 0f && src.isPlaying) src.Stop();
            }
        }

        // ---- Generators ---------------------------------------------------------------------------

        static AudioClip Click(Synth s)
        {
            var b = Synth.Buffer(0.06f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)Synth.Rate;
                float f = Mathf.Lerp(1500f, 900f, t / 0.06f);
                b[i] = Mathf.Sin(2f * Mathf.PI * f * t) * Synth.Env(t, 0.001f, 0.012f) + s.Noise() * Synth.Env(t, 0.0005f, 0.002f) * 0.3f;
            }
            return Synth.ToClip("Click", b, true, 0.5f);
        }

        /// <summary>A camera shutter: the blades snap open and shut, with a little mechanical whirr.</summary>
        static AudioClip Shutter(Synth s)
        {
            var b = Synth.Buffer(0.22f);
            var bp = new Synth.BandPass();
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)Synth.Rate;
                float clack = Synth.Env(t, 0.0005f, 0.008f) + 0.8f * Synth.Env(Mathf.Max(0f, t - 0.075f), 0.0005f, 0.01f) * (t > 0.075f ? 1f : 0f);
                float whirr = Synth.Env(t, 0.01f, 0.06f) * 0.25f * Mathf.Sin(2f * Mathf.PI * 180f * t);
                b[i] = bp.Process(s.Noise(), 3200f, 1.4f) * clack + whirr;
            }
            return Synth.ToClip("Shutter", b, true, 0.6f);
        }

        static AudioClip Hover()
        {
            var b = Synth.Buffer(0.05f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)Synth.Rate;
                b[i] = Mathf.Sin(2f * Mathf.PI * 2100f * t) * Synth.Env(t, 0.004f, 0.012f);
            }
            return Synth.ToClip("Hover", b, true, 0.25f);
        }

        static AudioClip Pop(Synth s)
        {
            var b = Synth.Buffer(0.28f);
            var lp = new Synth.OnePole();
            float phase = 0f;
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)Synth.Rate;
                float f = Mathf.Lerp(240f, 70f, Mathf.Clamp01(t / 0.12f));
                phase += 2f * Mathf.PI * f / Synth.Rate;
                b[i] = Mathf.Sin(phase) * Synth.Env(t, 0.002f, 0.06f) + lp.LowPass(s.Noise(), 1200f) * Synth.Env(t, 0.001f, 0.025f) * 1.6f;
            }
            return Synth.ToClip("Pop", b);
        }

        static AudioClip Drill(Synth s)
        {
            var b = Synth.Buffer(0.35f);
            var bp = new Synth.BandPass();
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)Synth.Rate;
                float grit = 0.6f + 0.4f * Mathf.Sin(t * 90f * Mathf.PI);
                b[i] = bp.Process(s.Noise(), Mathf.Lerp(700f, 2400f, t / 0.35f), 2.2f) * Synth.Env(t, 0.02f, 0.12f) * grit;
            }
            return Synth.ToClip("Drill", b);
        }

        static AudioClip StampSound(Synth s)
        {
            var b = Synth.Buffer(0.3f);
            var lp = new Synth.OnePole();
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)Synth.Rate;
                b[i] = lp.LowPass(s.Noise(), 900f) * Synth.Env(t, 0.001f, 0.05f) * 2f + Mathf.Sin(2f * Mathf.PI * 110f * t) * Synth.Env(t, 0.002f, 0.07f);
            }
            return Synth.ToClip("Stamp", b);
        }

        static AudioClip Thunk()
        {
            var b = Synth.Buffer(0.3f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)Synth.Rate;
                b[i] = Mathf.Sin(2f * Mathf.PI * 170f * t) * Synth.Env(t, 0.001f, 0.06f) + 0.5f * Mathf.Sin(2f * Mathf.PI * 430f * t) * Synth.Env(t, 0.001f, 0.025f);
            }
            return Synth.ToClip("Thunk", b);
        }

        static AudioClip Ignite(Synth s)
        {
            var b = Synth.Buffer(1.3f);
            var bp = new Synth.BandPass();
            var lp = new Synth.OnePole();
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)Synth.Rate;
                float strike = bp.Process(s.Noise(), 3200f, 1.5f) * Synth.Env(t, 0.002f, 0.06f) * (0.6f + 0.4f * Mathf.Sin(t * 400f));
                float whoosh = lp.LowPass(s.Noise(), 500f + 1500f * Synth.Env(t - 0.12f, 0.15f, 0.35f)) * Synth.Env(t - 0.1f, 0.18f, 0.45f) * 2.5f;
                b[i] = strike + whoosh;
            }
            return Synth.ToClip("Ignite", b);
        }

        static AudioClip Whoosh(Synth s)
        {
            var b = Synth.Buffer(1.6f);
            var bp = new Synth.BandPass();
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)Synth.Rate;
                float k = t / 1.6f;
                float f = Mathf.Lerp(250f, 1800f, Mathf.Sin(k * Mathf.PI * 0.5f));
                b[i] = bp.Process(s.Noise(), f, 1.2f) * Mathf.Sin(k * Mathf.PI);
            }
            return Synth.ToClip("Whoosh", b);
        }

        static AudioClip Sparkle(Synth s)
        {
            var b = Synth.Buffer(1.4f);
            int[] scale = { 81, 84, 86, 88, 91, 93, 96 };
            for (int k = 0; k < 9; k++)
                Synth.AddBell(b, k * 0.07f + s.Rand01() * 0.03f, scale[(int)(s.Rand01() * scale.Length) % scale.Length], 0.5f - k * 0.03f, 0.25f);
            return Synth.ToClip("Sparkle", b, true, 0.6f);
        }

        static AudioClip Chime()
        {
            var b = Synth.Buffer(2.2f);
            Synth.AddBell(b, 0.0f, 74, 0.7f, 0.9f);
            Synth.AddBell(b, 0.12f, 77, 0.6f, 0.9f);
            Synth.AddBell(b, 0.24f, 81, 0.6f, 1.1f);
            Synth.AddBell(b, 0.36f, 86, 0.5f, 1.3f);
            return Synth.ToClip("Chime", b, true, 0.7f);
        }

        static AudioClip Flap(Synth s)
        {
            var b = Synth.Buffer(0.6f);
            var lp = new Synth.OnePole();
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)Synth.Rate;
                float beat = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * 2f * Mathf.PI * 11f)), 6f);
                b[i] = lp.LowPass(s.Noise(), 1400f) * beat * Mathf.Sin(t / 0.6f * Mathf.PI);
            }
            return Synth.ToClip("Flap", b, true, 0.5f);
        }

        static AudioClip Owl()
        {
            var b = Synth.Buffer(2.2f);
            void Hoot(float start, float dur, float f0, float f1)
            {
                int s0 = Mathf.FloorToInt(start * Synth.Rate);
                int n = Mathf.FloorToInt(dur * Synth.Rate);
                float ph = 0f;
                for (int i = 0; i < n && s0 + i < b.Length; i++)
                {
                    float t = i / (float)Synth.Rate;
                    float f = Mathf.Lerp(f0, f1, t / dur) * (1f + 0.01f * Mathf.Sin(t * 30f));
                    ph += 2f * Mathf.PI * f / Synth.Rate;
                    float e = Mathf.Sin(Mathf.Clamp01(t / dur) * Mathf.PI);
                    b[s0 + i] += (Mathf.Sin(ph) + 0.2f * Mathf.Sin(ph * 2f)) * e * e;
                }
            }
            Hoot(0.0f, 0.35f, 410f, 380f);
            Hoot(0.55f, 0.18f, 400f, 390f);
            Hoot(0.85f, 0.55f, 395f, 350f);
            return Synth.ToClip("Owl", b, true, 0.55f);
        }

        static AudioClip UndoSound()
        {
            var b = Synth.Buffer(0.4f);
            Synth.AddBell(b, 0f, 79, 0.6f, 0.12f);
            Synth.AddBell(b, 0.08f, 74, 0.6f, 0.2f);
            return Synth.ToClip("Undo", b, true, 0.5f);
        }

        static AudioClip Snap(Synth s)
        {
            var b = Synth.Buffer(0.12f);
            var bp = new Synth.BandPass();
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)Synth.Rate;
                b[i] = bp.Process(s.Noise(), 2600f, 3f) * Synth.Env(t, 0.0005f, 0.015f);
            }
            return Synth.ToClip("Snap", b, true, 0.6f);
        }

        static AudioClip BlowOut(Synth s)
        {
            var b = Synth.Buffer(0.9f);
            var lp = new Synth.OnePole();
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)Synth.Rate;
                b[i] = lp.LowPass(s.Noise(), 700f) * Synth.Env(t, 0.05f, 0.25f);
            }
            return Synth.ToClip("BlowOut", b, true, 0.6f);
        }

        /// <summary>Wet, crunchy carving texture: band-passed noise with random grain bursts.</summary>
        static AudioClip CarveLoop(Synth s, float center, float q, float grainRate, string name)
        {
            var b = Synth.Buffer(2.4f);
            var bp = new Synth.BandPass();
            var bp2 = new Synth.BandPass();
            float grain = 0f;
            for (int i = 0; i < b.Length; i++)
            {
                if (s.Rand01() < grainRate * 0.004f) grain = 1f;
                grain *= 0.9965f;
                float n = s.Noise();
                float body = bp.Process(n, center * (0.85f + 0.3f * grain), q);
                float squish = bp2.Process(n, center * 0.45f, 1.0f) * 0.6f;
                b[i] = (body * (0.35f + grain) + squish * (0.25f + 0.5f * grain));
            }
            return Synth.ToClip(name, Synth.MakeLoop(b, 0.3f), true, 0.7f);
        }

        static AudioClip Wind(Synth s)
        {
            var b = Synth.Buffer(12f);
            var lp = new Synth.OnePole();
            var bp = new Synth.BandPass();
            float brown = 0f;
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)Synth.Rate;
                brown = Mathf.Clamp(brown + s.Noise() * 0.02f, -1f, 1f);
                float gust = 0.5f + 0.5f * Mathf.Sin(t * 0.55f) * Mathf.Sin(t * 0.21f + 1f);
                float howl = bp.Process(s.Noise(), 420f + 180f * Mathf.Sin(t * 0.37f), 6f) * gust * 0.8f;
                b[i] = lp.LowPass(brown, 320f) * (0.6f + gust) + howl;
            }
            return Synth.ToClip("Wind", Synth.MakeLoop(b, 1.5f), true, 0.6f);
        }

        static AudioClip Crickets(Synth s)
        {
            var b = Synth.Buffer(7f);
            float t0 = 0.1f;
            while (t0 < 6.6f)
            {
                float f = 4300f + s.Rand01() * 600f;
                int pulses = 3 + (int)(s.Rand01() * 2);
                for (int p = 0; p < pulses; p++)
                {
                    int s0 = Mathf.FloorToInt((t0 + p * 0.045f) * Synth.Rate);
                    int n = Mathf.FloorToInt(0.03f * Synth.Rate);
                    for (int i = 0; i < n && s0 + i < b.Length; i++)
                    {
                        float t = i / (float)Synth.Rate;
                        b[s0 + i] += Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Sin(t / 0.03f * Mathf.PI) * 0.4f;
                    }
                }
                t0 += 0.35f + s.Rand01() * 0.6f;
            }
            return Synth.ToClip("Crickets", Synth.MakeLoop(b, 0.4f), true, 0.35f);
        }

        static AudioClip Crackle(Synth s)
        {
            var b = Synth.Buffer(5f);
            var lp = new Synth.OnePole();
            var bp = new Synth.BandPass();
            for (int i = 0; i < b.Length; i++)
            {
                float hiss = lp.LowPass(s.Noise(), 900f) * 0.08f;
                float pop = s.Rand01() < 0.0009f ? s.Noise() * 3f : 0f;
                b[i] = hiss + bp.Process(pop, 2400f, 1.5f);
            }
            return Synth.ToClip("Crackle", Synth.MakeLoop(b, 0.3f), true, 0.45f);
        }

        /// <summary>A little spooky waltz in D minor for music box.</summary>
        static AudioClip MusicBox()
        {
            const float beat = 0.42f;
            // (midi, beats) melody; 0 = rest.
            int[] mel =
            {
                74, 77, 81, 80, 81, 77, 76, 79, 82, 81, 0, 0,
                74, 77, 81, 80, 81, 86, 84, 82, 79, 81, 0, 0,
                82, 81, 79, 77, 76, 77, 79, 77, 76, 74, 73, 76,
                74, 77, 81, 86, 85, 84, 82, 79, 76, 74, 0, 0,
            };
            int[] bass = { 50, 45, 50, 45, 46, 43, 45, 45, 50, 45, 50, 50, 46, 43, 45, 50 };
            float total = mel.Length * beat + 2f;
            var b = Synth.Buffer(total);
            for (int i = 0; i < mel.Length; i++)
                if (mel[i] > 0) Synth.AddBell(b, i * beat, mel[i], 0.55f, 1.1f);
            for (int bar = 0; bar < bass.Length; bar++)
            {
                float t = bar * 3 * beat;
                Synth.AddBell(b, t, bass[bar], 0.38f, 1.6f);
                Synth.AddBell(b, t + beat, bass[bar] + 12 + 3, 0.18f, 0.6f);
                Synth.AddBell(b, t + 2 * beat, bass[bar] + 12 + 7, 0.18f, 0.6f);
            }
            return Synth.ToClip("MusicBox", Synth.MakeLoop(b, 1.2f), true, 0.6f);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
