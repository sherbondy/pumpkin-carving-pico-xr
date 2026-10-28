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
            { "Halloween Pumpkin Studio", "万圣节南瓜雕刻工作室" },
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
            { "Cut all the way through. Close a shape and it pops out!", "完全刻穿。把图形围起来，它就会掉出来！" },
            { "Scoop the flesh thin so light glows through.", "把果肉刮薄，让烛光透出来。" },
            { "Peel the skin for delicate glowing lines.", "削去表皮，刻出精致的发光线条。" },
            { "Pop perfect round holes. Tap to drill.", "打出完美的圆孔，点一下就能钻。" },
            { "Press a cookie-cutter shape right through.", "像饼干模具一样，一下压穿出图形。" },
            { "A little magic to heal mistakes.", "一点小魔法，修补失误。" },
            { "Size", "大小" },
            { "S", "小" },
            { "M", "中" },
            { "L", "大" },
            { "Depth", "深度" },
            { "Shallow", "浅" },
            { "Medium", "中" },
            { "Deep", "深" },
            { "Spin", "旋转" },
            { "Grab the wooden turntable to spin it", "抓住木转盘就能转动它" },
            { "Open the Carve tab to pick up your tools.", "打开“雕刻”页即可拿起工具。" },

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
            { "Clear marks", "清除标记" },
            { "Pick a pattern to transfer it onto your pumpkin.", "选一个图案，把它拓印到南瓜上。" },
            { "Carving... tap Auto-Carve again to finish instantly.", "雕刻中……再点一次“自动雕刻”可立即完成。" },
            { "Pattern transferred! Auto-Carve it, or trace the dots with the Knife on the Carve tab.", "图案已拓印！可以自动雕刻，或到“雕刻”页用刻刀沿点描刻。" },
            { "\"{0}\" transferred. Auto-Carve it, or trace the dots with the Knife on the Carve tab!", "“{0}”已拓印。点“自动雕刻”，或到“雕刻”页用刻刀沿点描刻！" },

            // Light tab
            { "Light it up!", "点亮它！" },
            { "Blow it out", "吹灭蜡烛" },
            { "Flame colour", "火焰颜色" },
            { "Classic", "经典" },
            { "Ghostly", "幽灵" },
            { "Witchy", "女巫" },
            { "Blood", "血月" },
            { "Spirit", "鬼火" },
            { "Night", "夜晚" },
            { "Music", "音乐" },
            { "Sounds", "音效" },
            { "Lighting it carves a lid, drops in a candle and brings on the night. Watch the shadows it throws!", "点灯时会切出盖子、放入蜡烛，夜幕随之降临。看看它投下的光影吧！" },

            // World tab
            { "Place on a real surface", "放到真实的桌面或地面上" },
            { "Pinch a surface to drop it  ·  tap here to cancel", "看向平面并捏合即可放下  ·  点这里取消" },
            { "Click a surface to drop it  ·  click here to cancel", "点击平面即可放下  ·  点这里取消" },
            { "Your Room", "你的房间" },
            { "Spooky Hollow", "幽灵谷" },
            { "Spooks", "万圣装饰" },
            { "Set your pumpkin on a real table or the floor, relight your room for Halloween night, or step through the portal into Spooky Hollow.",
              "把南瓜放到真实的桌面或地面上，把房间变成万圣节之夜，或穿过传送门进入幽灵谷。" },

            // Station handle and placement
            { "Place on a surface", "放到平面上" },
            { "Placed! It's anchored to your room now.", "放好啦！它已固定在你的房间里。" },
            { "Look at a table or the floor, then pinch to set your pumpkin down.", "看向桌面或地面，捏合手指放下南瓜。" },
            { "Point at the table or floor and click to place.", "指向桌面或地面，点击即可放置。" },
            { "Look at a table or the floor, then pinch to set it down.", "看向桌面或地面，捏合手指即可放下。" },
            { "Too far away. Pick a spot within a couple of steps.", "太远了，请选几步之内的位置。" },
            { "Too high. Pick a table or the floor.", "太高了，请选桌面或地面。" },

            // Flow messages and context hints
            { "Getting your pumpkin ready...", "正在准备你的南瓜……" },
            { "Happy Halloween! Touch the pumpkin with a fingertip to carve.", "万圣节快乐！用指尖触碰南瓜来雕刻。" },
            { "Happy Halloween! Click and drag on the pumpkin to carve.", "万圣节快乐！在南瓜上点击并拖动即可雕刻。" },
            { "Cutting a lid and lighting the candle...", "正在切盖子、点蜡烛……" },
            { "Happy Halloween! Spin the pumpkin and watch the shadows dance.", "万圣节快乐！转动南瓜，看光影起舞。" },
            { "Carving your pattern...", "正在雕刻图案……" },
            { "Touch the pumpkin with your fingertip to carve. Pinch and drag to turn it.", "用指尖触碰南瓜来雕刻。捏合拖动可转动南瓜。" },
            { "Carve by touching the pumpkin with a fingertip. Pinch and drag to turn it.", "请用指尖触碰南瓜来雕刻。捏合拖动可转动它。" },
            { "Click and drag on the pumpkin to carve.", "在南瓜上点击并拖动来雕刻。" },
            { "Try a spooky flame colour!", "试试诡异的火焰颜色吧！" },
            { "Light it up for the full jack-o'-lantern.", "点亮蜡烛，完成你的南瓜灯。" },
            { "Welcome to Spooky Hollow.", "欢迎来到幽灵谷。" },
            { "Your pumpkin lives in your room.", "你的南瓜就在你的房间里。" },
            { "Classic patterns, ready to carve.", "经典图案，随时开刻。" },
            { "Some features are off. You can allow them in the headset's Settings, under this app's permissions.", "部分功能已关闭，可在头显的系统设置中为本应用开启相应权限。" },

            // Share tab
            { "Share", "分享" },
            { "Snap a photo", "拍张照片" },
            { "360° spin GIF", "360° 旋转动图" },
            { "3D model (GLB)", "3D 模型 (GLB)" },
            { "Your pumpkin's portrait appears here", "南瓜的照片会显示在这里" },
            { "Save your pumpkin to the headset's Files app.", "把你的南瓜保存到头显的“文件”应用。" },
            { "Show it off: a photo, a spinning GIF or a 3D model.", "秀出来：照片、旋转动图或 3D 模型。" },
            { "Say cheese!", "说“茄子”！" },
            { "Photo saved to {0}", "照片已保存到 {0}" },
            { "Filming a spin... {0}", "正在拍摄旋转动画…… {0}" },
            { "Making the GIF... {0}", "正在生成动图…… {0}" },
            { "GIF saved to {0}", "动图已保存到 {0}" },
            { "Sculpting a 3D model...", "正在生成 3D 模型……" },
            { "Model saved to {0} ({1})", "模型已保存到 {0}（{1}）" },
            { "Couldn't save: {0}", "保存失败：{0}" },

            // Permission card
            { "Before we carve...", "开始雕刻之前……" },
            { "Carve-o'-Lantern uses your headset's sensors to set a pumpkin on your real table and let you carve it with your hands. It doesn't save or send any of this data.",
              "南瓜灯工坊会使用头显的传感器，把南瓜放到你真实的桌面上，并让你用双手雕刻。这些数据不会被保存或发送。" },
            { "Hand tracking", "手势追踪" },
            { "Carve with your fingertips and press buttons.", "用指尖雕刻，并按下按钮。" },
            { "Eye tracking", "眼动追踪" },
            { "Look at a button and pinch to press it.", "看向按钮并捏合手指即可按下。" },
            { "Spatial data", "空间数据" },
            { "Find your tables and keep your pumpkin where you put it.", "识别你的桌面，让南瓜留在你放的位置。" },
            { "Continue", "继续" },
            { "Look at Continue for a moment, or press it.", "注视“继续”片刻，或直接按下。" },
            { "Answer the headset's prompts to continue.", "请在头显的系统提示中作答以继续。" },
        };
    }
}
