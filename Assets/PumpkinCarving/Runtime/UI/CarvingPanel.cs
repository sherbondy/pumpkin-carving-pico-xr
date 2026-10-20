using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>
    /// The floating "Carving Kit" next to the pumpkin. Four tabs:
    ///   Carve    – tools, size/depth, stamp shapes, spin
    ///   Stencils – classic patterns: transfer onto the pumpkin, then auto-carve or trace by hand
    ///   Light    – light / blow out the candle, flame colours, night mode, music
    ///   World    – your room vs. Spooky Hollow, night relight, decorations, placement, language
    /// Every control works by fingertip poke, eye gaze + pinch, controller ray or mouse.
    /// Text is written in English and shown through <see cref="Loc"/>.
    /// </summary>
    public sealed class CarvingPanel : MonoBehaviour
    {
        public const float Width = 0.40f, Height = 0.33f;
        public enum Tab { Carve, Stencils, Light, World }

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
        UIButton3D m_LightButton, m_NightButton, m_WorldNightButton, m_MusicButton, m_RoomButton, m_HollowButton, m_DecorButton, m_LangButton, m_PlaceButton, m_AutoButton, m_ClearButton, m_UndoButton;
        TextMeshPro m_Hint, m_SizeLabel, m_DepthLabel, m_StencilStatus;
        string m_HintOverride;
        float m_HintUntil;
        Vector3 m_TargetPos;
        Quaternion m_TargetRot;
        Vector3 m_LastHead;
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
            bg.Apply();
            bg.transform.localPosition = new Vector3(0, 0, 0.004f);
            var col = bg.gameObject.AddComponent<BoxCollider>();
            col.size = new Vector3(Width, Height, 0.004f);

            var title = UIText.Make(transform, "Carve-o'-Lantern", 0.021f, UITheme.Orange, true, TextAlignmentOptions.Left, 0.24f);
            title.enableWordWrapping = false;
            title.transform.localPosition = new Vector3(-Width / 2f + 0.014f + 0.12f, Height / 2f - 0.03f, 0f);
            title.outlineWidth = 0.15f;
            title.outlineColor = new Color32(40, 8, 0, 255);
            var subtitle = UIText.Make(transform, "Halloween Pumpkin Studio", 0.0085f, UITheme.TextDim, false, TextAlignmentOptions.Left, 0.2f);
            subtitle.transform.localPosition = new Vector3(-Width / 2f + 0.014f + 0.1f, Height / 2f - 0.054f, 0f);

            m_Hint = UIText.Make(transform, "", 0.0085f, UITheme.Text, false, TextAlignmentOptions.Right, 0.17f);
            m_Hint.transform.localPosition = new Vector3(Width / 2f - 0.095f, Height / 2f - 0.036f, 0f);
            m_Hint.enableWordWrapping = true;
            m_Hint.rectTransform.sizeDelta = new Vector2(0.17f, 0.04f);

            // Tabs
            var tabs = new[] { (Tab.Carve, "Carve", "pumpkin"), (Tab.Stencils, "Stencils", "sparkle"), (Tab.Light, "Light", "flame"), (Tab.World, "World", "portal") };
            float tabW = 0.088f, tabY = Height / 2f - 0.088f;
            for (int i = 0; i < tabs.Length; i++)
            {
                var (tab, label, icon) = tabs[i];
                var b = UIButton3D.Create(transform, label, new Vector2(tabW, 0.028f), label, IconFactory.Get(icon), 0.011f, true);
                b.transform.localPosition = new Vector3(-Width / 2f + 0.012f + tabW / 2f + i * (tabW + 0.006f), tabY, 0f);
                b.OnClick = () => ShowTab(tab);
                m_TabButtons[tab] = b;
            }

            BuildCarvePage();
            BuildStencilPage();
            BuildLightPage();
            BuildWorldPage();
            BuildFooter();
            ShowTab(Tab.Carve);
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

        void BuildCarvePage()
        {
            var page = Page(Tab.Carve).transform;
            float bw = 0.058f, bh = 0.07f, y = 0.018f;
            for (int i = 0; i < CarveTools.All.Length; i++)
            {
                var spec = CarveTools.All[i];
                var b = UIButton3D.Create(page, spec.Name, new Vector2(bw, bh), spec.Name, null, 0.0095f);
                b.transform.localPosition = new Vector3(-Width / 2f + 0.014f + bw / 2f + i * (bw + 0.006f), y, 0f);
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
                    model.transform.localScale = Vector3.one * 0.72f;
                }
                else
                {
                    model.transform.localPosition = new Vector3(0.017f, 0.028f, -0.008f);
                    model.transform.localRotation = Quaternion.LookRotation(new Vector3(1f, 1f, 0f).normalized, new Vector3(-1f, 1f, 0f).normalized);
                    model.transform.localScale = Vector3.one * 0.29f;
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
            m_SizeLabel = SmallLabel(page, "Size", -Width / 2f + 0.016f, rowY, 0.04f);
            string[] sizes = { "S", "M", "L" };
            float[] scales = { 0.65f, 1f, 1.6f };
            for (int i = 0; i < 3; i++)
            {
                var b = UIButton3D.Create(page, "Size" + sizes[i], new Vector2(0.03f, 0.026f), sizes[i], null, 0.011f);
                b.transform.localPosition = new Vector3(-Width / 2f + 0.07f + i * 0.034f, rowY, 0f);
                float s = scales[i];
                int idx = i;
                b.OnClick = () => { m_App.Carving.SizeScale = s; RefreshCarve(); };
                m_SizeButtons.Add(b);
            }

            m_DepthRow = new GameObject("DepthRow");
            m_DepthRow.transform.SetParent(page, false);
            m_DepthLabel = SmallLabel(m_DepthRow.transform, "Depth", -0.02f, rowY, 0.045f);
            string[] depths = { "Shallow", "Medium", "Deep" };
            float[] dv = { 0.35f, 0.6f, 0.82f };
            for (int i = 0; i < 3; i++)
            {
                var b = UIButton3D.Create(m_DepthRow.transform, depths[i], new Vector2(0.046f, 0.026f), depths[i], null, 0.0085f);
                b.transform.localPosition = new Vector3(0.05f + i * 0.05f, rowY, 0f);
                float d = dv[i];
                b.OnClick = () => { m_App.Carving.GougeDepth = d; RefreshCarve(); };
                m_DepthButtons.Add(b);
            }

            m_StampRow = new GameObject("StampRow");
            m_StampRow.transform.SetParent(page, false);
            string[] stampIcons = { "sparkle", "moon", "bat", "heart", "ghost", "sparkle" };
            for (int i = 0; i < CarveTools.StampNames.Length; i++)
            {
                var shape = (StampShape)i;
                var icon = StampIcon(shape);
                var b = UIButton3D.Create(m_StampRow.transform, CarveTools.StampNames[i], new Vector2(0.028f, 0.028f), null, icon);
                b.transform.localPosition = new Vector3(-0.012f + i * 0.032f, rowY, 0f);
                b.OnClick = () => { m_App.Carving.SelectStamp(shape); RefreshCarve(); };
                m_StampButtons.Add(b);
            }

            // Spin the turntable.
            var spinL = UIButton3D.Create(page, "SpinLeft", new Vector2(0.075f, 0.026f), "Spin", IconFactory.Get("spinL"), 0.0095f, true);
            spinL.transform.localPosition = new Vector3(-Width / 2f + 0.054f, -0.096f, 0f);
            spinL.OnClick = () => m_App.Bench.Nudge(-140f);
            var spinR = UIButton3D.Create(page, "SpinRight", new Vector2(0.075f, 0.026f), "Spin", IconFactory.Get("spinR"), 0.0095f, true, true);
            spinR.transform.localPosition = new Vector3(-Width / 2f + 0.135f, -0.096f, 0f);
            spinR.OnClick = () => m_App.Bench.Nudge(140f);
            var tip = UIText.Make(page, "Grab the wooden turntable to spin it", 0.0078f, UITheme.TextDim, false, TextAlignmentOptions.CaplineLeft, 0.2f);
            tip.transform.localPosition = new Vector3(0.085f, -0.096f, 0f);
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
            m_AutoButton = UIButton3D.Create(page, "AutoCarve", new Vector2(0.112f, 0.03f), "Auto-Carve!", IconFactory.Get("sparkle"), 0.011f, true);
            m_AutoButton.transform.localPosition = new Vector3(-Width / 2f + 0.014f + 0.056f, -Height / 2f + 0.022f, 0f);
            m_AutoButton.OnClick = () => m_App.AutoCarveCurrent();
            m_ClearButton = UIButton3D.Create(page, "ClearPattern", new Vector2(0.082f, 0.03f), "Clear marks", null, 0.0095f);
            m_ClearButton.transform.localPosition = new Vector3(-Width / 2f + 0.014f + 0.112f + 0.008f + 0.041f, -Height / 2f + 0.022f, 0f);
            m_ClearButton.OnClick = () => m_App.ClearPattern();
            m_StencilStatus = UIText.Make(page, "Pick a pattern to transfer it onto your pumpkin.", 0.0085f, UITheme.TextDim, false, TextAlignmentOptions.Left, 0.37f);
            m_StencilStatus.transform.localPosition = new Vector3(-Width / 2f + 0.014f + 0.185f, -0.106f, 0f);
        }

        void BuildLightPage()
        {
            var page = Page(Tab.Light).transform;
            m_LightButton = UIButton3D.Create(page, "LightUp", new Vector2(0.17f, 0.075f), "Light it up!", IconFactory.Get("flame"), 0.014f);
            m_LightButton.transform.localPosition = new Vector3(-Width / 2f + 0.1f, 0.004f, 0f);
            m_LightButton.OnClick = () => m_App.ToggleCandle();

            SmallLabel(page, "Flame colour", 0.0f, 0.036f, 0.1f);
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
                b.OnClick = () => { m_App.SetFlameStyle(st); RefreshLight(); };
                m_FlameButtons.Add(b);
                var lbl = UIText.Make(page, names[i], 0.0068f, UITheme.TextDim, false, TextAlignmentOptions.Center, 0.04f);
                lbl.transform.localPosition = new Vector3(0.015f + i * 0.038f, -0.025f, 0f);
            }

            m_NightButton = UIButton3D.Create(page, "Night", new Vector2(0.11f, 0.034f), "Night", IconFactory.Get("moon"), 0.011f, true);
            m_NightButton.transform.localPosition = new Vector3(-Width / 2f + 0.07f, -0.075f, 0f);
            m_NightButton.OnClick = () => m_App.ToggleNight();
            m_MusicButton = UIButton3D.Create(page, "Music", new Vector2(0.11f, 0.034f), "Music", IconFactory.Get("music"), 0.011f, true);
            m_MusicButton.transform.localPosition = new Vector3(-Width / 2f + 0.19f, -0.075f, 0f);
            m_MusicButton.OnClick = () => { var a = AudioDirector.Instance; if (a != null) { a.MusicOn = !a.MusicOn; } RefreshLight(); };
            var tip = UIText.Make(page, "Lighting it carves a lid, drops in a candle and brings on the night. Watch the shadows it throws!", 0.0078f, UITheme.TextDim, false, TextAlignmentOptions.Left, 0.135f);
            tip.transform.localPosition = new Vector3(0.128f, -0.075f, 0f);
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
            m_DecorButton = UIButton3D.Create(page, "Decor", new Vector2(third, 0.03f), "Spooks", IconFactory.Get("bat"), 0.0105f, true);
            m_DecorButton.transform.localPosition = new Vector3(left + third / 2f, -0.078f, 0f);
            m_DecorButton.OnClick = () => m_App.Environment.SetDecorations(!m_App.Environment.Decorations);
            m_WorldNightButton = UIButton3D.Create(page, "WorldNight", new Vector2(third, 0.03f), "Night", IconFactory.Get("moon"), 0.0105f, true);
            m_WorldNightButton.transform.localPosition = new Vector3(0f, -0.078f, 0f);
            m_WorldNightButton.OnClick = () => m_App.ToggleNight();
            // Named in the language it switches to, so it's findable whichever one you can read.
            m_LangButton = UIButton3D.Create(page, "Language", new Vector2(third, 0.03f), LanguageLabel(), IconFactory.Get("globe"), 0.0105f, true);
            m_LangButton.transform.localPosition = new Vector3(-left - third / 2f, -0.078f, 0f);
            m_LangButton.OnClick = () => Loc.Set(Loc.Chinese ? Language.English : Language.ChineseSimplified);

            var tip = UIText.Make(page, "Set your pumpkin on a real table or the floor, relight your room for Halloween night, or step through the portal into Spooky Hollow.", 0.0078f, UITheme.TextDim, false, TextAlignmentOptions.Left, inner);
            tip.transform.localPosition = new Vector3(0f, -0.11f, 0f);
        }

        static string LanguageLabel() => Loc.Chinese ? "English" : "中文";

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
            fresh.OnClick = () => m_App.NewPumpkin();
        }

        // ---- Behaviour -------------------------------------------------------------------------------

        public void ShowTab(Tab t)
        {
            m_Tab = t;
            foreach (var kv in m_Pages) kv.Value.SetActive(kv.Key == t);
            foreach (var kv in m_TabButtons) kv.Value.SetToggled(kv.Key == t);
            if (t == Tab.Stencils && !m_ThumbsBuilt) StartCoroutine(BuildThumbs());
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
            m_App.Carving.SelectTool(t);
            Flash(CarveTools.Get(t).Hint, 5f);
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
            for (int i = 0; i < m_ToolButtons.Count; i++) m_ToolButtons[i].SetToggled((int)c.Tool == i);
            float[] scales = { 0.65f, 1f, 1.6f };
            for (int i = 0; i < m_SizeButtons.Count; i++) m_SizeButtons[i].SetToggled(Mathf.Abs(c.SizeScale - scales[i]) < 0.01f);
            float[] dv = { 0.35f, 0.6f, 0.82f };
            for (int i = 0; i < m_DepthButtons.Count; i++) m_DepthButtons[i].SetToggled(Mathf.Abs(c.GougeDepth - dv[i]) < 0.05f);
            for (int i = 0; i < m_StampButtons.Count; i++) m_StampButtons[i].SetToggled((int)c.Stamp == i);
            m_DepthRow.SetActive(c.Tool == CarveTool.Gouge);
            m_StampRow.SetActive(c.Tool == CarveTool.Stamp);
        }

        void RefreshStencils()
        {
            for (int i = 0; i < m_StencilCards.Count; i++) m_StencilCards[i].SetToggled(i == m_SelectedStencil);
            bool hasPattern = m_App.Auto != null && m_App.Auto.Transferred != null;
            m_AutoButton.Interactable = hasPattern && !m_App.Auto.Running;
            m_ClearButton.Interactable = hasPattern && !m_App.Auto.Running;
            if (m_StencilStatus != null)
            {
                m_StencilStatus.text = Loc.Tr(m_App.Auto != null && m_App.Auto.Running ? "Carving... tap Auto-Carve again to finish instantly." :
                    hasPattern ? "Pattern transferred! Auto-Carve it, or trace the dots with the Knife on the Carve tab." :
                    "Pick a pattern to transfer it onto your pumpkin.");
            }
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
        }

        void RefreshWorld()
        {
            var env = m_App.Environment;
            if (env == null) return;
            m_RoomButton.SetToggled(env.Mode == WorldMode.Passthrough);
            m_HollowButton.SetToggled(env.Mode == WorldMode.Immersive);
            m_DecorButton.SetToggled(env.Decorations);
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
                int sel = (int)m_App.Carving.Tool;
                for (int i = 0; i < m_ToolModels.Count; i++)
                {
                    var t = m_ToolModels[i].transform;
                    var baseRot = i == (int)CarveTool.Stamp ? Quaternion.identity
                        : Quaternion.LookRotation(new Vector3(1f, 1f, 0f).normalized, new Vector3(-1f, 1f, 0f).normalized);
                    float wobble = i == sel ? Mathf.Sin(Time.time * 3f) * 18f : 0f;
                    t.localRotation = Quaternion.Euler(0f, wobble, 0f) * baseRot;
                }
            }
            if (m_Tab == Tab.Stencils || m_Tab == Tab.Light || m_Tab == Tab.World) RefreshAll();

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
            var pos = station - right * 0.43f - f * 0.1f;
            pos.y = Mathf.Clamp(station.y + 0.08f, 0.8f, head.y - 0.12f);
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
            if ((head - m_LastHead).magnitude > 0.6f || Vector3.Distance(m_TargetPos, station) > 0.9f || m_App.Placement.Active)
                ComputeTarget();
            float k = MathUtil.Damp(4f, Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, m_TargetPos, k);
            transform.rotation = Quaternion.Slerp(transform.rotation, m_TargetRot, k);
        }

        // ---- Autopilot hooks -------------------------------------------------------------------------------

        public UIButton3D TabButton(Tab t) => m_TabButtons[t];
        public UIButton3D ToolButton(CarveTool t) => m_ToolButtons[(int)t];
        public UIButton3D LightButton => m_LightButton;
        public UIButton3D AutoButton => m_AutoButton;
        public UIButton3D WorldNightButton => m_WorldNightButton;
    }
}
