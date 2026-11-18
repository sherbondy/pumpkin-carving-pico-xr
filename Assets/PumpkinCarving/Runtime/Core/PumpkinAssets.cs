using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>
    /// Registry of the few authored assets the experience needs at runtime (shaders and fonts).
    /// Lives in Resources so everything referenced here ships in the player build.
    /// Populated by the editor setup (PumpkinCarving ▸ Rebuild Assets).
    /// </summary>
    [CreateAssetMenu(menuName = "Pumpkin Carving/Assets Registry")]
    public sealed class PumpkinAssets : ScriptableObject
    {
        public Shader[] shaders;
        /// <summary>
        /// Materials with GPU instancing on, one per shader drawn with Graphics.RenderMeshInstanced
        /// (the hands). Only referenced so the build keeps those shaders' instanced variants: with
        /// "strip unused" instancing, a shader nothing in the build uses instanced loses them.
        /// </summary>
        public Material[] instancedMaterials;
        public TMP_FontAsset titleFont;
        public TMP_FontAsset bodyFont;
        public Texture2D nightLut;

        static PumpkinAssets s_Instance;
        readonly Dictionary<string, Shader> m_Lookup = new Dictionary<string, Shader>();

        public static PumpkinAssets Instance
        {
            get
            {
                if (s_Instance == null)
                    s_Instance = Resources.Load<PumpkinAssets>("PumpkinAssets");
                return s_Instance;
            }
        }

        public static Shader FindShader(string name)
        {
            var inst = Instance;
            if (inst != null)
            {
                if (inst.m_Lookup.Count == 0 && inst.shaders != null)
                    foreach (var s in inst.shaders)
                        if (s != null) inst.m_Lookup[s.name] = s;
                if (inst.m_Lookup.TryGetValue(name, out var found) && found != null)
                    return found;
            }
            var sh = Shader.Find(name);
            if (sh == null) Debug.LogError($"[PumpkinAssets] Missing shader '{name}'");
            return sh;
        }

        public static Material NewMaterial(string shaderName, string materialName = null)
        {
            var sh = FindShader(shaderName);
            var m = new Material(sh) { name = materialName ?? shaderName, hideFlags = HideFlags.DontSave };
            m.enableInstancing = true;
            return m;
        }
    }
}
