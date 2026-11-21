using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>
    /// The floating "Carving Kit" next to the pumpkin. Five tabs:
    ///   Carve    – tools, size/depth, stamp shapes, spin
    ///   Stencils – classic patterns: transfer onto the pumpkin, then auto-carve or trace by hand
    ///   Light    – light / blow out the candle, flame colours, night mode, music
    ///   World    – your room vs. Spooky Hollow, night relight, decorations, placement, language
    ///   Share    – save a photo, a 360° GIF or a 3D model (GLB) to the headset's Files app
    /// Every control works by fingertip poke, eye gaze + pinch, controller ray or mouse.
    /// Text is written in English and shown through <see cref="Loc"/>.
    /// </summary>
    public sealed class CarvingPanel : MonoBehaviour
    {
        public const float Width = 0.40f, Height = 0.33f;
        const float TabY = Height / 2f - 0.088f, TabH = 0.028f;
        /// <summary>Lower edge of the tab row; page content starts below it.</summary>
        const float TabsBottom = TabY - TabH / 2f;
        public enum Tab { Carve, Stencils, Light, World, Share, Library }

        PumpkinApp m_App;
        Tab m_Tab = Tab.Carve;
        readonly Dictionary<Tab, GameObject> m_Pages = new Dictionary<Tab, GameObject>();
        readonly Dictionary<Tab, UIButton3D> m_TabButtons = new Dictionary<Tab, UIButton3D>();
        readonly List<UIButton3D> m_ToolButtons = new List<UIButton3D>();
        readonly List<GameObject> m_ToolModels = new List<GameObject>();
        readonly List<UIButton3D> m_SizeButtons = new List<UIButton3D>();
        readonly List<UIButton3D> m_DepthButtons = new List<UIButton3D>();
        readonly List<UIButton3D> m_StampButtons = new List<UIButton3D>();
        readonly List<UIButton3D> m_StencilCards = new List<UIButton3D>();
        readonly List<UIButton3D> m_FlameButtons = new List<UIButton3D>();
        GameObject m_DepthRow, m_StampRow;
        UIButton3D m_SpiderButton, m_RotateButton, m_RotateRightButton, m_PhotoButton2;
        UIButton3D m_LightButton, m_NightButton, m_WorldNightButton, m_MusicButton, m_SoundsButton, m_RoomButton, m_HollowButton, m_DecorButton, m_LangButton, m_PlaceButton, m_AutoButton, m_ClearButton, m_UndoButton;
        TextMeshPro m_Hint, m_SizeLabel, m_DepthLabel, m_StencilStatus;
        string m_HintOverride;
        float m_HintUntil;
        Vector3 m_TargetPos;
        Quaternion m_TargetRot;
        Vector3 m_LastHead;
        float m_StationY;
        bool m_Placed;
        int m_SelectedStencil = -1;
        bool m_ThumbsBuilt;

        public Tab CurrentTab => m_Tab;
        public IReadOnlyList<UIButton3D> StencilCards => m_StencilCards;

        public static CarvingPanel Build(Transform parent, PumpkinApp app)
        {
            var go = new GameObject("CarvingPanel");
            go.transform.SetParent(parent, false);
            var p = go.AddComponent<CarvingPanel>();
            p.m_App = app;
            app.PumpkinSwitched += () =>
            {
                p.m_SelectedStencil = -1;
                p.m_PhotoPick = -1;
                if (p.m_StencilCards.Count > 0) p.RefreshStencils();
            };
            p.Construct();
            return p;
        }

        // ---- Construction --------------------------------------------------------------------------

        void Construct()
        {
            var bg = UISurface.Create(transform, "Background", new Vector2(Width, Height), 0.024f, 0);
            bg.Top = UITheme.PanelTop;
            bg.Bottom = UITheme.PanelBottom;
            bg.Rim = new Color(1f, 0.5f, 0.12f, 0.7f);
            bg.RimWidth = 0.002f;
            bg.Mist = 1f;
            bg.Pad = 0.03f;
            bg.Glow = new Color(1f, 0.4f, 0.05f, 0.35f);
            bg.GlowWidth = 0.022f;
            bg.Apply();
            bg.transform.localPosition = new Vector3(0, 0, 0.004f);
            var col = bg.gameObject.AddComponent<BoxCollider>();
            col.size = new Vector3(Width, Height, 0.004f);

            var title = UIText.Make(transform, "Carve-o'-Lantern", 0.021f, UITheme.Orange, true, TextAlignmentOptions.Left, 0.24f);
            title.enableWordWrapping = false;
            title.transform.localPosition = new Vector3(-Width / 2f + 0.014f + 0.12f, Height / 2f - 0.03f, 0f);
            title.outlineWidth = 0.15f;
            title.outlineColor = new Color32(40, 8, 0, 255);

            m_Hint = UIText.Make(transform, "", 0.0085f, UITheme.Text, false, TextAlignmentOptions.Right, 0.17f);
            m_Hint.transform.localPosition = new Vector3(Width / 2f - 0.095f, Height / 2f - 0.036f, 0f);
            m_Hint.enableWordWrapping = true;
            m_Hint.rectTransform.sizeDelta = new Vector2(0.17f, 0.04f);

            // Tabs
            var tabs = new[] { (Tab.Carve, "Carve", "pumpkin"), (Tab.Stencils, "Stencils", "sparkle"), (Tab.Light, "Light", "flame"), (Tab.World, "World", "portal"), (Tab.Share, "Share", "camera"), (Tab.Library, "Library", "library") };
            const float tabGap = 0.005f;
            float tabW = (Width - 0.024f - tabGap * (tabs.Length - 1)) / tabs.Length, tabY = TabY;
            for (int i = 0; i < tabs.Length; i++)
            {
                var (tab, label, icon) = tabs[i];
                var b = UIButton3D.Create(transform, label, new Vector2(tabW, TabH), label, null, 0.0105f);
                b.transform.localPosition = new Vector3(-Width / 2f + 0.012f + tabW / 2f + i * (tabW + tabGap), tabY, 0f);
                b.OnClick = () => ShowTab(tab);
                m_TabButtons[tab] = b;
            }
            UniformTabLabels();
            Loc.OnChanged(this, UniformTabLabels);

            BuildCarvePage();
            BuildStencilPage();
            BuildLightPage();
            BuildWorldPage();
            BuildSharePage();
            BuildLibraryPage();
            BuildFooter();
            ShowTab(Tab.Carve);
        }

        /// <summary>All tab labels at the size of the one that had to shrink most.</summary>
        void UniformTabLabels()
        {
            float min = float.MaxValue;
            foreach (var b in m_TabButtons.Values) min = Mathf.Min(min, b.LabelFontSize);
            foreach (var b in m_TabButtons.Values) b.LimitLabelSize(min);
        }

        GameObject Page(Tab t)
        {
            var go = new GameObject("Page_" + t);
            go.transform.SetParent(transform, false);
            m_Pages[t] = go;
            return go;
        }

        TextMeshPro SmallLabel(Transform parent, string text, float x, float y, float w = 0.06f)
        {
            var t = UIText.Make(parent, text, 0.009f, UITheme.TextDim, false, TextAlignmentOptions.CaplineLeft, w);
            t.transform.localPosition = new Vector3(x + w / 2f, y, 0f);
            return t;
        }

        UIButton3D m_FingertipButton, m_ReturnButton, m_ClearInkButton;

        void BuildCarvePage()
        {
            var page = Page(Tab.Carve).transform;
            int n = CarveTools.All.Length;
            const float gap = 0.005f;
            float bw = (Width - 0.028f - gap * (n - 1)) / n, bh = 0.07f, y = 0.018f;
            for (int i = 0; i < n; i++)
            {
                var spec = CarveTools.All[i];
                var b = UIButton3D.Create(page, spec.Name, new Vector2(bw, bh), spec.Name, null, 0.0085f);
                b.transform.localPosition = new Vector3(-Width / 2f + 0.014f + bw / 2f + i * (bw + gap), y, 0f);
                b.Label.transform.localPosition = new Vector3(0, -bh * 0.36f, -0.0015f);
                var tool = spec.Id;
                b.OnClick = () => SelectTool(tool);
                m_ToolButtons.Add(b);
                // Mini 3D model of the tool lying diagonally across the upper part of the button.
                var model = CarveTools.BuildModel(tool, StampShape.Star, b.transform.Find("Visual"));
                if (tool == CarveTool.Stamp)
                {
                    model.transform.localPosition = new Vector3(0f, 0.012f, -0.006f);
                    model.transform.localRotation = Quaternion.identity;
                    model.transform.localScale = Vector3.one * 0.6f;
                }
                else
                {
                    model.transform.localPosition = new Vector3(0.015f, 0.028f, -0.008f);
                    model.transform.localRotation = Quaternion.LookRotation(new Vector3(1f, 1f, 0f).normalized, new Vector3(-1f, 1f, 0f).normalized);
                    model.transform.localScale = Vector3.one * 0.25f;
                }
                foreach (var r in model.GetComponentsInChildren<Renderer>())
                {
                    r.sortingOrder = 3;
                    // The panel faces the user, often away from the key light: self-illuminate the
                    // minis a little so they read as icons rather than silhouettes.
                    var m = r.material;
                    if (m.HasProperty("_BaseColor") && m.HasProperty("_Emission"))
                        m.SetColor("_Emission", m.GetColor("_BaseColor") * 0.55f);
                }
                m_ToolModels.Add(model);
            }

            float rowY = -0.052f;
            string[] sizes = { "S", "M", "L" };
            for (int i = 0; i < 3; i++)
            {
                var b = UIButton3D.Create(page, "Size" + sizes[i], new Vector2(0.03f, 0.026f), sizes[i], null, 0.011f);
                b.transform.localPosition = new Vector3(-Width / 2f + 0.03f + i * 0.034f, rowY, 0f);
                float sc = CarveTools.Sizes[i];
                b.OnClick = () => { m_App.Carving.SizeScale = sc; RefreshCarve(); };
                m_SizeButtons.Add(b);
            }

            m_DepthRow = new GameObject("DepthRow");
            m_DepthRow.transform.SetParent(page, false);
            // Presets dig to their depth by themselves; Free follows how deep you push (down to Deep).
            string[] depths = { "Shallow", "Medium", "Deep", "Free" };
            for (int i = 0; i < depths.Length; i++)
            {
                var b = UIButton3D.Create(m_DepthRow.transform, depths[i], new Vector2(0.05f, 0.026f), depths[i], null, 0.0085f);
                b.transform.localPosition = new Vector3(-0.044f + i * 0.054f, rowY, 0f);
                int idx = i;
                b.OnClick = () =>
                {
                    m_App.Carving.GougeFree = idx == 3;
                    if (idx < 3) m_App.Carving.GougeDepth = k_DepthPresets[idx];
                    RefreshCarve();
                };
                m_DepthButtons.Add(b);
            }

            m_StampRow = new GameObject("StampRow");
            m_StampRow.transform.SetParent(page, false);
            for (int i = 0; i < CarveTools.StampNames.Length; i++)
            {
                var shape = (StampShape)i;
                var icon = StampIcon(shape);
                var b = UIButton3D.Create(m_StampRow.transform, CarveTools.StampNames[i], new Vector2(0.028f, 0.028f), null, icon);
                b.transform.localPosition = new Vector3(-0.05f + i * 0.032f, rowY, 0f);
                b.OnClick = () => { m_App.Carving.SelectStamp(shape); RefreshCarve(); };
                m_StampButtons.Add(b);
            }
            // Letters and words: opens the keypad.
            m_LettersButton = UIButton3D.Create(m_StampRow.transform, "Letters", new Vector2(0.046f, 0.028f), "ABC", null, 0.0095f);
            m_LettersButton.transform.localPosition = new Vector3(-0.05f + 6 * 0.032f + 0.009f, rowY, 0f);
            m_LettersButton.OnClick = () => OpenKeypad(true);

            m_ClearInkButton = UIButton3D.Create(page, "ClearInk", new Vector2(0.1f, 0.026f), "Clear ink", IconFactory.Get("flash"), 0.0095f, true);
            m_ClearInkButton.transform.localPosition = new Vector3(0.02f, rowY, 0f);
            m_ClearInkButton.OnClick = () => m_App.Carving.ClearInk();

            // How the tools are held: floating (picked up from the rack) or on your fingertip.
            m_FingertipButton = UIButton3D.Create(page, "Fingertip", new Vector2(0.13f, 0.03f), "Fingertip", IconFactory.Get("hand"), 0.0105f, true);
            m_FingertipButton.transform.localPosition = new Vector3(-Width / 2f + 0.014f + 0.065f, -0.094f, 0f);
            m_FingertipButton.OnClick = () => { m_App.SetFingertipTools(!m_App.Carving.FingertipTools); RefreshCarve(); };
            m_FingertipButton.AddSwitch();
            m_ReturnButton = UIButton3D.Create(page, "ReturnTools", new Vector2(0.11f, 0.03f), "Tidy up", IconFactory.Get("tray"), 0.0105f, true);
            m_ReturnButton.transform.localPosition = new Vector3(-Width / 2f + 0.014f + 0.13f + 0.008f + 0.055f, -0.094f, 0f);
            m_ReturnButton.OnClick = () => m_App.Rack?.ReturnAll();

            // Stamps: cut straight in, or leave an ink guide to carve by hand.
            m_StampModeRow = new GameObject("StampModeRow");
            m_StampModeRow.transform.SetParent(page, false);
            m_InkStampButton = UIButton3D.Create(m_StampModeRow.transform, "StampInk", new Vector2(0.06f, 0.03f), "Stamp ink", null, 0.0092f);
            m_InkStampButton.transform.localPosition = new Vector3(0.1015f, -0.094f, 0f);
            m_InkStampButton.OnClick = () => { m_App.Carving.StampMode = StampMode.Ink; RefreshCarve(); };
            m_CutStampButton = UIButton3D.Create(m_StampModeRow.transform, "StampCut", new Vector2(0.044f, 0.03f), "Cut", null, 0.0095f);
            m_CutStampButton.transform.localPosition = new Vector3(Width / 2f - 0.014f - 0.022f, -0.094f, 0f);
            m_CutStampButton.OnClick = () => { m_App.Carving.StampMode = StampMode.Cut; RefreshCarve(); };

            BuildKeypad(page);
        }

        static readonly float[] k_DepthPresets = { 0.35f, 0.6f, 0.82f };
        UIButton3D m_LettersButton, m_InkStampButton, m_CutStampButton, m_WordButton;
        GameObject m_StampModeRow, m_Keypad, m_CarveMain;
        TextMeshPro m_WordText;
        string m_Word = "BOO";

        /// <summary>
        /// A small keypad for stamping letters and words: type, then Done (the stamp takes the word).
        /// It covers the tool rows while open.
        /// </summary>
        void BuildKeypad(Transform page)
        {
            // Everything else on the Carve page, so the keypad can stand in for it.
            m_CarveMain = new GameObject("CarveMain");
            m_CarveMain.transform.SetParent(page, false);
            var move = new List<Transform>();
            foreach (Transform t in page) if (t != m_CarveMain.transform) move.Add(t);
            foreach (var t in move) t.SetParent(m_CarveMain.transform, false);

            m_Keypad = new GameObject("Keypad");
            m_Keypad.transform.SetParent(page, false);
            float left = -Width / 2f + 0.014f;
            var display = UISurface.Create(m_Keypad.transform, "WordBox", new Vector2(0.2f, 0.03f), 0.008f, 1);
            display.Top = display.Bottom = new Color(0.05f, 0.02f, 0.08f, 0.95f);
            display.transform.localPosition = new Vector3(left + 0.1f, 0.043f, 0f);
            display.Apply();
            m_WordText = UIText.Make(m_Keypad.transform, "", 0.016f, UITheme.Orange, true, TextAlignmentOptions.Center, 0.19f, false);
            m_WordText.transform.localPosition = new Vector3(left + 0.1f, 0.043f, -0.001f);
            var clear = UIButton3D.Create(m_Keypad.transform, "ClearWord", new Vector2(0.062f, 0.03f), "Clear", null, 0.0092f);
            clear.transform.localPosition = new Vector3(left + 0.2f + 0.008f + 0.031f, 0.043f, 0f);
            clear.OnClick = () => { m_Word = ""; RefreshKeypad(); };
            var done = UIButton3D.Create(m_Keypad.transform, "UseWord", new Vector2(0.094f, 0.03f), "Use word", IconFactory.Get("check"), 0.0098f, true);
            done.transform.localPosition = new Vector3(Width / 2f - 0.014f - 0.047f, 0.043f, 0f);
            StylePrimary(done);
            done.Pulse = 0.2f;
            done.OnClick = () =>
            {
                var w = LetterStamp.Clean(m_Word);
                m_App.Carving.SetStampText(w);
                OpenKeypad(false);
                if (w.Length > 0) Flash("Press the stamp onto the pumpkin", 3f);
            };

            string[] rows = { "1234567890", "QWERTYUIOP", "ASDFGHJKL", "ZXCVBNM" };
            const float gap = 0.004f, kh = 0.027f;
            float kw = (Width - 0.028f - 9f * gap) / 10f;
            float X(int col) => left + kw / 2f + col * (kw + gap);
            float Y(int row) => 0.008f - row * (kh + 0.005f);
            for (int r = 0; r < rows.Length; r++)
            for (int i = 0; i < rows[r].Length; i++)
            {
                char ch = rows[r][i];
                var key = UIButton3D.Create(m_Keypad.transform, "Key" + ch, new Vector2(kw, kh), ch.ToString(), null, 0.012f);
                key.transform.localPosition = new Vector3(X(i), Y(r), 0f);
                key.OnClick = () => { if (m_Word.Length < LetterStamp.MaxLength) m_Word += ch; RefreshKeypad(); };
            }
            var back = UIButton3D.Create(m_Keypad.transform, "Backspace", new Vector2(kw, kh), null, IconFactory.Get("backspace"));
            back.transform.localPosition = new Vector3(X(9), Y(2), 0f);
            back.OnClick = () => { if (m_Word.Length > 0) m_Word = m_Word.Substring(0, m_Word.Length - 1); RefreshKeypad(); };
            var space = UIButton3D.Create(m_Keypad.transform, "Space", new Vector2(kw * 2f + gap, kh), "space", null, 0.0092f);
            space.transform.localPosition = new Vector3((X(7) + X(8)) / 2f, Y(3), 0f);
            space.OnClick = () => { if (m_Word.Length > 0 && m_Word.Length < LetterStamp.MaxLength && !m_Word.EndsWith(" ")) m_Word += " "; RefreshKeypad(); };
            var close = UIButton3D.Create(m_Keypad.transform, "CloseKeypad", new Vector2(kw, kh), null, IconFactory.Get("close"));
            close.transform.localPosition = new Vector3(X(9), Y(3), 0f);
            close.OnClick = () => OpenKeypad(false);
            m_Keypad.SetActive(false);
        }

        void OpenKeypad(bool open)
        {
            if (open && m_App.Carving.Tool != CarveTool.Stamp) m_App.PickTool(CarveTool.Stamp);
            if (open && m_App.Carving.StampText.Length > 0) m_Word = m_App.Carving.StampText;
            m_Keypad.SetActive(open);
            m_CarveMain.SetActive(!open);
            RefreshKeypad();
            RefreshCarve();
        }

        public bool KeypadOpen => m_Keypad != null && m_Keypad.activeSelf;

        void RefreshKeypad()
        {
            if (m_WordText == null) return;
            m_WordText.text = m_Word.Length > 0 ? m_Word : "_";
        }

        static Texture2D StampIcon(StampShape s)
        {
            switch (s)
            {
                case StampShape.Moon: return IconFactory.Get("moon");
                case StampShape.Bat: return IconFactory.Get("bat");
                case StampShape.Heart: return HeartIcon();
                case StampShape.Ghost: return IconFactory.Get("ghost");
                case StampShape.Spider: return SpiderStarIcon();
                default: return StarIcon();
            }
        }

        static Texture2D s_Star, s_Heart, s_Spider;
        static Texture2D PolyIcon(Vector2[] poly, float scale)
        {
            int n = 64;
            const int ss = 4; // 4x4 supersampling for smooth edges
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int hits = 0;
                for (int sy = 0; sy < ss; sy++)
                for (int sx = 0; sx < ss; sx++)
                {
                    var p = new Vector2((x + (sx + 0.5f) / ss) / n * 2f - 1f, (y + (sy + 0.5f) / ss) / n * 2f - 1f) / scale;
                    bool inside = false;
                    for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                        if ((poly[i].y > p.y) != (poly[j].y > p.y) && p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                            inside = !inside;
                    if (inside) hits++;
                }
                px[y * n + x] = new Color(1, 1, 1, hits / (float)(ss * ss));
            }
            tex.SetPixels(px);
            tex.Apply(true, true);
            return tex;
        }
        static Texture2D StarIcon() => s_Star != null ? s_Star : s_Star = PolyIcon(CarveTools.StampPolygon(StampShape.Star, 0.04f), 40f);
        static Texture2D HeartIcon() => s_Heart != null ? s_Heart : s_Heart = PolyIcon(CarveTools.StampPolygon(StampShape.Heart, 0.04f), 40f);
        static Texture2D SpiderStarIcon() => s_Spider != null ? s_Spider : s_Spider = PolyIcon(CarveTools.StampPolygon(StampShape.Spider, 0.04f), 40f);

        void BuildStencilPage()
        {
            var page = Page(Tab.Stencils).transform;
            var designs = StencilLibrary.All;
            float cw = 0.088f, ch = 0.066f;
            for (int i = 0; i < designs.Count; i++)
            {
                var d = designs[i];
                int row = i / 4, colI = i % 4;
                var b = UIButton3D.Create(page, d.Id, new Vector2(cw, ch), d.Name, null, 0.0085f);
                b.transform.localPosition = new Vector3(-Width / 2f + 0.014f + cw / 2f + colI * (cw + 0.006f), 0.016f - row * (ch + 0.006f), 0f);
                b.Label.transform.localPosition = new Vector3(0, -ch * 0.38f, -0.0015f);
                int idx = i;
                b.OnClick = () => SelectStencil(idx);
                m_StencilCards.Add(b);
            }
            const float autoW = 0.1f, sq = 0.03f, gap = 0.005f;
            float left = -Width / 2f + 0.014f, footY = -Height / 2f + 0.022f;
            m_AutoButton = UIButton3D.Create(page, "AutoCarve", new Vector2(autoW, sq), "Auto-Carve!", IconFactory.Get("sparkle"), 0.011f, true);
            m_AutoButton.transform.localPosition = new Vector3(left + autoW / 2f, footY, 0f);
            m_AutoButton.OnClick = () => m_App.AutoCarveCurrent();
            // Turn the stencil anticlockwise or clockwise, a step at a time.
            m_RotateButton = UIButton3D.Create(page, "RotateStencil", new Vector2(0.03f, 0.03f), null, IconFactory.Get("rotL"));
            m_RotateButton.transform.localPosition = new Vector3(left + autoW + gap + sq / 2f, footY, 0f);
            m_RotateButton.OnClick = () => m_App.RotateStencil(45f);
            m_RotateRightButton = UIButton3D.Create(page, "RotateStencilRight", new Vector2(0.03f, 0.03f), null, IconFactory.Get("rotR"));
            m_RotateRightButton.transform.localPosition = new Vector3(left + autoW + 2f * gap + 1.5f * sq, footY, 0f);
            m_RotateRightButton.OnClick = () => m_App.RotateStencil(-45f);
            m_ClearButton = UIButton3D.Create(page, "ClearPattern", new Vector2(0.03f, 0.03f), null, IconFactory.Get("trash"));
            // (Clear of the footer's Undo, which starts 2.75 cm right of centre.)
            m_ClearButton.transform.localPosition = new Vector3(left + autoW + 3f * gap + 2.5f * sq, footY, 0f);
            m_ClearButton.OnClick = () => { m_App.ClearPattern(); RefreshStencils(); };
            // A photo: from the gallery, or (where the headset has a camera app) a new one.
            var bridge = PhotoBridge.Ensure();
            m_PhotoButton2 = UIButton3D.Create(page, "PastePhoto", new Vector2(0.064f, 0.03f), "Photo", IconFactory.Get("photo"), 0.0095f, true);
            m_PhotoButton2.transform.localPosition = new Vector3(-Width / 2f + 0.014f + 0.032f, -0.106f, 0f);
            m_PhotoButton2.OnClick = () => RequestPhoto(false);
            if (bridge.CameraAvailable)
            {
                var cam = UIButton3D.Create(page, "TakePhoto", new Vector2(0.03f, 0.03f), null, IconFactory.Get("camera"));
                cam.transform.localPosition = new Vector3(-Width / 2f + 0.014f + 0.064f + 0.006f + 0.015f, -0.106f, 0f);
                cam.OnClick = () => RequestPhoto(true);
            }
            BuildPhotoStrip(page);
        }

        // ---- Photo designs (Stencils tab) ---------------------------------------------------------------

        GameObject m_PhotoStrip;
        readonly List<UIButton3D> m_PhotoCards = new List<UIButton3D>();
        readonly List<PhotoDesign> m_PhotoDesigns = new List<PhotoDesign>();
        int m_PhotoPick = -1;
        bool m_PhotoWorking;

        void BuildPhotoStrip(Transform page)
        {
            m_PhotoStrip = new GameObject("PhotoStrip");
            m_PhotoStrip.transform.SetParent(page, false);
            string[] names = { "Photo", "Glow", "Silhouette", "Outline" };
            float cw = 0.084f, ch = 0.124f;
            for (int i = 0; i < names.Length; i++)
            {
                int idx = i;
                var b = UIButton3D.Create(m_PhotoStrip.transform, "PhotoDesign" + i, new Vector2(cw, ch), names[i], null, 0.0085f);
                b.transform.localPosition = new Vector3(-Width / 2f + 0.014f + cw / 2f + i * (cw + 0.006f), -0.02f, 0f);
                b.Label.transform.localPosition = new Vector3(0, -ch * 0.42f, -0.0015f);
                b.Surface.IconRect = new Rect(0.07f, 0.17f, 0.86f, 0.78f);
                b.IconTint = Color.white;
                b.OnClick = () => PickPhotoDesign(idx);
                m_PhotoCards.Add(b);
            }
            var close = UIButton3D.Create(m_PhotoStrip.transform, "ClosePhoto", new Vector2(0.024f, 0.024f), null, IconFactory.Get("plus"));
            close.transform.localPosition = new Vector3(Width / 2f - 0.026f, 0.034f, 0f);
            close.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            close.OnClick = ClosePhotoStrip;
            m_PhotoStrip.SetActive(false);
        }

        void RequestPhoto(bool camera)
        {
            if (m_PhotoWorking) return;
            m_PhotoWorking = true;
            PhotoBridge.Ensure().Request(camera, (tex, error) =>
            {
                if (tex == null)
                {
                    m_PhotoWorking = false;
                    if (!string.IsNullOrEmpty(error)) Flash("Couldn't open that photo", 4f);
                    return;
                }
                int request = ++m_PhotoRequest;
                PhotoDesigner.Suggest(tex, photo =>
                {
                    if (request != m_PhotoRequest) return;
                    // The photo itself goes on straight away; its designs follow when they're ready.
                    foreach (var d in m_PhotoDesigns) if (d != m_App.Photo) d.Release();
                    m_PhotoDesigns.Clear();
                    m_PhotoDesigns.Add(photo);
                    m_PhotoPick = -1;
                    m_DesignsPending = true;
                    for (int i = 0; i < m_PhotoCards.Count; i++)
                    {
                        var card = m_PhotoCards[i];
                        card.gameObject.SetActive(true);
                        SetCardImage(card, i == 0 ? photo.Preview : null);
                    }
                    m_PhotoStrip.SetActive(true);
                    foreach (var c in m_StencilCards) c.gameObject.SetActive(false);
                    PickPhotoDesign(0);
                    Destroy(tex);
                }, list =>
                {
                    if (request != m_PhotoRequest) return;
                    m_PhotoWorking = false;
                    m_DesignsPending = false;
                    for (int i = 1; i < list.Count; i++) m_PhotoDesigns.Add(list[i]);
                    for (int i = 0; i < m_PhotoCards.Count; i++)
                    {
                        var card = m_PhotoCards[i];
                        card.gameObject.SetActive(i < m_PhotoDesigns.Count);
                        if (i < m_PhotoDesigns.Count) SetCardImage(card, m_PhotoDesigns[i].Preview);
                    }
                    RefreshStencils();
                });
            });
        }

        int m_PhotoRequest;
        bool m_DesignsPending;
        static readonly Rect k_CardImage = new Rect(0.07f, 0.17f, 0.86f, 0.78f);
        const float k_CardW = 0.084f, k_CardH = 0.124f;

        /// <summary>A photo card's picture, letterboxed into the card at its own aspect (never stretched).</summary>
        static void SetCardImage(UIButton3D card, Texture tex)
        {
            card.Surface.Icon = tex;
            card.Surface.IconColor = Color.white;
            var r = k_CardImage;
            if (tex != null)
            {
                float boxW = r.width * k_CardW, boxH = r.height * k_CardH;
                float aspect = tex.width / (float)Mathf.Max(1, tex.height);
                float fitW = boxW, fitH = boxW / aspect;
                if (fitH > boxH) { fitH = boxH; fitW = boxH * aspect; }
                float cx = r.x + r.width / 2f, cy = r.y + r.height / 2f;
                r = new Rect(cx - fitW / k_CardW / 2f, cy - fitH / k_CardH / 2f, fitW / k_CardW, fitH / k_CardH);
            }
            card.Surface.IconRect = r;
            card.Surface.Apply();
        }

        void PickPhotoDesign(int i)
        {
            if (i < 0 || i >= m_PhotoDesigns.Count) { if (m_DesignsPending) Flash("Making designs…", 2f); return; }
            m_PhotoPick = i;
            m_SelectedStencil = -1;
            m_App.PastePhoto(m_PhotoDesigns[i]);
            RefreshStencils();
        }

        void ClosePhotoStrip()
        {
            m_PhotoStrip.SetActive(false);
            foreach (var c in m_StencilCards) c.gameObject.SetActive(true);
            if (m_App.Photo != null) m_App.ClearPattern();
            m_PhotoPick = -1;
            RefreshStencils();
        }

        public bool PhotoStripOpen => m_PhotoStrip != null && m_PhotoStrip.activeSelf;
        public IReadOnlyList<UIButton3D> PhotoCards => m_PhotoCards;

        void BuildLightPage()
        {
            var page = Page(Tab.Light).transform;
            m_LightButton = UIButton3D.Create(page, "LightUp", new Vector2(0.17f, 0.075f), "Light it up!", IconFactory.Get("flame"), 0.014f);
            m_LightButton.transform.localPosition = new Vector3(-Width / 2f + 0.1f, 0.004f, 0f);
            m_LightButton.OnClick = () => m_App.ToggleCandle();

            var styles = new[] { FlameStyle.Classic, FlameStyle.Ghostly, FlameStyle.Witchy, FlameStyle.Bloodmoon, FlameStyle.Spectral };
            string[] names = { "Classic", "Ghostly", "Witchy", "Blood", "Spirit" };
            for (int i = 0; i < styles.Length; i++)
            {
                var st = styles[i];
                var b = UIButton3D.Create(page, names[i], new Vector2(0.034f, 0.034f), null, IconFactory.Get("flame"));
                b.transform.localPosition = new Vector3(0.015f + i * 0.038f, 0.0f, 0f);
                var c = Candle.StyleColor(st);
                b.IconTint = c;
                b.AccentTop = Color.Lerp(c, Color.white, 0.2f);
                b.AccentBottom = c * 0.7f;
                b.GlowColor = Color.Lerp(c, Color.white, 0.15f);
                b.OnClick = () => { m_App.SetFlameStyle(st); RefreshLight(); };
                m_FlameButtons.Add(b);
            }

            // Night, music and sound effects (carving, clicks, the hollow's wind and crickets).
            float toggleW = (Width - 0.028f - 0.012f) / 3f;
            float toggleX = -Width / 2f + 0.014f + toggleW / 2f;
            m_NightButton = UIButton3D.Create(page, "Night", new Vector2(toggleW, 0.034f), "Night", IconFactory.Get("moon"), 0.011f, true);
            m_NightButton.transform.localPosition = new Vector3(toggleX, -0.08f, 0f);
            m_NightButton.OnClick = () => m_App.ToggleNight();
            m_NightButton.AddSwitch();
            m_MusicButton = UIButton3D.Create(page, "Music", new Vector2(toggleW, 0.034f), "Music", IconFactory.Get("music"), 0.011f, true);
            m_MusicButton.transform.localPosition = new Vector3(toggleX + toggleW + 0.006f, -0.08f, 0f);
            m_MusicButton.OnClick = () => { var a = AudioDirector.Instance; if (a != null) { a.MusicOn = !a.MusicOn; } RefreshLight(); };
            m_MusicButton.AddSwitch();
            m_SoundsButton = UIButton3D.Create(page, "Sounds", new Vector2(toggleW, 0.034f), "Sounds", IconFactory.Get("speaker"), 0.011f, true);
            m_SoundsButton.transform.localPosition = new Vector3(toggleX + 2f * (toggleW + 0.006f), -0.08f, 0f);
            m_SoundsButton.OnClick = () =>
            {
                var a = AudioDirector.Instance;
                if (a == null) return;
                a.SoundsOn = !a.SoundsOn;
                // The button's own click was silent if this turned sounds back on.
                if (a.SoundsOn) a.PlayUI(Sfx.Click, 1.05f, 0.55f);
                RefreshLight();
            };
            m_SoundsButton.AddSwitch();
        }

        void BuildWorldPage()
        {
            var page = Page(Tab.World).transform;
            float inner = Width - 0.028f, half = (inner - 0.006f) / 2f;
            float left = -Width / 2f + 0.014f;

            // The main call to action: move the station onto a real table or the floor.
            m_PlaceButton = UIButton3D.Create(page, "Place", new Vector2(inner, 0.042f), "Place on a real surface", IconFactory.Get("pin"), 0.0135f, true);
            m_PlaceButton.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            StylePrimary(m_PlaceButton);
            m_PlaceButton.OnClick = () => m_App.TogglePlacement();

            m_RoomButton = UIButton3D.Create(page, "Room", new Vector2(half, 0.05f), "Your Room", IconFactory.Get("eye"), 0.012f);
            m_RoomButton.transform.localPosition = new Vector3(left + half / 2f, -0.031f, 0f);
            m_RoomButton.OnClick = () => m_App.Environment.SetMode(WorldMode.Passthrough);
            m_HollowButton = UIButton3D.Create(page, "Hollow", new Vector2(half, 0.05f), "Spooky Hollow", IconFactory.Get("portal"), 0.012f);
            m_HollowButton.transform.localPosition = new Vector3(-left - half / 2f, -0.031f, 0f);
            m_HollowButton.OnClick = () => m_App.Environment.SetMode(WorldMode.Immersive);

            float third = (inner - 0.012f) / 3f;
            m_DecorButton = UIButton3D.Create(page, "Decor", new Vector2(third, 0.032f), "Spooks", IconFactory.Get("bat"), 0.0105f, true);
            m_DecorButton.transform.localPosition = new Vector3(left + third / 2f, -0.08f, 0f);
            m_DecorButton.OnClick = () => m_App.Environment.SetDecorations(!m_App.Environment.Decorations);
            m_DecorButton.AddSwitch();
            // Plain text: no spider picture on the control itself (it starts On and is remembered).
            m_SpiderButton = UIButton3D.Create(page, "Spiders", new Vector2(third, 0.032f), "Spiders", null, 0.0105f);
            m_SpiderButton.transform.localPosition = new Vector3(0f, -0.08f, 0f);
            m_SpiderButton.OnClick = () => m_App.Environment.SetSpiders(!m_App.Environment.Spiders);
            m_SpiderButton.AddSwitch();
            m_WorldNightButton = UIButton3D.Create(page, "WorldNight", new Vector2(third, 0.032f), "Night", IconFactory.Get("moon"), 0.0105f, true);
            m_WorldNightButton.transform.localPosition = new Vector3(-left - third / 2f, -0.08f, 0f);
            m_WorldNightButton.OnClick = () => m_App.ToggleNight();
            m_WorldNightButton.AddSwitch();
            // Named in the language it switches to, so it's findable whichever one you can read.
            m_LangButton = UIButton3D.Create(page, "Language", new Vector2(third * 0.8f, 0.028f), LanguageLabel(), IconFactory.Get("globe"), 0.0105f, true);
            m_LangButton.transform.localPosition = new Vector3(left + third * 0.4f, -Height / 2f + 0.022f, 0f);
            m_LangButton.OnClick = () => Loc.Set(Loc.Chinese ? Language.English : Language.ChineseSimplified);

        }

        static string LanguageLabel() => Loc.Chinese ? "English" : "中文";

        UIButton3D m_PhotoButton, m_GifButton, m_ModelButton;
        UISurface m_Preview;
        TextMeshPro m_ShareStatus, m_PreviewHint;
        Transform m_ModelMini;
        MeshFilter m_ModelMiniFilter;
        Material m_ModelMat;
        float m_ModelShownAt, m_ModelYaw;
        float m_Flash;

        const float k_ModelSpin = 40f, k_ModelLead = 35f;

        void BuildSharePage()
        {
            var page = Page(Tab.Share).transform;
            // Content sits a clear gap below the tab row (bottom edge at TabsBottom) and above the
            // footer: three buttons stacked as tall as the preview square beside them, then the
            // status line on its own row.
            const float top = TabsBottom - 0.013f, ps = 0.116f, gap = 0.008f;
            const float bh = (ps - 2f * gap) / 3f, margin = 0.014f;
            float previewX = Width / 2f - margin - ps / 2f;
            float bw = previewX - ps / 2f - 0.014f - (-Width / 2f + margin);
            float x = -Width / 2f + margin + bw / 2f;
            float row0 = top - bh / 2f;
            m_PhotoButton = UIButton3D.Create(page, "Photo", new Vector2(bw, bh), "Snap a photo", IconFactory.Get("camera"), 0.0115f, true);
            m_PhotoButton.transform.localPosition = new Vector3(x, row0, 0f);
            m_PhotoButton.OnClick = () => m_App.Share.TakePhoto();
            m_GifButton = UIButton3D.Create(page, "Gif", new Vector2(bw, bh), "360° spin GIF", IconFactory.Get("spinR"), 0.0115f, true);
            m_GifButton.transform.localPosition = new Vector3(x, row0 - (bh + gap), 0f);
            m_GifButton.OnClick = () => m_App.Share.MakeGif();
            m_ModelButton = UIButton3D.Create(page, "Model", new Vector2(bw, bh), "3D model (GLB)", IconFactory.Get("cube"), 0.0115f, true);
            m_ModelButton.transform.localPosition = new Vector3(x, row0 - 2f * (bh + gap), 0f);
            m_ModelButton.OnClick = () => m_App.Share.ExportModel();

            // Preview of the last export: the photo, the GIF playing, or the model turning.
            m_Preview = UISurface.Create(page, "Preview", new Vector2(ps, ps), 0.012f, 1);
            m_Preview.transform.localPosition = new Vector3(previewX, top - ps / 2f, -0.001f);
            m_Preview.Top = new Color(0.05f, 0.03f, 0.08f, 0.95f);
            m_Preview.Bottom = new Color(0.02f, 0.01f, 0.04f, 0.95f);
            m_Preview.Rim = new Color(1f, 0.55f, 0.15f, 0.7f);
            m_Preview.IconRect = new Rect(0.035f, 0.035f, 0.93f, 0.93f);
            m_Preview.GlowWidth = 0.008f;
            m_Preview.Apply();
            // The model turns about its own centre, just in front of the frame.
            var mini = new GameObject("ModelPreview");
            mini.transform.SetParent(page, false);
            mini.transform.localPosition = m_Preview.transform.localPosition + new Vector3(0f, 0f, -0.024f);
            var meshGo = new GameObject("Mesh");
            meshGo.transform.SetParent(mini.transform, false);
            m_ModelMiniFilter = meshGo.AddComponent<MeshFilter>();
            m_ModelMat = PumpkinAssets.NewMaterial("PumpkinCarving/ModelPreview", "ModelPreview");
            var mr = meshGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = m_ModelMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m_ModelMini = mini.transform;
            mini.SetActive(false);

            m_ShareStatus = UIText.Make(page, "", 0.0085f, UITheme.TextDim, false, TextAlignmentOptions.Left, Width - 2f * margin, false);
            m_ShareStatus.transform.localPosition = new Vector3(0f, top - ps - 0.016f, 0f);
            m_App.Share.Flashed += () => m_Flash = 1f;
        }

        void RefreshShare()
        {
            var share = m_App.Share;
            if (share == null) return;
            bool can = !share.Busy && m_App.Bench.Pumpkin != null;
            m_PhotoButton.Interactable = m_GifButton.Interactable = m_ModelButton.Interactable = can;
            var preview = share.Preview;
            bool showModel = share.ModelPreview != null && share.Status.StartsWith("Model");
            if (m_Preview.Icon != preview || showModel) m_Preview.Icon = showModel ? null : preview;
            m_Preview.IconColor = Color.white;
            if (showModel && m_ModelMiniFilter.sharedMesh != share.ModelPreview)
            {
                m_ModelMiniFilter.sharedMesh = share.ModelPreview;
                var b = share.ModelPreview.bounds;
                m_ModelMiniFilter.transform.localPosition = -b.center;
                m_ModelMini.localScale = Vector3.one * (0.078f / Mathf.Max(b.size.x, b.size.y, b.size.z, 1e-3f));
                m_ModelMat.SetTexture("_BaseMap", share.ModelAlbedo);
                m_ModelMat.SetTexture("_GlowMap", share.ModelGlow != null ? share.ModelGlow : Texture2D.blackTexture);
                m_ModelMat.SetFloat("_Glow", share.ModelGlow != null ? 1f : 0f);
                // Start a little before face-on, so the carving swings round to face you.
                var f = share.ModelFacing;
                m_ModelYaw = Mathf.Atan2(f.x, -f.z) * Mathf.Rad2Deg - k_ModelLead;
                m_ModelShownAt = Time.time;
            }
            m_ModelMini.gameObject.SetActive(showModel);
            if (showModel)
            {
                m_ModelMini.localRotation = Quaternion.Euler(-12f, m_ModelYaw + (Time.time - m_ModelShownAt) * k_ModelSpin, 0f);
                // Studio lights fixed to the panel (you're on its -z side): key from the upper
                // left, a cool fill from the right, a warm rim from behind.
                var pt = transform;
                m_ModelMat.SetVector("_KeyDir", pt.TransformDirection(new Vector3(-0.55f, 0.65f, -0.6f)).normalized);
                m_ModelMat.SetVector("_FillDir", pt.TransformDirection(new Vector3(0.8f, -0.05f, -0.5f)).normalized);
                m_ModelMat.SetVector("_RimDir", pt.TransformDirection(new Vector3(0.35f, 0.45f, 0.8f)).normalized);
            }
            var args = share.StatusArg.Split('|');
            string text = Loc.Format(share.Status, args);
            if (m_ShareStatus.text != text) m_ShareStatus.text = text;
            m_ShareStatus.color = share.LastFailed ? new Color(1f, 0.55f, 0.45f) : UITheme.TextDim;
            // A white flash on the frame when the shutter fires.
            m_Flash = Mathf.MoveTowards(m_Flash, 0f, Time.deltaTime * 2.5f);
            m_Preview.Glow = new Color(1f, 0.95f, 0.85f, m_Flash);
            m_Preview.Apply();
        }

        /// <summary>Orange call-to-action look with a breathing glow; turns green while active.</summary>
        public static void StylePrimary(UIButton3D b)
        {
            b.BaseTop = UITheme.ActiveTop;
            b.BaseBottom = UITheme.ActiveBottom;
            b.AccentTop = new Color(0.55f, 1f, 0.6f, 0.98f);
            b.AccentBottom = new Color(0.16f, 0.62f, 0.3f, 0.98f);
            b.LabelColor = UITheme.TextDark;
            b.IconTint = UITheme.TextDark;
            b.Pulse = 0.55f;
        }

        void BuildFooter()
        {
            m_UndoButton = UIButton3D.Create(transform, "Undo", new Vector2(0.075f, 0.028f), "Undo", IconFactory.Get("undo"), 0.0105f, true);
            m_UndoButton.transform.localPosition = new Vector3(Width / 2f - 0.135f, -Height / 2f + 0.022f, 0f);
            m_UndoButton.OnClick = () => m_App.Undo();
            var fresh = UIButton3D.Create(transform, "NewPumpkin", new Vector2(0.075f, 0.028f), "New", IconFactory.Get("pumpkin"), 0.0105f, true);
            fresh.transform.localPosition = new Vector3(Width / 2f - 0.052f, -Height / 2f + 0.022f, 0f);
            fresh.OnClick = () => ShowTab(Tab.Library);
        }

        // ---- Library ---------------------------------------------------------------------------------

        const int k_CardsPerPage = 4;
        readonly List<UIButton3D> m_SavedCards = new List<UIButton3D>();
        readonly List<UIButton3D> m_ShowButtons = new List<UIButton3D>();
        readonly List<UIButton3D> m_KindButtons = new List<UIButton3D>();
        UIButton3D m_SaveButton, m_PrevPage, m_NextPage;
        TextMeshPro m_PageLabel;
        int m_LibPage;

        void BuildLibraryPage()
        {
            var page = Page(Tab.Library).transform;
            // A new pumpkin of each kind.
            // Each shows the real pumpkin (rendered from its model, all at one scale on one baseline);
            // a tinted outline stands in for the moment it takes to render them.
            var kinds = PumpkinVariety.All;
            const float gap = 0.005f;
            float bw = (Width - 0.028f - gap * (kinds.Length - 1)) / kinds.Length, bh = 0.072f;
            for (int i = 0; i < kinds.Length; i++)
            {
                var kind = kinds[i];
                var b = UIButton3D.Create(page, "New" + kind, new Vector2(bw, bh), PumpkinVariety.Name(kind), IconFactory.Get("pumpkin"), 0.0072f);
                b.transform.localPosition = new Vector3(-Width / 2f + 0.014f + bw / 2f + i * (bw + gap), 0.022f, 0f);
                b.Label.transform.localPosition = new Vector3(0f, -bh * 0.39f, -0.0015f);
                b.IconTint = PumpkinVariety.Swatch(kind);
                b.OnClick = () => m_App.NewPumpkin(kind);
                m_KindButtons.Add(b);
            }
            StartCoroutine(KindThumbnails.RenderAll((kind, tex) =>
            {
                int i = System.Array.IndexOf(kinds, kind);
                if (i < 0) return;
                var b = m_KindButtons[i];
                float w = b.Surface.Size.x, h = b.Surface.Size.y;
                float s = Mathf.Min(w * 1.02f, h * 0.8f);
                b.IconTint = Color.white;
                b.SetIcon(tex);
                b.Surface.IconRect = new Rect(0.5f - s / w / 2f, 1f - 0.02f - s / h, s / w, s / h);
                b.Surface.Apply();
            }));
            // Your saved pumpkins: tap one to carve it again; the eye shows it beside the station.
            float y = -0.062f, cw = 0.066f, ch = 0.062f;
            m_SaveButton = UIButton3D.Create(page, "Save", new Vector2(0.056f, ch), "Save", IconFactory.Get("save"), 0.009f);
            m_SaveButton.transform.localPosition = new Vector3(-Width / 2f + 0.014f + 0.028f, y, 0f);
            m_SaveButton.OnClick = () => { m_App.SaveCurrent(true); Flash("Saved", 2f); };
            float x0 = -Width / 2f + 0.014f + 0.056f + 0.008f + cw / 2f;
            for (int i = 0; i < k_CardsPerPage; i++)
            {
                int slot = i;
                var card = UIButton3D.Create(page, "Saved" + i, new Vector2(cw, ch), null, null);
                card.transform.localPosition = new Vector3(x0 + i * (cw + 0.006f), y, 0f);
                card.Surface.IconRect = new Rect(0.04f, 0.04f, 0.92f, 0.92f);
                card.IconTint = Color.white;
                card.OnClick = () => LoadSaved(slot);
                m_SavedCards.Add(card);
                var show = UIButton3D.Create(card.transform, "Show" + i, new Vector2(0.02f, 0.02f), null, IconFactory.Get("eye"));
                show.transform.localPosition = new Vector3(cw / 2f - 0.012f, ch / 2f - 0.012f, -0.005f);
                show.OnClick = () => ToggleShown(slot);
                m_ShowButtons.Add(show);
                // Delete this one (from the list, the displays and Spooky Hollow); Undo delete brings it back.
                var del = UIButton3D.Create(card.transform, "Delete" + i, new Vector2(0.02f, 0.02f), null, IconFactory.Get("trash"));
                del.transform.localPosition = new Vector3(-cw / 2f + 0.012f, ch / 2f - 0.012f, -0.005f);
                del.BaseTop = new Color(0.45f, 0.1f, 0.12f, 0.96f);
                del.BaseBottom = new Color(0.3f, 0.05f, 0.08f, 0.96f);
                del.GlowColor = new Color(1f, 0.35f, 0.3f);
                del.OnClick = () => DeleteSaved(slot);
                m_DeleteButtons.Add(del);
            }
            m_RestoreButton = UIButton3D.Create(page, "RestoreSaved", new Vector2(0.13f, 0.028f), "Undo delete", IconFactory.Get("undo"), 0.0098f, true);
            m_RestoreButton.transform.localPosition = new Vector3(-Width / 2f + 0.014f + 0.065f, -Height / 2f + 0.022f, 0f);
            StylePrimary(m_RestoreButton);
            m_RestoreButton.OnClick = () =>
            {
                if (PumpkinLibrary.Instance != null && PumpkinLibrary.Instance.Restore()) Flash("Pumpkin restored", 2.5f);
                m_RemovedAt = -100f;
                RefreshLibrary();
            };
            m_RestoreButton.gameObject.SetActive(false);
            // Paging through more than a row of pumpkins: straight back / next arrows, the page between.
            float pagerX = x0 + (k_CardsPerPage - 1) * (cw + 0.006f) / 2f, pagerY = y - ch / 2f - 0.017f;
            m_PrevPage = UIButton3D.Create(page, "PrevSaved", new Vector2(0.032f, 0.022f), null, IconFactory.Get("prev"));
            m_PrevPage.transform.localPosition = new Vector3(pagerX - 0.04f, pagerY, 0f);
            m_PrevPage.OnClick = () => { if (m_LibPage > 0) m_LibPage--; RefreshLibrary(); };
            m_NextPage = UIButton3D.Create(page, "NextSaved", new Vector2(0.032f, 0.022f), null, IconFactory.Get("next"));
            m_NextPage.transform.localPosition = new Vector3(pagerX + 0.04f, pagerY, 0f);
            m_NextPage.OnClick = () => { m_LibPage++; RefreshLibrary(); };
            m_PageLabel = UIText.Make(page, "", 0.0095f, UITheme.TextDim, false, TextAlignmentOptions.Center, 0.045f, false);
            m_PageLabel.transform.localPosition = new Vector3(pagerX, pagerY, 0f);
        }

        LibraryEntry SavedAt(int slot)
        {
            var lib = PumpkinLibrary.Instance;
            int i = m_LibPage * k_CardsPerPage + slot;
            return lib != null && i < lib.Entries.Count ? lib.Entries[i] : null;
        }

        void LoadSaved(int slot)
        {
            var e = SavedAt(slot);
            if (e != null) m_App.LoadPumpkin(e);
            RefreshLibrary();
        }

        readonly List<UIButton3D> m_DeleteButtons = new List<UIButton3D>();
        UIButton3D m_RestoreButton;
        float m_RemovedAt = -100f;
        const float k_RestoreFor = 30f;

        void DeleteSaved(int slot)
        {
            var e = SavedAt(slot);
            var lib = PumpkinLibrary.Instance;
            if (e == null || lib == null || e.Id == m_App.CurrentEntryId) return;
            lib.Remove(e);
            m_RemovedAt = Time.time;
            AudioDirector.Instance?.PlayUI(Sfx.Pop, 0.8f, 0.5f);
            Flash("Pumpkin deleted", 2.5f);
            RefreshLibrary();
        }

        void ToggleShown(int slot)
        {
            var e = SavedAt(slot);
            if (e != null) PumpkinLibrary.Instance.SetDisplayed(e, !e.Displayed);
        }

        public void RefreshLibrary()
        {
            var lib = PumpkinLibrary.Instance;
            if (lib == null || m_SavedCards.Count == 0) return;
            int pages = Mathf.Max(1, Mathf.CeilToInt(lib.Entries.Count / (float)k_CardsPerPage));
            if (m_LibPage >= pages) m_LibPage = pages - 1;
            bool paged = pages > 1;
            m_PrevPage.gameObject.SetActive(paged);
            m_NextPage.gameObject.SetActive(paged);
            m_PageLabel.gameObject.SetActive(paged);
            m_PrevPage.Interactable = m_LibPage > 0;
            m_NextPage.Interactable = m_LibPage < pages - 1;
            m_PageLabel.text = $"{m_LibPage + 1} / {pages}";
            for (int i = 0; i < m_SavedCards.Count; i++)
            {
                var e = SavedAt(i);
                var card = m_SavedCards[i];
                card.gameObject.SetActive(e != null);
                if (e == null) continue;
                var thumb = lib.Thumbnail(e);
                if (card.Surface.Icon != thumb) { card.Surface.Icon = thumb; card.Surface.IconColor = Color.white; card.Surface.Apply(); }
                card.SetToggled(e.Id == m_App.CurrentEntryId);
                m_ShowButtons[i].SetToggled(e.Displayed);
                m_ShowButtons[i].gameObject.SetActive(e.Id != m_App.CurrentEntryId);
                // The pumpkin on the turntable can't be deleted from under you.
                m_DeleteButtons[i].gameObject.SetActive(e.Id != m_App.CurrentEntryId);
            }
            if (m_RestoreButton != null) m_RestoreButton.gameObject.SetActive(lib.Removed != null && Time.time - m_RemovedAt < k_RestoreFor);
        }

        // ---- Behaviour -------------------------------------------------------------------------------

        public void ShowTab(Tab t)
        {
            m_Tab = t;
            foreach (var kv in m_Pages) kv.Value.SetActive(kv.Key == t);
            foreach (var kv in m_TabButtons) kv.Value.SetToggled(kv.Key == t);
            if (t == Tab.Stencils && !m_ThumbsBuilt) StartCoroutine(BuildThumbs());
            if (t == Tab.Library) RefreshLibrary();
            m_App.OnTabChanged(t);
            RefreshAll();
        }

        IEnumerator BuildThumbs()
        {
            m_ThumbsBuilt = true;
            var designs = StencilLibrary.All;
            for (int i = 0; i < designs.Count; i++)
            {
                var tex = StencilThumbnails.Get(designs[i]);
                var b = m_StencilCards[i];
                b.Surface.Icon = tex;
                b.Surface.IconColor = Color.white;
                b.Surface.IconRect = new Rect(0.12f, 0.24f, 0.76f, 0.72f);
                yield return null;
            }
        }

        void SelectTool(CarveTool t)
        {
            m_App.PickTool(t);
            RefreshCarve();
        }

        void SelectStencil(int idx)
        {
            m_SelectedStencil = idx;
            m_App.TransferStencil(StencilLibrary.All[idx]);
            RefreshStencils();
        }

        /// <summary>Shows <paramref name="hint"/> (English, or already translated) in the hint line for a while.</summary>
        public void Flash(string hint, float seconds)
        {
            m_HintOverride = hint;
            m_HintUntil = Time.time + seconds;
        }

        public void RefreshAll()
        {
            RefreshCarve();
            RefreshStencils();
            RefreshLight();
            RefreshWorld();
        }

        void RefreshCarve()
        {
            var c = m_App.Carving;
            if (c == null) return;
            for (int i = 0; i < m_ToolButtons.Count; i++) m_ToolButtons[i].SetToggled(CarveTools.All[i].Id == c.Tool);
            for (int i = 0; i < m_SizeButtons.Count; i++) m_SizeButtons[i].SetToggled(Mathf.Abs(c.SizeScale - CarveTools.Sizes[i]) < 0.01f);
            for (int i = 0; i < m_DepthButtons.Count; i++)
                m_DepthButtons[i].SetToggled(i == 3 ? c.GougeFree : !c.GougeFree && Mathf.Abs(c.GougeDepth - k_DepthPresets[i]) < 0.05f);
            bool letters = c.StampText.Length > 0;
            for (int i = 0; i < m_StampButtons.Count; i++) m_StampButtons[i].SetToggled(!letters && (int)c.Stamp == i);
            m_LettersButton.SetToggled(letters);
            m_LettersButton.SetLabel(letters ? (c.StampText.Length > 4 ? c.StampText.Substring(0, 4) + "…" : c.StampText) : "ABC");
            m_DepthRow.SetActive(c.Tool == CarveTool.Gouge);
            m_StampRow.SetActive(c.Tool == CarveTool.Stamp);
            m_StampModeRow.SetActive(c.Tool == CarveTool.Stamp);
            m_InkStampButton.SetToggled(c.StampMode == StampMode.Ink);
            m_CutStampButton.SetToggled(c.StampMode == StampMode.Cut);
            m_ClearInkButton.gameObject.SetActive(c.Tool == CarveTool.Marker || c.Tool == CarveTool.Eraser);
            m_FingertipButton.SetToggled(c.FingertipTools);
            m_ReturnButton.gameObject.SetActive(!c.FingertipTools);
        }

        void RefreshStencils()
        {
            for (int i = 0; i < m_PhotoCards.Count; i++) m_PhotoCards[i].SetToggled(i == m_PhotoPick && m_App.Photo != null);
            if (m_PhotoButton2 != null) m_PhotoButton2.Interactable = !m_PhotoWorking && (m_App.Auto == null || !m_App.Auto.Running);
            for (int i = 0; i < m_StencilCards.Count; i++) m_StencilCards[i].SetToggled(i == m_SelectedStencil);
            bool hasPattern = m_App.Auto != null && (m_App.Auto.Transferred != null || (m_App.Photo != null && m_App.Photo.Carves));
            m_AutoButton.Interactable = hasPattern && !m_App.Auto.Running;
            m_ClearButton.Interactable = hasPattern && !m_App.Auto.Running;
            m_RotateButton.Interactable = (m_SelectedStencil >= 0 || m_App.Photo != null) && !m_App.Auto.Running;
            m_RotateRightButton.Interactable = m_RotateButton.Interactable;
            m_ClearButton.Interactable = (hasPattern || m_App.Photo != null) && !m_App.Auto.Running;
            if (m_App.Auto != null && m_App.Auto.Running)
            {
                m_AutoButton.Interactable = true;
                m_AutoButton.SetLabel("Finish now");
            }
            else m_AutoButton.SetLabel("Auto-Carve!");
        }

        void RefreshLight()
        {
            var p = m_App.Bench != null ? m_App.Bench.Pumpkin : null;
            bool lit = p != null && p.Candle.Lit;
            m_LightButton.SetLabel(lit ? "Blow it out" : "Light it up!");
            m_LightButton.SetToggled(lit);
            for (int i = 0; i < m_FlameButtons.Count; i++) m_FlameButtons[i].SetToggled(p != null && (int)p.Candle.Style == i);
            m_NightButton.SetToggled(m_App.Environment != null && m_App.Environment.Night);
            m_MusicButton.SetToggled(AudioDirector.Instance != null && AudioDirector.Instance.MusicOn);
            m_SoundsButton.SetToggled(AudioDirector.Instance != null && AudioDirector.Instance.SoundsOn);
        }

        void RefreshWorld()
        {
            var env = m_App.Environment;
            if (env == null) return;
            m_RoomButton.SetToggled(env.Mode == WorldMode.Passthrough);
            m_HollowButton.SetToggled(env.Mode == WorldMode.Immersive);
            m_DecorButton.SetToggled(env.Decorations);
            m_SpiderButton.SetToggled(env.Spiders);
            m_WorldNightButton.SetToggled(env.Night);
            m_LangButton.SetLabel(LanguageLabel());
            bool placing = m_App.Placement != null && m_App.Placement.Active;
            m_PlaceButton.SetToggled(placing);
            m_PlaceButton.SetLabel(!placing ? "Place on a real surface"
                : m_App.OnDevice ? "Pinch a surface to drop it  ·  tap here to cancel" : "Click a surface to drop it  ·  click here to cancel");
            // Keep inviting until the station has been put somewhere on purpose.
            m_PlaceButton.Pulse = placing || m_App.Bench.PlacedByUser ? 0.2f : 0.6f;
        }

        void Update()
        {
            // Hint line.
            string hint = Loc.Tr(Time.time < m_HintUntil ? m_HintOverride : m_App.ContextHint());
            if (m_Hint.text != hint) m_Hint.text = hint;
            m_UndoButton.Interactable = m_App.Carving != null && m_App.Carving.Target != null && m_App.Carving.Target.Canvas.CanUndo;

            // Spin the selected tool's mini model.
            if (m_Tab == Tab.Carve && m_App.Carving != null)
            {
                int sel = CarveTools.IndexOf(m_App.Carving.Tool);
                for (int i = 0; i < m_ToolModels.Count; i++)
                {
                    var t = m_ToolModels[i].transform;
                    var baseRot = CarveTools.All[i].Id == CarveTool.Stamp ? Quaternion.identity
                        : Quaternion.LookRotation(new Vector3(1f, 1f, 0f).normalized, new Vector3(-1f, 1f, 0f).normalized);
                    float wobble = i == sel ? Mathf.Sin(Time.time * 3f) * 18f : 0f;
                    t.localRotation = Quaternion.Euler(0f, wobble, 0f) * baseRot;
                }
            }
            if (m_Tab != Tab.Share) RefreshAll();
            if (m_Tab == Tab.Library && m_RestoreButton != null && m_RestoreButton.gameObject.activeSelf && Time.time - m_RemovedAt >= k_RestoreFor) RefreshLibrary();
            if (m_Tab == Tab.Share) RefreshShare();

            FollowStation();
        }

        // ---- Placement next to the station ---------------------------------------------------------------

        public void Recenter(bool instant)
        {
            ComputeTarget();
            if (instant)
            {
                transform.SetPositionAndRotation(m_TargetPos, m_TargetRot);
                m_Placed = true;
            }
        }

        void ComputeTarget()
        {
            var head = m_App.Head.transform.position;
            var station = m_App.Bench.PumpkinCenter;
            var f = station - head;
            f.y = 0f;
            if (f.sqrMagnitude < 1e-4f) f = m_App.Head.transform.forward;
            f.Normalize();
            var right = Vector3.Cross(Vector3.up, f);
            // On the right, beside the tools: a little behind the tray and above it, so one glance
            // to the right takes in the panel and the tools together, and reaching for a tool on the
            // tray doesn't brush the panel.
            var pos = station + right * 0.42f + f * 0.06f;
            float tray = m_App.Bench.Turntable.position.y + Workbench.TurntableHeight + 0.03f;
            float want = tray + 0.08f + Height / 2f, cap = head.y - 0.1f;
            pos.y = Mathf.Min(want, cap);
            // Seated low (or a tall table): rather than sink over the tray, the panel stands back
            // behind it.
            if (want > cap) pos += f * Mathf.Min((want - cap) * 1.6f, 0.25f);
            m_StationY = station.y;
            var look = pos - head;
            m_TargetPos = pos;
            m_TargetRot = Quaternion.LookRotation(look.normalized, Vector3.up);
            m_LastHead = head;
        }

        void FollowStation()
        {
            if (m_App.Head == null || m_App.Bench == null) return;
            var head = m_App.Head.transform.position;
            if (!m_Placed) Recenter(true);
            // Lazy follow: re-target when you walk around or the station moves.
            var station = m_App.Bench.PumpkinCenter;
            if ((head - m_LastHead).magnitude > 0.6f || Vector3.Distance(m_TargetPos, station) > 0.9f || m_App.Placement.Active
                || Mathf.Abs(station.y - m_StationY) > 0.02f)
                ComputeTarget();
            float k = MathUtil.Damp(4f, Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, m_TargetPos, k);
            transform.rotation = Quaternion.Slerp(transform.rotation, m_TargetRot, k);
        }

        // ---- Autopilot hooks -------------------------------------------------------------------------------

        public UIButton3D TabButton(Tab t) => m_TabButtons[t];
        public UIButton3D ToolButton(CarveTool t) => m_ToolButtons[CarveTools.IndexOf(t)];
        public UIButton3D LightButton => m_LightButton;
        public UIButton3D AutoButton => m_AutoButton;
        public UIButton3D WorldNightButton => m_WorldNightButton;
        public IReadOnlyList<UIButton3D> FlameButtons => m_FlameButtons;
        public UIButton3D PhotoButton => m_PhotoButton;
        public UIButton3D GifButton => m_GifButton;
        public UIButton3D ModelButton => m_ModelButton;
        public UIButton3D LanguageButton => m_LangButton;
        /// <summary>The Library tab's new-pumpkin buttons, in PumpkinVariety.All order.</summary>
        public IReadOnlyList<UIButton3D> KindButtons => m_KindButtons;
        public UIButton3D SaveButton => m_SaveButton;
        /// <summary>The eye toggles on the Library tab's saved-pumpkin cards (show beside the station).</summary>
        public IReadOnlyList<UIButton3D> ShowButtons => m_ShowButtons;
        public UIButton3D RotateStencilButton => m_RotateButton;
        public UIButton3D PastePhotoButton => m_PhotoButton2;
        public Transform SharePreview => m_Preview.transform;
        /// <summary>How far the model preview has turned past face-on (degrees, 0..360).</summary>
        public float ModelPreviewTurn => Mathf.Repeat((Time.time - m_ModelShownAt) * k_ModelSpin - k_ModelLead, 360f);
    }
}
