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
            reg.instancedMaterials = InstancedShaders.Select(InstancedMaterial).Where(m => m != null).ToArray();
            var title = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/PumpkinCarving/Fonts/Creepster SDF.asset");
            var body = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/PumpkinCarving/Fonts/Fredoka SDF.asset");
            if (title != null) reg.titleFont = title;
            if (body != null) reg.bodyFont = body;
            var lut = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/PumpkinCarving/Generated/NightLUT.png");
            if (lut != null) reg.nightLut = lut;
            EditorUtility.SetDirty(reg);
            AssetDatabase.SaveAssets();
            Debug.Log($"[AssetRegistry] {reg.shaders.Length} shaders, {reg.instancedMaterials.Length} instanced materials registered.");
            return reg;
        }

        // Shaders drawn with Graphics.RenderMeshInstanced from runtime-made materials.
        static readonly string[] InstancedShaders = { "PumpkinCarving/HandOccluder", "PumpkinCarving/HandGhost" };
        const string InstancedDir = "Assets/PumpkinCarving/Settings/Instanced";

        /// <summary>An instancing-enabled material for the shader, so the build keeps its instanced variants.</summary>
        static Material InstancedMaterial(string shaderName)
        {
            var shader = Shader.Find(shaderName);
            if (shader == null) { Debug.LogError("[AssetRegistry] Missing shader " + shaderName); return null; }
            Directory.CreateDirectory(InstancedDir);
            string path = $"{InstancedDir}/{shaderName.Substring(shaderName.LastIndexOf('/') + 1)}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
