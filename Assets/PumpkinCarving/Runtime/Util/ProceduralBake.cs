using UnityEngine;
using UnityEngine.Rendering;

namespace PumpkinCarving
{
    /// <summary>
    /// Bakes the procedural patterns that used to be evaluated per pixel into small mipmapped
    /// textures, once, on the GPU (Bake.shader). On the headset the Spooky Hollow ground alone cost
    /// 15-20 ms a frame computing ~55 noise hashes per pixel; sampling a texture costs a fraction of
    /// that, and the mipmaps also stop the fine patterns shimmering in the distance.
    /// </summary>
    public static class ProceduralBake
    {
        static Material s_Mat;
        static Mesh s_Quad;
        static readonly int k_Params = Shader.PropertyToID("_BakeParams");

        static Material Mat => s_Mat != null ? s_Mat : s_Mat = PumpkinAssets.NewMaterial("Hidden/PumpkinCarving/Bake", "Bake");

        static RenderTexture Target(string name, int w, int h, TextureWrapMode wrapU, TextureWrapMode wrapV)
        {
            var rt = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
            {
                name = name,
                useMipMap = true,
                autoGenerateMips = false,
                wrapModeU = wrapU,
                wrapModeV = wrapV,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
            };
            rt.Create();
            return rt;
        }

        static void Render(RenderTexture rt, Mesh mesh, int pass, Vector4 param)
        {
            if (s_Quad == null) s_Quad = ProcMesh.UnitQuad();
            var cmd = new CommandBuffer { name = "ProceduralBake" };
            cmd.SetRenderTarget(rt, 0);
            cmd.ClearRenderTarget(false, true, Color.clear);
            cmd.SetViewProjectionMatrices(Matrix4x4.identity, GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(0, 1, 0, 1, -1, 1), false));
            var mpb = new MaterialPropertyBlock();
            mpb.SetVector(k_Params, param);
            cmd.DrawMesh(mesh != null ? mesh : s_Quad, Matrix4x4.identity, Mat, 0, pass, mpb);
            Graphics.ExecuteCommandBuffer(cmd);
            cmd.Release();
            rt.GenerateMips();
        }

        /// <summary>Hollow ground, large scale: grass/dirt mix (R), leaf cover (G) over <paramref name="extent"/> m.</summary>
        public static RenderTexture GroundMacro(float extent, int size)
        {
            var rt = Target("GroundMacro", size, size, TextureWrapMode.Clamp, TextureWrapMode.Clamp);
            Render(rt, null, 0, new Vector4(extent, 0f, 0f, 0f));
            return rt;
        }

        /// <summary>Hollow ground detail, tiling every <paramref name="tile"/> m.</summary>
        public static RenderTexture GroundDetail(float tile, int size)
        {
            var rt = Target("GroundDetail", size, size, TextureWrapMode.Repeat, TextureWrapMode.Repeat);
            Render(rt, null, 1, new Vector4(0f, tile, 0f, 0f));
            return rt;
        }

        /// <summary>Tiling cloud density for the night sky.</summary>
        public static RenderTexture Clouds(int size)
        {
            var rt = Target("Clouds", size, size, TextureWrapMode.Repeat, TextureWrapMode.Repeat);
            Render(rt, null, 2, Vector4.zero);
            return rt;
        }

        /// <summary>A pumpkin's skin noise in its shell's UV space (see PC_SkinAlbedo in PumpkinCommon.hlsl).</summary>
        public static RenderTexture Skin(Mesh shell, float variant, int width, int height)
        {
            var rt = Target("PumpkinSkin", width, height, TextureWrapMode.Repeat, TextureWrapMode.Clamp);
            Render(rt, shell, 3, new Vector4(0f, 0f, variant, 0f));
            return rt;
        }

        public static void Release(RenderTexture rt)
        {
            if (rt == null) return;
            rt.Release();
            ObjectUtil.SafeDestroy(rt);
        }
    }
}
