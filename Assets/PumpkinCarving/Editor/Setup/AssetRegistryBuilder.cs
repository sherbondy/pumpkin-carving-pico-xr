using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace PumpkinCarving.EditorTools
{
    /// <summary>Builds Resources/PumpkinAssets.asset so every runtime shader and font ships in the player.</summary>
    public static class AssetRegistryBuilder
    {
        const string RegistryPath = "Assets/PumpkinCarving/Resources/PumpkinAssets.asset";

        [MenuItem("Pumpkin Carving/Rebuild Asset Registry")]
        public static PumpkinAssets Rebuild()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(RegistryPath));
            var reg = AssetDatabase.LoadAssetAtPath<PumpkinAssets>(RegistryPath);
            if (reg == null)
            {
                reg = ScriptableObject.CreateInstance<PumpkinAssets>();
                AssetDatabase.CreateAsset(reg, RegistryPath);
            }
            reg.shaders = AssetDatabase.FindAssets("t:Shader", new[] { "Assets/PumpkinCarving/Shaders" })
                .Select(g => AssetDatabase.LoadAssetAtPath<Shader>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(s => s != null)
                .OrderBy(s => s.name)
                .ToArray();
            var title = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/PumpkinCarving/Fonts/Creepster SDF.asset");
            var body = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/PumpkinCarving/Fonts/Fredoka SDF.asset");
            if (title != null) reg.titleFont = title;
            if (body != null) reg.bodyFont = body;
            var lut = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/PumpkinCarving/Generated/NightLUT.png");
            if (lut != null) reg.nightLut = lut;
            EditorUtility.SetDirty(reg);
            AssetDatabase.SaveAssets();
            Debug.Log($"[AssetRegistry] {reg.shaders.Length} shaders registered.");
            return reg;
        }
    }
}
