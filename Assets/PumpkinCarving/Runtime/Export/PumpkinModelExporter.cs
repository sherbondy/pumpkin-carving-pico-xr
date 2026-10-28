using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace PumpkinCarving
{
    /// <summary>A textured triangle mesh (pumpkin-local meters, Unity axes) and its texture atlases.</summary>
    public sealed class PumpkinModel
    {
        // Sized for a typical carving (about 50k vertices, 100k triangles), to spare regrowth.
        public readonly List<Vector3> Positions = new List<Vector3>(64 * 1024);
        public readonly List<Vector3> Normals = new List<Vector3>(64 * 1024);
        /// <summary>Atlas coordinates, Unity convention (t = 0 is the bottom row).</summary>
        public readonly List<Vector2> UVs = new List<Vector2>(64 * 1024);
        public readonly List<int> Indices = new List<int>(320 * 1024);
        /// <summary>
        /// Colour and glow atlases, RGBA32 sRGB, row 0 at the bottom (see PumpkinModelExporter's
        /// layout); each a full mip chain, level 0 first. Glow is null for an unlit pumpkin.
        /// </summary>
        public byte[][] Albedo, Glow;
        public Bounds Bounds;

        public int Triangles => Indices.Count / 3;

        public Mesh ToMesh()
        {
            var m = new Mesh { name = "ExportedPumpkin", indexFormat = Positions.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(Positions);
            m.SetNormals(Normals);
            m.SetUVs(0, UVs);
            m.SetIndices(Indices, MeshTopology.Triangles, 0, false);
            m.bounds = Bounds;
            return m;
        }

        /// <summary>The colour (or glow) atlas as a texture, for the panel's preview (main thread).</summary>
        public Texture2D Texture(bool glow)
        {
            var chain = glow ? Glow : Albedo;
            if (chain == null) return null;
            var tex = new Texture2D(PumpkinModelExporter.AtlasW, PumpkinModelExporter.AtlasH, TextureFormat.RGBA32, chain.Length, false)
            {
                name = glow ? "ExportedPumpkinGlow" : "ExportedPumpkinAlbedo",
                wrapModeU = TextureWrapMode.Repeat,
                wrapModeV = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 2,
            };
            for (int level = 0; level < chain.Length; level++) tex.SetPixelData(chain[level], level);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>
        /// Binary glTF 2.0: one mesh with a colour texture (and, when the candle is lit, a glow
        /// texture as emission) on a plain rough material. glTF is right-handed, so X is mirrored
        /// and the winding reversed; its texture origin is the top-left, so t is flipped.
        /// </summary>
        public byte[] ToGlb(string name)
        {
            int n = Positions.Count;
            bool shortIndices = n <= 65535;
            var bin = new MemoryStream(n * 32 + Indices.Count * 4 + 512 * 1024);
            var bw = new BinaryWriter(bin);
            void Align() { while (bin.Length % 4 != 0) bw.Write((byte)0); }
            Vector3 min = Vector3.one * float.MaxValue, max = Vector3.one * float.MinValue;
            foreach (var p in Positions)
            {
                var q = new Vector3(-p.x, p.y, p.z);
                min = Vector3.Min(min, q);
                max = Vector3.Max(max, q);
                bw.Write(q.x); bw.Write(q.y); bw.Write(q.z);
            }
            int normalsOffset = (int)bin.Length;
            foreach (var v in Normals) { bw.Write(-v.x); bw.Write(v.y); bw.Write(v.z); }
            int uvOffset = (int)bin.Length;
            foreach (var uv in UVs) { bw.Write(uv.x); bw.Write(1f - uv.y); }
            int indicesOffset = (int)bin.Length;
            void Index(int idx) { if (shortIndices) bw.Write((ushort)idx); else bw.Write((uint)idx); }
            for (int i = 0; i < Indices.Count; i += 3)
            {
                Index(Indices[i]);
                Index(Indices[i + 2]);
                Index(Indices[i + 1]);
            }
            int indicesLength = (int)bin.Length - indicesOffset;
            Align();

            var images = new List<(int offset, int length)>();
            foreach (var chain in new[] { Albedo, Glow })
            {
                if (chain == null) continue;
                var jpg = ImageConversion.EncodeArrayToJPG(chain[0], GraphicsFormat.R8G8B8A8_SRGB,
                    (uint)PumpkinModelExporter.AtlasW, (uint)PumpkinModelExporter.AtlasH, 0, 90);
                images.Add(((int)bin.Length, jpg.Length));
                bw.Write(jpg);
                Align();
            }
            int binLength = (int)bin.Length;
            bool glow = images.Count > 1;

            string F(float f) => f.ToString("R", CultureInfo.InvariantCulture);
            string V3(Vector3 v) => $"[{F(v.x)},{F(v.y)},{F(v.z)}]";
            var json = new StringBuilder();
            json.Append("{\"asset\":{\"version\":\"2.0\",\"generator\":\"Carve-o-Lantern\"},");
            json.Append("\"scene\":0,\"scenes\":[{\"nodes\":[0]}],");
            json.Append($"\"nodes\":[{{\"mesh\":0,\"name\":\"{name}\"}}],");
            json.Append($"\"meshes\":[{{\"name\":\"{name}\",\"primitives\":[{{\"attributes\":{{\"POSITION\":0,\"NORMAL\":1,\"TEXCOORD_0\":2}},\"indices\":3,\"material\":0}}]}}],");
            json.Append("\"materials\":[{\"name\":\"Pumpkin\",\"pbrMetallicRoughness\":{\"baseColorTexture\":{\"index\":0},\"metallicFactor\":0,\"roughnessFactor\":0.6}");
            if (glow) json.Append(",\"emissiveTexture\":{\"index\":1},\"emissiveFactor\":[1,1,1]");
            json.Append("}],");
            // Repeat around the pumpkin (u), clamp top to bottom.
            json.Append("\"samplers\":[{\"magFilter\":9729,\"minFilter\":9987,\"wrapS\":10497,\"wrapT\":33071}],");
            json.Append(glow ? "\"textures\":[{\"sampler\":0,\"source\":0},{\"sampler\":0,\"source\":1}]," : "\"textures\":[{\"sampler\":0,\"source\":0}],");
            json.Append("\"images\":[");
            for (int i = 0; i < images.Count; i++) json.Append($"{(i > 0 ? "," : "")}{{\"bufferView\":{4 + i},\"mimeType\":\"image/jpeg\"}}");
            json.Append("],");
            json.Append($"\"buffers\":[{{\"byteLength\":{binLength}}}],");
            json.Append("\"bufferViews\":[");
            json.Append($"{{\"buffer\":0,\"byteOffset\":0,\"byteLength\":{normalsOffset},\"target\":34962}},");
            json.Append($"{{\"buffer\":0,\"byteOffset\":{normalsOffset},\"byteLength\":{uvOffset - normalsOffset},\"target\":34962}},");
            json.Append($"{{\"buffer\":0,\"byteOffset\":{uvOffset},\"byteLength\":{indicesOffset - uvOffset},\"target\":34962}},");
            json.Append($"{{\"buffer\":0,\"byteOffset\":{indicesOffset},\"byteLength\":{indicesLength},\"target\":34963}}");
            foreach (var (offset, length) in images) json.Append($",{{\"buffer\":0,\"byteOffset\":{offset},\"byteLength\":{length}}}");
            json.Append("],");
            json.Append("\"accessors\":[");
            json.Append($"{{\"bufferView\":0,\"componentType\":5126,\"count\":{n},\"type\":\"VEC3\",\"min\":{V3(min)},\"max\":{V3(max)}}},");
            json.Append($"{{\"bufferView\":1,\"componentType\":5126,\"count\":{n},\"type\":\"VEC3\"}},");
            json.Append($"{{\"bufferView\":2,\"componentType\":5126,\"count\":{n},\"type\":\"VEC2\"}},");
            json.Append($"{{\"bufferView\":3,\"componentType\":{(shortIndices ? 5123 : 5125)},\"count\":{Indices.Count},\"type\":\"SCALAR\"}}]}}");

            var jsonBytes = Encoding.UTF8.GetBytes(json.ToString());
            int jsonPadded = (jsonBytes.Length + 3) & ~3;
            var glb = new MemoryStream(28 + jsonPadded + binLength);
            var w = new BinaryWriter(glb);
            w.Write(0x46546C67u);                       // "glTF"
            w.Write(2u);
            w.Write((uint)(12 + 8 + jsonPadded + 8 + binLength));
            w.Write((uint)jsonPadded);
            w.Write(0x4E4F534Au);                       // "JSON"
            w.Write(jsonBytes);
            for (int i = jsonBytes.Length; i < jsonPadded; i++) w.Write((byte)' ');
            w.Write((uint)binLength);
            w.Write(0x004E4942u);                       // "BIN\0"
            w.Write(bin.GetBuffer(), 0, binLength);
            return glb.Length == glb.Capacity ? glb.GetBuffer() : glb.ToArray();
        }
    }

    /// <summary>Extra solid parts of the pumpkin (the stem, a cut lid), in pumpkin-local space.</summary>
    public sealed class ModelPart
    {
        public Vector3[] Positions, Normals;
        public Vector2[] UVs;
        public int[] Skin, Flesh;
        public bool IsStem;
    }

    /// <summary>
    /// Builds a light, watertight 3D model of the carved pumpkin for sharing. The carving only
    /// exists as a mask (rendered by ray-marching), so the shell is rebuilt from it by marching
    /// squares: outer skin with real holes, gouges and etching pressed in as dents, the inner wall
    /// and the cut faces between them. A 224 x 112 grid keeps it at roughly 100k triangles.
    /// It's textured from a 1024 x 512 atlas painted from the pumpkin's baked skin and carve mask
    /// (finer than the mesh, so cut edges and gouges stay crisp), about 2.5 MB as GLB in all.
    /// Build() is pure math (no Unity objects), so it runs on a worker thread.
    /// </summary>
    public static class PumpkinModelExporter
    {
        public const int MaskW = 512, MaskH = 256, SkinW = 512, SkinH = 128;

        // Atlas layout (Unity rows, 0 = bottom): the skin unwrapped over rows 64-511 (u across,
        // the stem end at the top); under it 16-row bands (aligned to JPEG blocks): the stem
        // (48-63, next to the skin's base), the inner wall (32-47 and 0-15) and the cut faces
        // (16-31). The stem and cut-face gradients are squeezed into a few dozen texels, flat
        // beyond their ends, so a thin cut wall seen edge-on never samples a far-off band (or,
        // through a small mip, a blend of them).
        public const int AtlasW = 1024, AtlasH = 512;
        const int SkinRow = 64, StemRow = 56, CutRow = 24, InnerRow = 8;
        const int RampX = 32, CutRamp = 32, StemRamp = 64;

        static Vector2 SkinUV(float u, float v) => new Vector2(u, (SkinRow + 0.5f + (1f - Mathf.Clamp01(v)) * (AtlasH - SkinRow - 1)) / AtlasH);
        static Vector2 RampUV(float x, int row, int length) => new Vector2((RampX + 0.5f + Mathf.Clamp01(x) * (length - 1)) / AtlasW, row / (float)AtlasH);
        static Vector2 CutUV(float depthFrac) => RampUV(depthFrac, CutRow, CutRamp);
        static Vector2 StemUV(float k) => RampUV(k, StemRow, StemRamp);
        static readonly Vector2 InnerUV = new Vector2(0.5f, InnerRow / (float)AtlasH);
        static float RampAt(int x, int length) => Mathf.Clamp01((x - RampX) / (length - 1f));

        /// <summary>Reads back the carve mask and skin noise (main thread, asynchronous).</summary>
        public static void Capture(Pumpkin p, Action<byte[], byte[]> done)
        {
            byte[] mask = null, skin = null;
            int pending = 2;
            void Finish() { if (--pending == 0) done(mask, skin); }
            Read(p.CurrentMask, MaskW, MaskH, data => { mask = data; Finish(); });
            if (p.SkinBake != null) Read(p.SkinBake, SkinW, SkinH, data => { skin = data; Finish(); });
            else Finish();
        }

        /// <summary>Downsampled RGBA32 copy, row 0 = v 0 (blitting first keeps Unity's orientation).</summary>
        static void Read(Texture src, int w, int h, Action<byte[]> done)
        {
            var dst = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Graphics.Blit(src, dst);
            AsyncGPUReadback.Request(dst, 0, TextureFormat.RGBA32, req =>
            {
                byte[] data = null;
                if (!req.hasError) data = req.GetData<byte>().ToArray();
                RenderTexture.ReleaseTemporary(dst);
                done(data);
            });
        }

        /// <summary>The stem and any lid chunk, in the pumpkin's local space (main thread).</summary>
        public static List<ModelPart> Parts(Pumpkin p)
        {
            var parts = new List<ModelPart>();
            var toLocal = p.transform.worldToLocalMatrix;
            foreach (var mf in p.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.name != "Stem" || mf.sharedMesh == null) continue;
                parts.Add(Part(mf, toLocal, true));
            }
            foreach (var chunk in UnityEngine.Object.FindObjectsByType<PumpkinChunk>(FindObjectsSortMode.None))
            {
                if (chunk.name != "PumpkinLid") continue;
                if ((chunk.transform.position - p.transform.position).sqrMagnitude > 0.5f * 0.5f) continue;
                var mf = chunk.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null) parts.Add(Part(mf, toLocal, false));
            }
            return parts;
        }

        static ModelPart Part(MeshFilter mf, Matrix4x4 toLocal, bool stem)
        {
            var mesh = mf.sharedMesh;
            var m = toLocal * mf.transform.localToWorldMatrix;
            var v = mesh.vertices;
            var nrm = mesh.normals;
            for (int i = 0; i < v.Length; i++) v[i] = m.MultiplyPoint3x4(v[i]);
            for (int i = 0; i < nrm.Length; i++) nrm[i] = m.MultiplyVector(nrm[i]).normalized;
            var part = new ModelPart { Positions = v, Normals = nrm, UVs = mesh.uv, IsStem = stem };
            part.Skin = mesh.GetTriangles(0);
            part.Flesh = mesh.subMeshCount > 1 ? mesh.GetTriangles(1) : new int[0];
            return part;
        }

        // ---- Colours (linear), matching the shaders closely enough for a phone screen ----------------

        static Vector4 Bake(byte[] skin, float u, float v)
        {
            if (skin == null) return new Vector4(0.5f, 0.5f, 0.5f, 0.5f);
            int x = Mathf.Clamp((int)(Mathf.Repeat(u, 1f) * SkinW), 0, SkinW - 1);
            int y = Mathf.Clamp((int)(Mathf.Clamp01(v) * SkinH), 0, SkinH - 1);
            int o = (y * SkinW + x) * 4;
            return new Vector4(skin[o], skin[o + 1], skin[o + 2], skin[o + 3]) / 255f;
        }

        static Color SkinColor(PumpkinShape shape, byte[] skin, float u, float v)
        {
            var b = Bake(skin, u, v);
            float groove = shape.Groove(u);
            var orangeA = new Color(0.82f, 0.17f, 0.010f);
            var orangeB = new Color(0.60f, 0.095f, 0.005f);
            var yellow = new Color(0.88f, 0.30f, 0.020f);
            var col = Color.Lerp(orangeB, orangeA, Mathf.Clamp01(0.25f + b.x * 1.2f));
            col = Color.Lerp(col, yellow, Mathf.Clamp01((1f - groove) * 0.22f + (b.x - 0.5f) * 0.25f));
            col = Color.Lerp(col, col * new Color(0.62f, 0.40f, 0.25f), Mathf.SmoothStep(0f, 1f, (groove - 0.45f) / 0.55f) * 0.75f);
            col *= 1f + (b.w - 0.5f) * 0.10f;
            float top = Mathf.SmoothStep(0f, 1f, (0.17f - v) / 0.14f);
            col = Color.Lerp(col, Color.Lerp(new Color(0.20f, 0.17f, 0.05f), new Color(0.42f, 0.30f, 0.08f), b.z), top * 0.85f);
            float bottom = Mathf.SmoothStep(0f, 1f, (v - 0.88f) / 0.11f);
            col = Color.Lerp(col, new Color(0.45f, 0.33f, 0.12f), bottom * 0.85f);
            col = Color.Lerp(col, col * new Color(0.72f, 0.60f, 0.42f), Mathf.SmoothStep(0f, 1f, (b.y - 0.58f) / 0.14f) * 0.45f);
            col.a = 1f;
            return col;
        }

        static Color Flesh(float depthFrac) => Color.Lerp(new Color(0.98f, 0.42f, 0.045f), new Color(1f, 0.68f, 0.22f), Mathf.SmoothStep(0f, 1f, depthFrac / 0.8f));
        // Inside the shell little light reaches (and model viewers don't shade for it), so the
        // occlusion is painted in: the cut walls dim towards the inside, the inner wall is dusky.
        static Color CutFlesh(float depthFrac) => Flesh(depthFrac) * Mathf.Lerp(0.95f, 0.55f, depthFrac * depthFrac);
        static Color InnerFlesh => Flesh(1f) * 0.34f;
        static Color Stem(float k) => Color.Lerp(new Color(0.18f, 0.16f, 0.06f), new Color(0.40f, 0.33f, 0.14f), k);

        // ---- Atlas ----------------------------------------------------------------------------------

        static byte[] s_Srgb;

        /// <summary>Linear 0..1 to an sRGB byte (table, as this runs per texel).</summary>
        static byte Srgb(float c)
        {
            var lut = s_Srgb;
            if (lut == null)
            {
                lut = new byte[4096];
                for (int i = 0; i < lut.Length; i++)
                {
                    float l = i / (lut.Length - 1f);
                    float e = l <= 0.0031308f ? 12.92f * l : 1.055f * Mathf.Pow(l, 1f / 2.4f) - 0.055f;
                    lut[i] = (byte)Mathf.Clamp(Mathf.RoundToInt(e * 255f), 0, 255);
                }
                s_Srgb = lut;
            }
            return lut[(int)(Mathf.Clamp01(c) * (lut.Length - 1) + 0.5f)];
        }

        static void Put(byte[] img, int x, int y, Color c)
        {
            int o = (y * AtlasW + x) * 4;
            img[o] = Srgb(c.r);
            img[o + 1] = Srgb(c.g);
            img[o + 2] = Srgb(c.b);
            img[o + 3] = 255;
        }

        /// <summary>
        /// Paints the colour atlas (and the glow atlas when lit: light through the thinned flesh of
        /// gouges, the inner wall and the cut faces, brightest deep inside).
        /// </summary>
        static void PaintAtlas(PumpkinModel model, PumpkinShape shape, byte[] mask, byte[] skin, bool lit)
        {
            var albedo = new byte[AtlasW * AtlasH * 4];
            var glow = lit ? new byte[AtlasW * AtlasH * 4] : null;
            for (int y = SkinRow; y < AtlasH; y++)
            {
                float v = 1f - (y - SkinRow) / (float)(AtlasH - SkinRow - 1);
                for (int x = 0; x < AtlasW; x++)
                {
                    float u = (x + 0.5f) / AtlasW;
                    Sample(mask, u, v, out _, out float dep);
                    float d = Mathf.Clamp(dep * 0.85f, 0f, 0.9f);
                    float gouge = Mathf.SmoothStep(0f, 1f, (d - 0.02f) / 0.08f);
                    var col = SkinColor(shape, skin, u, v);
                    if (gouge > 0f) col = Color.Lerp(col, Flesh(d), gouge);
                    Put(albedo, x, y, col);
                    if (glow != null) Put(glow, x, y, Flesh(d) * (gouge * (0.2f + 0.6f * d)));
                }
            }
            for (int y = 0; y < SkinRow; y++)
                for (int x = 0; x < AtlasW; x++)
                {
                    Color col, light;
                    if (y >= 48) { col = Stem(RampAt(x, StemRamp)); light = Color.black; }
                    else if (y >= 16 && y < 32)
                    {
                        float k = RampAt(x, CutRamp);
                        col = CutFlesh(k);
                        light = Flesh(k) * Mathf.Lerp(0.3f, 0.9f, k);
                    }
                    else { col = InnerFlesh; light = Flesh(1f) * 0.9f; }
                    Put(albedo, x, y, col);
                    if (glow != null) Put(glow, x, y, light);
                }
            model.Albedo = MipChain(albedo);
            model.Glow = glow != null ? MipChain(glow) : null;
        }

        /// <summary>Box-filtered mip chain of an atlas (averaged in sRGB; fine for a preview).</summary>
        static byte[][] MipChain(byte[] level0)
        {
            var chain = new List<byte[]> { level0 };
            int w = AtlasW, h = AtlasH;
            while (w > 1 || h > 1)
            {
                int nw = Mathf.Max(1, w / 2), nh = Mathf.Max(1, h / 2);
                var src = chain[chain.Count - 1];
                var dst = new byte[nw * nh * 4];
                for (int y = 0; y < nh; y++)
                    for (int x = 0; x < nw; x++)
                        for (int c = 0; c < 4; c++)
                        {
                            int x0 = Mathf.Min(x * 2, w - 1), x1 = Mathf.Min(x * 2 + 1, w - 1);
                            int y0 = Mathf.Min(y * 2, h - 1), y1 = Mathf.Min(y * 2 + 1, h - 1);
                            int sum = src[(y0 * w + x0) * 4 + c] + src[(y0 * w + x1) * 4 + c] + src[(y1 * w + x0) * 4 + c] + src[(y1 * w + x1) * 4 + c];
                            dst[(y * nw + x) * 4 + c] = (byte)((sum + 2) / 4);
                        }
                chain.Add(dst);
                w = nw;
                h = nh;
            }
            return chain.ToArray();
        }

        // ---- Shell ----------------------------------------------------------------------------------

        /// <param name="mask">MaskW x MaskH RGBA (R cut, G carved depth), row 0 = v 0.</param>
        /// <param name="lit">Whether the candle is lit (adds the glow texture as emission).</param>
        public static PumpkinModel Build(PumpkinShape shape, byte[] mask, byte[] skin, List<ModelPart> parts, bool lit, int gu = 224, int gv = 112)
        {
            var model = new PumpkinModel();
            PaintAtlas(model, shape, mask, skin, lit);
            float T = shape.Thickness;

            // Grid samples: solidity (1 = uncut) and carved depth fraction. The mask is nearly
            // binary, so its cut channel is softened first (a 5-texel box, a couple of grid cells):
            // the 0.5 contour stays put on straight edges, but crossings now interpolate between
            // grid points instead of landing mid-cell, so cut walls run smooth rather than stepped.
            var cutField = SoftCut(mask);
            var solid = new float[(gu + 1) * (gv + 1)];
            var depth = new float[(gu + 1) * (gv + 1)];
            for (int j = 0; j <= gv; j++)
            for (int i = 0; i <= gu; i++)
            {
                float u = i / (float)gu, v = j / (float)gv;
                Sample(mask, u, v, out _, out float dep);
                solid[j * (gu + 1) + i] = 1f - SampleField(cutField, u, v);
                depth[j * (gu + 1) + i] = Mathf.Clamp(dep * 0.85f, 0f, 0.9f);
            }
            float S(int i, int j) => solid[j * (gu + 1) + i];
            float D(float gx, float gy)
            {
                int x = Mathf.Clamp((int)gx, 0, gu - 1), y = Mathf.Clamp((int)gy, 0, gv - 1);
                float fx = gx - x, fy = gy - y;
                float a = Mathf.Lerp(depth[y * (gu + 1) + x], depth[y * (gu + 1) + x + 1], fx);
                float b = Mathf.Lerp(depth[(y + 1) * (gu + 1) + x], depth[(y + 1) * (gu + 1) + x + 1], fx);
                return Mathf.Lerp(a, b, fy);
            }

            // Each cell's polygon below runs counter-clockwise in (u, v) (and is convex). Whether
            // that faces out on this shape is settled once, so every face is wound consistently:
            // the skin outwards, the inner wall and the cut walls facing the hollow and the holes.
            // (A per-face test against the radius gets the steep stem dimple and groove walls wrong.)
            bool ccwOut;
            {
                var p = shape.Evaluate(0.3f, 0.5f);
                var n = Vector3.Cross(shape.Evaluate(0.301f, 0.5f) - p, shape.Evaluate(0.3f, 0.501f) - p);
                ccwOut = Vector3.Dot(n, p) > 0f;
            }

            var outerMap = new Dictionary<long, int>(gu * gv);
            var innerMap = new Dictionary<long, int>(gu * gv);
            var cutOuter = new Dictionary<long, int>(4096);
            var cutInner = new Dictionary<long, int>(4096);
            var accum = new List<Vector3>(64 * 1024);
            int stride = gu; // columns wrap: column gu is column 0; each pole is a single point
            long CornerKey(int gx, int gy) => ((long)gy * stride + (gy == 0 || gy == gv ? 0 : gx % gu)) * 3;
            long HEdgeKey(int gx, int gy) => ((long)gy * stride + (gx % gu)) * 3 + 1;
            long VEdgeKey(int gx, int gy) => ((long)gy * stride + (gx % gu)) * 3 + 2;

            int Add(Vector3 p, Vector2 uv)
            {
                model.Positions.Add(p);
                model.Normals.Add(Vector3.zero);
                model.UVs.Add(uv);
                accum.Add(Vector3.zero);
                return model.Positions.Count - 1;
            }

            (int outer, int inner) Shared(long key, Vector2 g)
            {
                if (outerMap.TryGetValue(key, out int o)) return (o, innerMap[key]);
                float u = g.x / gu, v = g.y / gv;
                float d = D(g.x, g.y);
                o = Add(shape.Evaluate(u, v, d * T), SkinUV(u, v));
                int n = Add(shape.Evaluate(u, v, T), InnerUV);
                outerMap[key] = o;
                innerMap[key] = n;
                return (o, n);
            }

            // The cut wall's own corners at a crossing (same places as the skin's and the inner
            // wall's, but flesh-coloured), shared by the wall segments on either side.
            (int outer, int inner) CutVerts(long key, int outer, int inner, Vector2 g)
            {
                if (cutOuter.TryGetValue(key, out int o)) return (o, cutInner[key]);
                o = Add(model.Positions[outer], CutUV(D(g.x, g.y)));
                int n = Add(model.Positions[inner], CutUV(1f));
                cutOuter[key] = o;
                cutInner[key] = n;
                return (o, n);
            }

            void Tri(int a, int b, int c)
            {
                if (a == b || b == c || a == c) return; // collapsed at a pole
                var pa = model.Positions[a];
                var n = Vector3.Cross(model.Positions[b] - pa, model.Positions[c] - pa);
                model.Indices.Add(a); model.Indices.Add(b); model.Indices.Add(c);
                accum[a] += n; accum[b] += n; accum[c] += n;
            }

            var keys = new List<long>(8);
            var pts = new List<Vector2>(8);
            var cross = new List<bool>(8);
            var oi = new int[8];
            var ii = new int[8];
            for (int gy = 0; gy < gv; gy++)
            for (int gx = 0; gx < gu; gx++)
            {
                float f0 = S(gx, gy), f1 = S(gx + 1, gy), f2 = S(gx + 1, gy + 1), f3 = S(gx, gy + 1);
                bool i0 = f0 >= 0.5f, i1 = f1 >= 0.5f, i2 = f2 >= 0.5f, i3 = f3 >= 0.5f;
                if (!i0 && !i1 && !i2 && !i3) continue;
                keys.Clear(); pts.Clear(); cross.Clear();
                void Corner(bool inside, int cx, int cy)
                {
                    if (!inside) return;
                    keys.Add(CornerKey(cx, cy)); pts.Add(new Vector2(cx, cy)); cross.Add(false);
                }
                void Cross(bool a, bool b, long key, Vector2 pa, Vector2 pb, float fa, float fb)
                {
                    if (a == b) return;
                    float t = Mathf.Clamp(Mathf.Abs(fb - fa) > 1e-6f ? (0.5f - fa) / (fb - fa) : 0.5f, 0.02f, 0.98f);
                    keys.Add(key); pts.Add(Vector2.Lerp(pa, pb, t)); cross.Add(true);
                }
                Corner(i0, gx, gy);
                Cross(i0, i1, HEdgeKey(gx, gy), new Vector2(gx, gy), new Vector2(gx + 1, gy), f0, f1);
                Corner(i1, gx + 1, gy);
                Cross(i1, i2, VEdgeKey(gx + 1, gy), new Vector2(gx + 1, gy), new Vector2(gx + 1, gy + 1), f1, f2);
                Corner(i2, gx + 1, gy + 1);
                Cross(i3, i2, HEdgeKey(gx, gy + 1), new Vector2(gx, gy + 1), new Vector2(gx + 1, gy + 1), f3, f2);
                Corner(i3, gx, gy + 1);
                Cross(i0, i3, VEdgeKey(gx, gy), new Vector2(gx, gy), new Vector2(gx, gy + 1), f0, f3);
                if (keys.Count < 3) continue;

                for (int k = 0; k < keys.Count; k++) (oi[k], ii[k]) = Shared(keys[k], pts[k]);
                for (int k = 1; k < keys.Count - 1; k++)
                {
                    if (ccwOut) { Tri(oi[0], oi[k], oi[k + 1]); Tri(ii[0], ii[k + 1], ii[k]); }
                    else { Tri(oi[0], oi[k + 1], oi[k]); Tri(ii[0], ii[k], ii[k + 1]); }
                }

                // Cut walls along the contour (consecutive crossings), wound against the skin and
                // inner wall edges they meet, so they face into the hole.
                for (int k = 0; k < keys.Count; k++)
                {
                    int l = (k + 1) % keys.Count;
                    if (!cross[k] || !cross[l]) continue;
                    var (a0, a1) = CutVerts(keys[k], oi[k], ii[k], pts[k]);
                    var (b0, b1) = CutVerts(keys[l], oi[l], ii[l], pts[l]);
                    if (ccwOut) { Tri(b0, a0, a1); Tri(b0, a1, b1); }
                    else { Tri(a0, b0, b1); Tri(a0, b1, a1); }
                }
            }

            // Extra parts: the stem (dry green-brown) and any lid, coloured like the shell.
            foreach (var part in parts)
            {
                int start = model.Positions.Count;
                for (int i = 0; i < part.Positions.Length; i++)
                {
                    var uv = part.UVs != null && part.UVs.Length > i ? part.UVs[i] : new Vector2(0.5f, 0.5f);
                    Add(part.Positions[i], part.IsStem ? StemUV(uv.y) : SkinUV(uv.x, uv.y));
                    accum[start + i] = i < part.Normals.Length ? part.Normals[i] : Vector3.up;
                }
                for (int t = 0; t < part.Skin.Length; t++) model.Indices.Add(start + part.Skin[t]);
                // Lid flesh (its cut faces and underside).
                for (int t = 0; t < part.Flesh.Length; t += 3)
                    for (int k = 0; k < 3; k++)
                    {
                        int src = part.Flesh[t + k];
                        int idx = Add(part.Positions[src], CutUV(0.6f));
                        accum[idx] = src < part.Normals.Length ? part.Normals[src] : Vector3.up;
                        model.Indices.Add(idx);
                    }
            }

            // Normalised by hand: these area-weighted sums of millimetre triangles are far below
            // the 1e-5 that Vector3.normalized treats as zero (zero normals render black).
            for (int i = 0; i < model.Positions.Count; i++)
            {
                float len = accum[i].magnitude;
                model.Normals[i] = len > 1e-20f ? accum[i] / len : Vector3.up;
            }

            // The skin wraps around in u: triangles across the seam get copies of their u ~ 0
            // corners at u + 1 (same position and normal), so the texture doesn't smear backwards.
            var wrapped = new Dictionary<int, int>();
            float skinT = SkinRow / (float)AtlasH;
            for (int t = 0; t < model.Indices.Count; t += 3)
            {
                Vector2 a = model.UVs[model.Indices[t]], b = model.UVs[model.Indices[t + 1]], c = model.UVs[model.Indices[t + 2]];
                if (a.y < skinT || b.y < skinT || c.y < skinT) continue;
                if (Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - Mathf.Min(a.x, Mathf.Min(b.x, c.x)) < 0.5f) continue;
                for (int k = 0; k < 3; k++)
                {
                    int i = model.Indices[t + k];
                    if (model.UVs[i].x >= 0.5f) continue;
                    if (!wrapped.TryGetValue(i, out int j))
                    {
                        j = model.Positions.Count;
                        model.Positions.Add(model.Positions[i]);
                        model.Normals.Add(model.Normals[i]);
                        model.UVs.Add(model.UVs[i] + Vector2.right);
                        wrapped[i] = j;
                    }
                    model.Indices[t + k] = j;
                }
            }

            var min = Vector3.one * float.MaxValue;
            var max = Vector3.one * float.MinValue;
            foreach (var p in model.Positions)
            {
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
            model.Bounds = new Bounds((min + max) * 0.5f, max - min);
            return model;
        }

        static void Sample(byte[] mask, float u, float v, out float cut, out float depth)
        {
            float x = Mathf.Repeat(u, 1f) * MaskW - 0.5f, y = Mathf.Clamp(v * MaskH - 0.5f, 0f, MaskH - 1f);
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            int x1 = (x0 + 1 + MaskW) % MaskW, y1 = Mathf.Min(y0 + 1, MaskH - 1);
            x0 = (x0 + MaskW) % MaskW;
            float R(int xx, int yy, int ch) => mask[(yy * MaskW + xx) * 4 + ch] / 255f;
            // Depth only counts where the shell is still there: cut-through texels carry full depth
            // too, which would otherwise sink every hole's rim into a bevel.
            float G(int xx, int yy) => R(xx, yy, 1) * (1f - R(xx, yy, 0));
            float Bi(int ch) => Mathf.Lerp(Mathf.Lerp(R(x0, y0, ch), R(x1, y0, ch), fx), Mathf.Lerp(R(x0, y1, ch), R(x1, y1, ch), fx), fy);
            cut = Bi(0);
            depth = Mathf.Lerp(Mathf.Lerp(G(x0, y0), G(x1, y0), fx), Mathf.Lerp(G(x0, y1), G(x1, y1), fx), fy);
        }

        /// <summary>The mask's cut channel (0..1), box-blurred 5 x 5 (wrapping around in u).</summary>
        static float[] SoftCut(byte[] mask)
        {
            var a = new float[MaskW * MaskH];
            var b = new float[MaskW * MaskH];
            for (int y = 0; y < MaskH; y++)
                for (int x = 0; x < MaskW; x++)
                {
                    int sum = 0;
                    for (int k = -2; k <= 2; k++) sum += mask[(y * MaskW + (x + k + MaskW) % MaskW) * 4];
                    a[y * MaskW + x] = sum / (5f * 255f);
                }
            for (int y = 0; y < MaskH; y++)
                for (int x = 0; x < MaskW; x++)
                {
                    float sum = 0f;
                    for (int k = -2; k <= 2; k++) sum += a[Mathf.Clamp(y + k, 0, MaskH - 1) * MaskW + x];
                    b[y * MaskW + x] = sum / 5f;
                }
            return b;
        }

        static float SampleField(float[] field, float u, float v)
        {
            float x = Mathf.Repeat(u, 1f) * MaskW - 0.5f, y = Mathf.Clamp(v * MaskH - 0.5f, 0f, MaskH - 1f);
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            int x1 = (x0 + 1 + MaskW) % MaskW, y1 = Mathf.Min(y0 + 1, MaskH - 1);
            x0 = (x0 + MaskW) % MaskW;
            return Mathf.Lerp(Mathf.Lerp(field[y0 * MaskW + x0], field[y0 * MaskW + x1], fx),
                              Mathf.Lerp(field[y1 * MaskW + x0], field[y1 * MaskW + x1], fx), fy);
        }
    }
}
