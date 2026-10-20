using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace PumpkinCarving.EditorTools
{
    /// <summary>
    /// Imports TMP essentials and bakes static SDF font assets for the UI fonts, plus a Simplified
    /// Chinese subset (just the glyphs <see cref="Loc"/> uses) linked to both as a fallback.
    /// The CJK source is Noto Sans CJK (OFL), face 2 = SC, kept out of git in FontSources/: copy
    /// NotoSansCJK-Regular.ttc from any Android device's /system/fonts or the Noto CJK release.
    /// </summary>
    public static class FontBuilder
    {
        const string FontDir = "Assets/PumpkinCarving/Fonts";
        const string CjkSource = "FontSources/NotoSansCJK-Regular.ttc";
        const int CjkFace = 2;
        const string CjkName = "NotoSansSC SDF";
        const string CjkPath = FontDir + "/" + CjkName + ".asset";
        // The language toggle's "中文" shows in English mode, and common punctuation for new strings.
        const string CjkExtra = "中文，。！？：；、“”‘’（）《》…—～·";
        const string Charset = " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~·•…’‘“”–—×";

        [MenuItem("Pumpkin Carving/Rebuild Fonts")]
        public static void BuildAll()
        {
            EnsureTmpEssentials();
            Build("Creepster-Regular.ttf", "Creepster SDF", 90, 9, 1024);
            Build("Fredoka-Medium.ttf", "Fredoka SDF", 72, 8, 1024);
            BuildCjk();
            LinkFallbacks();
            AssetDatabase.SaveAssets();
        }

        /// <summary>Batch: Unity -batchmode -projectPath . -executeMethod PumpkinCarving.EditorTools.FontBuilder.BuildCjkBatch</summary>
        public static void BuildCjkBatch()
        {
            int exit = 0;
            try
            {
                BuildCjk();
                LinkFallbacks();
                AssetDatabase.SaveAssets();
                string missing = MissingCjkGlyphs();
                if (missing.Length > 0) { Debug.LogError("[FontBuilder] Still missing: " + missing); exit = 1; }
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                exit = 1;
            }
            if (Application.isBatchMode) EditorApplication.Exit(exit);
        }

        static string CjkCharset() => new string(Loc.AllChinese.SelectMany(t => t).Concat(CjkExtra)
            .Where(c => c > 127).Distinct().OrderBy(c => c).ToArray());

        /// <summary>Characters the Chinese UI needs that the baked subset lacks (empty when covered).</summary>
        public static string MissingCjkGlyphs()
        {
            var fa = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(CjkPath);
            var body = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontDir + "/Fredoka SDF.asset");
            return new string(CjkCharset().Where(c => (fa == null || !fa.HasCharacter(c)) && (body == null || !body.HasCharacter(c))).ToArray());
        }

        /// <summary>Re-bakes the Chinese subset when strings gained characters (and the source font is here).</summary>
        public static void EnsureCjk()
        {
            if (MissingCjkGlyphs().Length == 0) return;
            BuildCjk();
            LinkFallbacks();
            AssetDatabase.SaveAssets();
        }

        static void BuildCjk()
        {
            if (!File.Exists(CjkSource))
            {
                Debug.LogWarning($"[FontBuilder] {CjkSource} not found; keeping the existing {CjkName} asset.");
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(CjkPath) != null)
                AssetDatabase.DeleteAsset(CjkPath);
            // Relative path: it's stored in the asset, so keep machine paths out of it.
            var fa = TMP_FontAsset.CreateFontAsset(CjkSource, CjkFace, 56, 6, GlyphRenderMode.SDFAA, 2048, 1024);
            if (fa == null) throw new System.Exception("Could not load " + CjkSource);
            fa.isMultiAtlasTexturesEnabled = false;
            fa.name = CjkName;
            string chars = CjkCharset();
            fa.TryAddCharacters(chars, out string missing);
            if (!string.IsNullOrEmpty(missing)) Debug.LogWarning($"[FontBuilder] {CjkName} missing glyphs: {missing}");
            fa.atlasPopulationMode = AtlasPopulationMode.Static;
            Save(fa, CjkPath, CjkName);
            Debug.Log($"[FontBuilder] {CjkName}: {chars.Length} glyphs");
        }

        static void LinkFallbacks()
        {
            var cjk = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(CjkPath);
            if (cjk == null) return;
            foreach (var name in new[] { "Creepster SDF", "Fredoka SDF" })
            {
                var fa = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontDir + "/" + name + ".asset");
                if (fa == null) continue;
                fa.fallbackFontAssetTable = new List<TMP_FontAsset> { cjk };
                EditorUtility.SetDirty(fa);
            }
        }

        public static void EnsureTmpEssentials()
        {
            if (File.Exists("Assets/TextMesh Pro/Resources/TMP Settings.asset")) return;
            string pkg = Path.GetFullPath("Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage");
            if (!File.Exists(pkg))
            {
                Debug.LogError("[FontBuilder] TMP Essential Resources package not found at " + pkg);
                return;
            }
            AssetDatabase.ImportPackage(pkg, false);
            AssetDatabase.Refresh();
            Debug.Log("[FontBuilder] Imported TMP Essential Resources.");
        }

        static void Build(string ttf, string assetName, int pointSize, int padding, int atlas)
        {
            string fontPath = FontDir + "/" + ttf;
            string outPath = FontDir + "/" + assetName + ".asset";
            var font = AssetDatabase.LoadAssetAtPath<Font>(fontPath);
            if (font == null)
            {
                Debug.LogError("[FontBuilder] Missing font " + fontPath);
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(outPath) != null)
                AssetDatabase.DeleteAsset(outPath);

            var fa = TMP_FontAsset.CreateFontAsset(font, pointSize, padding, GlyphRenderMode.SDFAA, atlas, atlas, AtlasPopulationMode.Dynamic, false);
            fa.name = assetName;
            fa.TryAddCharacters(Charset, out string missing);
            if (!string.IsNullOrEmpty(missing)) Debug.Log($"[FontBuilder] {assetName} missing glyphs: {missing}");
            fa.atlasPopulationMode = AtlasPopulationMode.Static;
            Save(fa, outPath, assetName);
        }

        static void Save(TMP_FontAsset fa, string outPath, string assetName)
        {
            AssetDatabase.CreateAsset(fa, outPath);
            foreach (var tex in fa.atlasTextures)
            {
                if (tex == null) continue;
                tex.name = assetName + " Atlas";
                AssetDatabase.AddObjectToAsset(tex, fa);
            }
            fa.material.name = assetName + " Material";
            AssetDatabase.AddObjectToAsset(fa.material, fa);
            EditorUtility.SetDirty(fa);
            AssetDatabase.SaveAssets();
            Debug.Log($"[FontBuilder] Built {outPath}");
        }
    }
}
