using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace PumpkinCarving.EditorTools
{
    /// <summary>Imports TMP essentials and bakes static SDF font assets for the UI fonts.</summary>
    public static class FontBuilder
    {
        const string FontDir = "Assets/PumpkinCarving/Fonts";
        const string Charset = " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~·•…’‘“”–—×";

        [MenuItem("Pumpkin Carving/Rebuild Fonts")]
        public static void BuildAll()
        {
            EnsureTmpEssentials();
            Build("Creepster-Regular.ttf", "Creepster SDF", 90, 9, 1024);
            Build("Fredoka-Medium.ttf", "Fredoka SDF", 72, 8, 1024);
            AssetDatabase.SaveAssets();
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
