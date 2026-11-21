using System;
using System.Collections.Generic;
using UnityEngine;

namespace PumpkinCarving
{
    public enum Language { English, ChineseSimplified }

    /// <summary>
    /// UI strings in English and Simplified Chinese. The English text is the key, so call sites stay
    /// readable; anything without a translation falls back to English.
    /// Language: the World tab's toggle (remembered), else <c>-lang zh|en</c> / intent extra
    /// <c>lang</c>, else the headset's system language.
    /// </summary>
    public static class Loc
    {
        const string k_PrefKey = "PumpkinCarving.Language";

        static Language s_Current;
        static bool s_Init;
        static readonly List<(UnityEngine.Object owner, Action apply)> s_Listeners = new List<(UnityEngine.Object, Action)>();

        public static Language Current
        {
            get { Init(); return s_Current; }
        }

        public static bool Chinese => Current == Language.ChineseSimplified;

        public static string Tr(string en)
        {
            if (string.IsNullOrEmpty(en) || !Chinese) return en;
            return k_Zh.TryGetValue(en, out var zh) ? zh : en;
        }

        public static string Format(string en, params object[] args) => string.Format(Tr(en), args);

        public static void Set(Language lang, bool remember = true)
        {
            Init();
            if (remember)
            {
                PlayerPrefs.SetString(k_PrefKey, lang == Language.ChineseSimplified ? "zh" : "en");
                PlayerPrefs.Save();
            }
            if (s_Current == lang) return;
            s_Current = lang;
            Debug.Log("[Loc] Language: " + lang);
            for (int i = s_Listeners.Count - 1; i >= 0; i--)
            {
                if (s_Listeners[i].owner == null) s_Listeners.RemoveAt(i);
                else s_Listeners[i].apply();
            }
        }

        /// <summary>Re-applies <paramref name="apply"/> whenever the language changes, while <paramref name="owner"/> lives.</summary>
        public static void OnChanged(UnityEngine.Object owner, Action apply) => s_Listeners.Add((owner, apply));

        static void Init()
        {
            if (s_Init) return;
            s_Init = true;
            string forced = LaunchOverride();
            string saved = PlayerPrefs.GetString(k_PrefKey, "");
            string pick = !string.IsNullOrEmpty(forced) ? forced : saved;
            if (pick == "zh") s_Current = Language.ChineseSimplified;
            else if (pick == "en") s_Current = Language.English;
            else
            {
                var sys = Application.systemLanguage;
                s_Current = sys == SystemLanguage.ChineseSimplified || sys == SystemLanguage.Chinese || sys == SystemLanguage.ChineseTraditional
                    ? Language.ChineseSimplified : Language.English;
            }
            Debug.Log($"[Loc] Language: {s_Current} (system={Application.systemLanguage}, saved='{saved}', launch='{forced}')");
        }

        static string LaunchOverride()
        {
            string lang = null;
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == "-lang") lang = args[i + 1];
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var intent = activity.Call<AndroidJavaObject>("getIntent"))
                {
                    var extra = intent.Call<string>("getStringExtra", "lang");
                    if (!string.IsNullOrEmpty(extra)) lang = extra;
                }
            }
            catch (Exception e) { Debug.LogWarning("[Loc] intent read failed: " + e.Message); }
#endif
            if (string.IsNullOrEmpty(lang)) return null;
            lang = lang.ToLowerInvariant();
            return lang.StartsWith("zh") ? "zh" : lang.StartsWith("en") ? "en" : null;
        }

        /// <summary>Every Chinese string, for baking the CJK font subset.</summary>
        public static IEnumerable<string> AllChinese => k_Zh.Values;

        static readonly Dictionary<string, string> k_Zh = new Dictionary<string, string>
        {
            // Panel chrome and tabs
            { "Carve-o'-Lantern", "南瓜灯工坊" },
            { "Carve", "雕刻" },
            { "Stencils", "图案" },
            { "Light", "点灯" },
            { "World", "场景" },
            { "Undo", "撤销" },
            { "New", "新南瓜" },

            // Carve tab
            { "Knife", "刻刀" },
            { "Gouge", "刮刀" },
            { "Etcher", "刻线刀" },
            { "Drill", "打孔器" },
            { "Stamps", "切模" },
            { "Regrow", "复原" },
            { "S", "小" },
            { "M", "中" },
            { "L", "大" },
            { "Shallow", "浅" },
            { "Medium", "中" },
            { "Deep", "深" },
            { "Open Carve to use tools", "打开“雕刻”页使用工具" },

            // Stencils tab
            { "Classic Jack", "经典南瓜脸" },
            { "Fright Night", "惊魂夜" },
            { "Boo!", "小幽灵" },
            { "Witch's Moon", "女巫之月" },
            { "Bat Swarm", "蝙蝠群" },
            { "Black Cat", "黑猫" },
            { "Grinning Skull", "咧嘴骷髅" },
            { "Spider's Web", "蜘蛛网" },
            { "Auto-Carve!", "自动雕刻！" },
            { "Finish now", "立即完成" },

            // Light tab
            { "Light it up!", "点亮它！" },
            { "Blow it out", "吹灭蜡烛" },
            { "Classic", "经典" },
            { "Ghostly", "幽灵" },
            { "Witchy", "女巫" },
            { "Blood", "血月" },
            { "Spirit", "鬼火" },
            { "Night", "夜晚" },
            { "Music", "音乐" },
            { "Sounds", "音效" },

            // World tab
            { "Place on a real surface", "放到真实的桌面或地面上" },
            { "Pinch a surface to drop it  ·  tap here to cancel", "看向平面并捏合即可放下  ·  点这里取消" },
            { "Click a surface to drop it  ·  click here to cancel", "点击平面即可放下  ·  点这里取消" },
            { "Your Room", "你的房间" },
            { "Spooky Hollow", "幽灵谷" },
            { "Spooks", "万圣装饰" },

            // Station handle and placement
            { "Place on a surface", "放到平面上" },
            { "Too far away", "太远了" },
            { "Too high", "太高了" },

            // Flow messages and context hints
            { "Getting your pumpkin ready...", "正在准备你的南瓜……" },

            // Share tab
            { "Share", "分享" },
            { "Snap a photo", "拍张照片" },
            { "360° spin GIF", "360° 旋转动图" },
            { "3D model (GLB)", "3D 模型 (GLB)" },
            { "Say cheese!", "说“茄子”！" },
            { "Photo saved to {0}", "照片已保存到 {0}" },
            { "Filming a spin... {0}", "正在拍摄旋转动画…… {0}" },
            { "Making the GIF... {0}", "正在生成动图…… {0}" },
            { "GIF saved to {0}", "动图已保存到 {0}" },
            { "Sculpting a 3D model...", "正在生成 3D 模型……" },
            { "Model saved to {0} ({1})", "模型已保存到 {0}（{1}）" },
            { "Couldn't save: {0}", "保存失败：{0}" },

            // Tools, library, photo designs, world toggles
            { "Marker", "记号笔" },
            { "Fingertip", "指尖" },
            { "Tidy up", "收起工具" },
            { "Clear ink", "擦除笔迹" },
            { "Library", "收藏" },
            { "Save", "保存" },
            { "Saved", "已保存" },
            { "Tall", "高瘦" },
            { "Cinderella", "灰姑娘" },
            { "Ghost", "白幽灵" },
            { "Blue", "蓝灰" },
            { "Warty", "疙瘩" },
            { "Mini", "迷你" },
            { "Photo", "照片" },
            { "Glow", "光影" },
            { "Silhouette", "剪影" },
            { "Outline", "轮廓" },
            { "Spiders", "蜘蛛" },
            { "Move", "移动" },
            { "Some sensors are off. Allow them in Settings.", "部分传感器已关闭，可在设置中开启。" },
            { "Pinch a table or the floor", "捏合选择桌面或地面" },
            { "Click a table or the floor", "点击桌面或地面" },
            { "Couldn't open that photo", "无法打开这张照片" },

            // 1.2: eraser, free gouge, letter stamps, deleting saved pumpkins
            { "Eraser", "橡皮擦" },
            { "Free", "自由" },
            { "Stamp ink", "印出墨线" },
            { "Cut", "直接切" },
            { "Clear", "清空" },
            { "Use word", "使用文字" },
            { "space", "空格" },
            { "Press the stamp onto the pumpkin", "把切模按在南瓜上" },
            { "Making designs…", "正在生成图案……" },
            { "Undo delete", "撤销删除" },
            { "Pumpkin deleted", "南瓜已删除" },
            { "Pumpkin restored", "南瓜已恢复" },
            { "Controllers: point, then pull the trigger", "手柄：指向按钮，再扣扳机" },
            { "Hands: look at a button and pinch", "手势：看向按钮并捏合" },
        };
    }
}
