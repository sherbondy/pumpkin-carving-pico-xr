using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace PumpkinCarving
{
    /// <summary>
    /// The carved state of one pumpkin's wall as a 3D signed-distance volume in shell space
    /// (u, v along the shell's UV map, w through the wall), so cuts keep their real 3D shape: a drill
    /// pushed in at an angle leaves an angled tunnel, a slanted knife a slanted slit (see
    /// CarveVolume.compute). Tools are applied by compute shaders over the few voxels they touch.
    ///
    /// Storage is R8 where the GPU can read and write it in place (checked once at startup with a
    /// small self-test), otherwise 32-bit float with a filterable R8 copy kept up to date for
    /// rendering. A per-column summary (R: open right through, G: depth of the first flesh) feeds
    /// shadows, the jack-o'-lantern light projection, exports and the renderer's quick early-out.
    /// </summary>
    public sealed class CarveVolume : IDisposable
    {
        public const int W = 768, H = 384, D = 20;
        public const int DW = W / 2, DH = H / 2, DD = D / 2;
        /// <summary>Distance band (m): voxels store 0.5 + d / 2B, d &gt; 0 inside the flesh.</summary>
        public const float Band = 0.0033f;

        /// <summary>What compute writes.</summary>
        public RenderTexture Storage { get; private set; }
        /// <summary>Filterable R8 volume the renderer samples (the storage itself on the R8 path).</summary>
        public RenderTexture Render { get; private set; }
        /// <summary>Per-column summary: R open through, G first-flesh depth (mipped, for early-outs).</summary>
        public RenderTexture Summary { get; private set; }
        public Texture2D ShellPos { get; private set; }
        /// <summary>Marked regions (ids / 255), used to keep a tool inside the region it started in.</summary>
        public Texture Regions { get; set; }
        public int Version { get; private set; }
        public PumpkinShape Shape => m_Shape;
        public static bool FloatPath => s_Float;
        static GraphicsFormat StorageFormat => s_Float ? GraphicsFormat.R32_SFloat : GraphicsFormat.R8_UNorm;
        /// <summary>Undo depth: each level is a full copy of the volume.</summary>
        public static int UndoLevels => s_Float ? 4 : 8;

        static ComputeShader s_CS;
        static bool s_Probed, s_Float;
        static int kCapsule, kUVSegment, kUVPolygon, kPrism, kImage, kFill, kDown, kClear, kFromSnap;

        readonly PumpkinShape m_Shape;
        RenderTexture m_Down;
        Texture3D m_Labels;
        Material m_Blit;
        readonly Mesh m_Quad;
        readonly CommandBuffer m_Cmd = new CommandBuffer { name = "CarveVolume" };
        readonly MaterialPropertyBlock m_Props = new MaterialPropertyBlock();
        readonly Matrix4x4 m_Proj;
        readonly List<RectInt> m_Dirty = new List<RectInt>();
        readonly Vector4[] m_Poly = new Vector4[128];

        static readonly int k_Vol = Shader.PropertyToID("_Vol");
        static readonly int k_ShellPos = Shader.PropertyToID("_ShellPos");
        static readonly int k_Regions = Shader.PropertyToID("_Regions");
        static readonly int k_Snap = Shader.PropertyToID("_Snap");
        static readonly int k_Labels = Shader.PropertyToID("_Labels");
        static readonly int k_DownTex = Shader.PropertyToID("_Down");
        static readonly int k_Image = Shader.PropertyToID("_Image");
        static readonly int k_Dims = Shader.PropertyToID("_Dims");
        static readonly int k_BoxMin = Shader.PropertyToID("_BoxMin");
        static readonly int k_BoxSize = Shader.PropertyToID("_BoxSize");
        static readonly int k_RegDims = Shader.PropertyToID("_RegDims");
        static readonly int k_ShapeP = Shader.PropertyToID("_Shape");
        static readonly int k_A = Shader.PropertyToID("_A");
        static readonly int k_B = Shader.PropertyToID("_B");
        static readonly int k_Seg = Shader.PropertyToID("_Seg");
        static readonly int k_SegMetric = Shader.PropertyToID("_SegMetric");
        static readonly int k_Depth = Shader.PropertyToID("_Depth");
        static readonly int k_Poly = Shader.PropertyToID("_Poly");
        static readonly int k_PolyCount = Shader.PropertyToID("_PolyCount");
        static readonly int k_DesignCenter = Shader.PropertyToID("_DesignCenter");
        static readonly int k_DesignParams = Shader.PropertyToID("_DesignParams");
        static readonly int k_PrismO = Shader.PropertyToID("_PrismO");
        static readonly int k_PrismR = Shader.PropertyToID("_PrismR");
        static readonly int k_PrismU = Shader.PropertyToID("_PrismU");
        static readonly int k_PrismN = Shader.PropertyToID("_PrismN");
        static readonly int k_ImageParams = Shader.PropertyToID("_ImageParams");
        static readonly int k_VolSrc = Shader.PropertyToID("_VolSrc");
        static readonly int k_VolDims = Shader.PropertyToID("_VolDims");

        struct Box
        {
            public int I0, J0, K0, NI, NJ, NK;
            public bool Empty => NI <= 0 || NJ <= 0 || NK <= 0;
        }

        public static bool Supported => SystemInfo.supportsComputeShaders && Cs() != null;

        static ComputeShader Cs()
        {
            if (s_CS != null) return s_CS;
            s_CS = Resources.Load<ComputeShader>("CarveVolume");
            if (s_CS == null) { Debug.LogError("[CarveVolume] Missing Resources/CarveVolume.compute"); return null; }
            kCapsule = s_CS.FindKernel("KCapsule");
            kUVSegment = s_CS.FindKernel("KUVSegment");
            kUVPolygon = s_CS.FindKernel("KUVPolygon");
            kPrism = s_CS.FindKernel("KPrism");
            kImage = s_CS.FindKernel("KImage");
            kFill = s_CS.FindKernel("KFill");
            kDown = s_CS.FindKernel("KDown");
            kClear = s_CS.FindKernel("KClearIslands");
            kFromSnap = s_CS.FindKernel("KFromSnapshot");
            return s_CS;
        }

        public CarveVolume(PumpkinShape shape)
        {
            m_Shape = shape;
            Cs();
            if (!s_Probed) Probe();
            m_Quad = ProcMesh.UnitQuad();
            m_Proj = GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(0, 1, 0, 1, -1, 1), false);
            m_Blit = new Material(PumpkinAssets.FindShader("Hidden/PumpkinCarving/VolumeBlit")) { hideFlags = HideFlags.HideAndDontSave };

            BuildShellPos();
            Storage = Make3D(W, H, D, StorageFormat, true, FilterMode.Bilinear, "CarveVolume");
            // Nothing ever renders into a 3D texture (some Vulkan drivers hang on 3D render targets):
            // the renderer samples the storage itself.
            Render = Storage;
            m_Down = Make3D(DW, DH, DD, GraphicsFormat.R32_SFloat, true, FilterMode.Point, "CarveVolumeDown");
            Summary = new RenderTexture(W, H, 0, GraphicsFormat.R8G8B8A8_UNorm)
            {
                name = "CarveSummary", useMipMap = true, autoGenerateMips = false,
                wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear,
            };
            Summary.Create();
            Reset();
        }

        static RenderTexture Make3D(int w, int h, int d, GraphicsFormat fmt, bool rw, FilterMode filter, string name)
        {
            var desc = new RenderTextureDescriptor(w, h, fmt, 0)
            {
                dimension = TextureDimension.Tex3D, volumeDepth = d, enableRandomWrite = rw, msaaSamples = 1, useMipMap = false,
            };
            var rt = new RenderTexture(desc)
            {
                name = name, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, wrapModeW = TextureWrapMode.Clamp, filterMode = filter,
            };
            rt.Create();
            return rt;
        }

        void BuildShellPos()
        {
            var data = new float[W * H * 4];
            for (int j = 0; j < H; j++)
            {
                float v = (j + 0.5f) / H;
                for (int i = 0; i < W; i++)
                {
                    var p = m_Shape.Evaluate((i + 0.5f) / W, v);
                    int o = (j * W + i) * 4;
                    data[o] = p.x; data[o + 1] = p.y; data[o + 2] = p.z; data[o + 3] = p.magnitude;
                }
            }
            ShellPos = new Texture2D(W, H, TextureFormat.RGBAFloat, false, true) { name = "ShellPos", filterMode = FilterMode.Point, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp };
            ShellPos.SetPixelData(data, 0);
            ShellPos.Apply(false, true);
        }

        // ---- Format probe ---------------------------------------------------------------------------

        /// <summary>
        /// Can this GPU read-modify-write an R8 volume in a compute shader? Carves two spheres into a
        /// tiny volume and compares the result with the CPU's answer.
        /// </summary>
        static void Probe()
        {
            s_Probed = true;
            s_Float = true;
            if (Cs() == null) return;
            if (!SystemInfo.SupportsRandomWriteOnRenderTextureFormat(RenderTextureFormat.R8))
            {
                Debug.Log("[CarveVolume] R8 random write unsupported: float storage");
                return;
            }
            RenderTexture rt = null;
            Texture2D sp = null;
            try
            {
                const int n = 8, nd = 4;
                const float band = 0.004f;
                rt = Make3D(n, n, nd, GraphicsFormat.R8_UNorm, true, FilterMode.Point, "Probe");
                sp = new Texture2D(n, n, TextureFormat.RGBAFloat, false, true) { filterMode = FilterMode.Point };
                var px = new float[n * n * 4];
                for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    var p = new Vector3(0.1f + i * 0.002f, j * 0.002f, 0f);
                    int o = (j * n + i) * 4;
                    px[o] = p.x; px[o + 1] = p.y; px[o + 2] = p.z; px[o + 3] = p.magnitude;
                }
                sp.SetPixelData(px, 0);
                sp.Apply(false, false);
                s_CS.DisableKeyword("VOL_FLOAT");
                s_CS.SetInts(k_Dims, n, n, nd, 0);
                s_CS.SetInts(k_BoxMin, 0, 0, 0, 0);
                s_CS.SetInts(k_BoxSize, n, n, nd, 0);
                s_CS.SetInts(k_RegDims, 1, 1, -1, 0);
                s_CS.SetVector(k_ShapeP, new Vector4(0f, band, 2f, 0f));
                foreach (int k in new[] { kFill, kCapsule })
                {
                    s_CS.SetTexture(k, k_Vol, rt);
                    s_CS.SetTexture(k, k_ShellPos, sp);
                    s_CS.SetTexture(k, k_Regions, Texture2D.blackTexture);
                }
                s_CS.Dispatch(kFill, 1, 1, 1);
                var c1 = new Vector3(0.107f, 0.007f, 0f);
                var c2 = new Vector3(0.102f, 0.011f, 0f);
                s_CS.SetVector(k_A, new Vector4(c1.x, c1.y, c1.z, 0.004f));
                s_CS.SetVector(k_B, c1);
                s_CS.Dispatch(kCapsule, 1, 1, 1);
                s_CS.SetVector(k_A, new Vector4(c2.x, c2.y, c2.z, 0.003f));
                s_CS.SetVector(k_B, c2);
                s_CS.Dispatch(kCapsule, 1, 1, 1);
                var req = AsyncGPUReadback.Request(rt, 0, 0, n, 0, n, 0, nd, TextureFormat.R8);
                req.WaitForCompletion();
                if (req.hasError) { Debug.Log("[CarveVolume] Probe readback failed: float storage"); return; }
                var got = new byte[n * n * nd];
                for (int z = 0; z < req.layerCount && z < nd; z++)
                    Unity.Collections.NativeArray<byte>.Copy(req.GetData<byte>(z), 0, got, z * n * n, n * n);
                float maxErr = 0f;
                for (int z = 0; z < nd; z++)
                for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    var p = new Vector3(0.1f + i * 0.002f, j * 0.002f, 0f);
                    float d = Mathf.Min((p - c1).magnitude - 0.004f, (p - c2).magnitude - 0.003f);
                    float want = Mathf.Min(1f, Mathf.Clamp01(0.5f + d / (2f * band)));
                    maxErr = Mathf.Max(maxErr, Mathf.Abs(got[(z * n + j) * n + i] / 255f - want));
                }
                s_Float = maxErr > 0.03f;
                Debug.Log($"[CarveVolume] R8 compute probe maxErr={maxErr:F3} → {(s_Float ? "float" : "R8")} storage ({SystemInfo.graphicsDeviceType})");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[CarveVolume] Probe failed: " + e.Message);
                s_Float = true;
            }
            finally
            {
                if (rt != null) { rt.Release(); ObjectUtil.SafeDestroy(rt); }
                if (sp != null) ObjectUtil.SafeDestroy(sp);
            }
        }

        // ---- Dispatch plumbing ------------------------------------------------------------------------

        void Begin(int kernel)
        {
            if (s_Float) s_CS.EnableKeyword("VOL_FLOAT"); else s_CS.DisableKeyword("VOL_FLOAT");
            s_CS.SetTexture(kernel, k_Vol, Storage);
            s_CS.SetTexture(kernel, k_ShellPos, ShellPos);
            var reg = Regions != null ? Regions : Texture2D.blackTexture;
            s_CS.SetTexture(kernel, k_Regions, reg);
            s_CS.SetInts(k_Dims, W, H, D, 0);
        }

        void Run(int kernel, Box b, Vector4 shape, int region = -1)
        {
            if (b.Empty) return;
            s_CS.SetInts(k_BoxMin, b.I0, b.J0, b.K0, 0);
            s_CS.SetInts(k_BoxSize, b.NI, b.NJ, b.NK, 0);
            var reg = Regions != null ? Regions : Texture2D.blackTexture;
            s_CS.SetInts(k_RegDims, reg.width, reg.height, region, 0);
            s_CS.SetVector(k_ShapeP, shape);
            s_CS.Dispatch(kernel, (b.NI + 7) / 8, (b.NJ + 7) / 8, (b.NK + 3) / 4);
            m_Dirty.Add(new RectInt(b.I0, b.J0, b.NI, b.NJ));
            Version++;
        }

        Vector4 ShapeVec(float maxDepth, bool restore) => new Vector4(m_Shape.Thickness, Band, maxDepth, restore ? 1f : 0f);

        /// <summary>Voxel box covering a uv rectangle (u unwrapped, may span the seam) and depth range.</summary>
        static Box BoxFromUV(float uMin, float uMax, float vMin, float vMax, float wMax = 1f)
        {
            var b = new Box();
            vMin = Mathf.Clamp01(vMin);
            vMax = Mathf.Clamp01(vMax);
            if (uMax - uMin >= 1f || vMin < 0.03f || vMax > 0.97f)
            {
                // Near the poles a small spot spans every meridian.
                if (vMin < 0.03f || vMax > 0.97f || uMax - uMin >= 1f) { uMin = 0f; uMax = 1f; }
            }
            if (uMax - uMin >= 1f) { b.I0 = 0; b.NI = W; }
            else
            {
                b.I0 = Mathf.FloorToInt(uMin * W) - 1;
                b.NI = Mathf.Min(W, Mathf.CeilToInt(uMax * W) + 1 - b.I0);
            }
            b.J0 = Mathf.Max(0, Mathf.FloorToInt(vMin * H) - 1);
            b.NJ = Mathf.Min(H, Mathf.CeilToInt(vMax * H) + 1) - b.J0;
            b.K0 = 0;
            b.NK = Mathf.Clamp(Mathf.CeilToInt(Mathf.Min(wMax, 1f) * D) + 1, 1, D);
            return b;
        }

        Box BoxAround(IReadOnlyList<Vector3> localPoints, float margin, float wMax)
        {
            var ref0 = m_Shape.UVFromLocal(localPoints[0]);
            float uMin = ref0.x, uMax = ref0.x, vMin = ref0.y, vMax = ref0.y;
            foreach (var p in localPoints)
            {
                var uv = m_Shape.UVFromLocal(p);
                float u = ref0.x + MathUtil.WrapDelta(uv.x - ref0.x);
                uMin = Mathf.Min(uMin, u); uMax = Mathf.Max(uMax, u);
                vMin = Mathf.Min(vMin, uv.y); vMax = Mathf.Max(vMax, uv.y);
            }
            var metric = m_Shape.Metric(Mathf.Repeat((uMin + uMax) * 0.5f, 1f), Mathf.Clamp((vMin + vMax) * 0.5f, 0.02f, 0.98f));
            // Inner layers sit closer to the axis, so allow for the shrink across the wall.
            float shrink = Mathf.Max(0.35f, 1f - m_Shape.Thickness / Mathf.Max(m_Shape.Rxz * 0.5f, 1e-3f));
            float du = margin / Mathf.Max(metric.x * shrink, 1e-3f), dv = margin / Mathf.Max(metric.y * shrink, 1e-3f);
            return BoxFromUV(uMin - du, uMax + du, vMin - dv, vMax + dv, wMax);
        }

        readonly List<Vector3> m_Pts = new List<Vector3>(16);

        // ---- Tools ------------------------------------------------------------------------------------------

        /// <summary>Carves (or restores) a 3D capsule given in the pumpkin's local space.</summary>
        /// <param name="maxDepth">Deepest wall fraction the tool may reach (etching only peels the skin).</param>
        /// <param name="region">Only voxels inside this marked region (-1: anywhere).</param>
        public void Capsule(Vector3 a, Vector3 b, float radius, float maxDepth = 2f, int region = -1, bool restore = false)
        {
            m_Pts.Clear();
            for (int i = 0; i <= 4; i++) m_Pts.Add(Vector3.Lerp(a, b, i / 4f));
            var box = BoxAround(m_Pts, radius + Band * 1.5f, restore ? 1f : maxDepth);
            Begin(kCapsule);
            s_CS.SetVector(k_A, new Vector4(a.x, a.y, a.z, radius));
            s_CS.SetVector(k_B, b);
            Run(kCapsule, box, ShapeVec(maxDepth, restore), region);
        }

        /// <summary>A capsule drawn on the surface (uv, surface metres) pushed straight in to <paramref name="depth"/>.</summary>
        /// <param name="profile">0 flat floor, 1 rounded bowl.</param>
        public void UVSegment(Vector2 a, Vector2 b, float radius, float depth, int profile, bool restore = false)
        {
            var bu = new Vector2(a.x + MathUtil.WrapDelta(b.x - a.x), b.y);
            var mid = (a + bu) * 0.5f;
            var metric = m_Shape.Metric(Mathf.Repeat(mid.x, 1f), Mathf.Clamp(mid.y, 0.02f, 0.98f));
            float reach = radius + Band * 1.5f;
            float shrink = Mathf.Max(0.35f, 1f - m_Shape.Thickness / Mathf.Max(m_Shape.Rxz * 0.5f, 1e-3f));
            float ru = reach / Mathf.Max(metric.x * shrink, 1e-4f), rv = reach / Mathf.Max(metric.y * shrink, 1e-4f);
            var box = BoxFromUV(Mathf.Min(a.x, bu.x) - ru, Mathf.Max(a.x, bu.x) + ru, Mathf.Min(a.y, bu.y) - rv, Mathf.Max(a.y, bu.y) + rv, restore ? 1f : depth);
            Begin(kUVSegment);
            s_CS.SetVector(k_Seg, new Vector4(a.x, a.y, bu.x, bu.y));
            s_CS.SetVector(k_SegMetric, new Vector4(metric.x, metric.y, radius, profile));
            s_CS.SetVector(k_Depth, new Vector4(restore ? 2f : depth, 0f, 0f, 0f));
            Run(kUVSegment, box, ShapeVec(2f, restore));
        }

        /// <summary>A stencil polygon (design space, metres, +y towards the stem) wrapped onto the shell
        /// around <paramref name="center"/> and pushed in to <paramref name="depth"/> (restoring: at every depth).</summary>
        public void UVPolygon(IReadOnlyList<Vector2> design, Vector2 center, float rotation, float scale, float depth, bool restore = false)
        {
            int n = Mathf.Min(design.Count, 256);
            if (n < 3) return;
            float c = Mathf.Cos(rotation), sn = Mathf.Sin(rotation);
            float minU = float.MaxValue, maxU = float.MinValue, minV = float.MaxValue, maxV = float.MinValue;
            Array.Clear(m_Poly, 0, m_Poly.Length);
            for (int i = 0; i < n; i++)
            {
                var d = design[i];
                if ((i & 1) == 0) { m_Poly[i >> 1].x = d.x; m_Poly[i >> 1].y = d.y; }
                else { m_Poly[i >> 1].z = d.x; m_Poly[i >> 1].w = d.y; }
                var m = new Vector2(c * d.x - sn * d.y, sn * d.x + c * d.y) * scale;
                var uv = m_Shape.DesignToUV(m, center);
                float du = MathUtil.WrapDelta(uv.x - center.x);
                minU = Mathf.Min(minU, du); maxU = Mathf.Max(maxU, du);
                minV = Mathf.Min(minV, uv.y); maxV = Mathf.Max(maxV, uv.y);
            }
            float padU = (maxU - minU) * 0.08f + 0.006f, padV = (maxV - minV) * 0.08f + 0.006f;
            var box = BoxFromUV(center.x + minU - padU, center.x + maxU + padU, minV - padV, maxV + padV, restore ? 1f : depth);
            Begin(kUVPolygon);
            s_CS.SetVectorArray(k_Poly, m_Poly);
            s_CS.SetFloat(k_PolyCount, n);
            s_CS.SetVector(k_DesignCenter, new Vector4(center.x, center.y, c, sn));
            s_CS.SetVector(k_DesignParams, new Vector4(m_Shape.Rxz, m_Shape.MeridianRadius, scale, 0f));
            s_CS.SetVector(k_Depth, new Vector4(depth, 0f, 0f, 0f));
            Run(kUVPolygon, box, ShapeVec(2f, restore));
        }

        /// <summary>
        /// A cookie cutter: the outline <paramref name="poly"/> (metres in the cutter's right/up plane)
        /// pushed along <paramref name="axis"/> for <paramref name="length"/>, cutting a kerf of
        /// <paramref name="kerf"/> radius. All vectors in the pumpkin's local space.
        /// </summary>
        public void Prism(Vector3 origin, Vector3 right, Vector3 up, Vector3 axis, IReadOnlyList<Vector2> poly, float kerf, float length)
        {
            int n = Mathf.Min(poly.Count, 256);
            if (n < 3) return;
            Array.Clear(m_Poly, 0, m_Poly.Length);
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                var d = poly[i];
                if ((i & 1) == 0) { m_Poly[i >> 1].x = d.x; m_Poly[i >> 1].y = d.y; }
                else { m_Poly[i >> 1].z = d.x; m_Poly[i >> 1].w = d.y; }
                x0 = Mathf.Min(x0, d.x); x1 = Mathf.Max(x1, d.x); y0 = Mathf.Min(y0, d.y); y1 = Mathf.Max(y1, d.y);
            }
            m_Pts.Clear();
            foreach (float z in new[] { -0.006f, length })
            foreach (float x in new[] { x0, x1 })
            foreach (float y in new[] { y0, y1 })
                m_Pts.Add(origin + right * x + up * y + axis * z);
            m_Pts.Add(origin);
            var box = BoxAround(m_Pts, kerf + Band * 1.5f, 1f);
            Begin(kPrism);
            s_CS.SetVectorArray(k_Poly, m_Poly);
            s_CS.SetFloat(k_PolyCount, n);
            s_CS.SetVector(k_PrismO, new Vector4(origin.x, origin.y, origin.z, kerf));
            s_CS.SetVector(k_PrismR, right);
            s_CS.SetVector(k_PrismU, up);
            s_CS.SetVector(k_PrismN, new Vector4(axis.x, axis.y, axis.z, length));
            Run(kPrism, box, ShapeVec(2f, false));
        }

        /// <summary>
        /// Carves a depth map (0 keep .. 1 right through) laid onto the shell like a paper print:
        /// <paramref name="size"/> metres wide and tall around <paramref name="center"/>.
        /// </summary>
        public void Image(Texture depthMap, Vector2 center, float rotation, Vector2 size, float bandFrom = 0f, float bandTo = 1f)
        {
            float c = Mathf.Cos(rotation), sn = Mathf.Sin(rotation);
            float minU = float.MaxValue, maxU = float.MinValue, minV = float.MaxValue, maxV = float.MinValue;
            foreach (var corner in new[] { new Vector2(-0.5f, -0.5f), new Vector2(0.5f, -0.5f), new Vector2(0.5f, 0.5f), new Vector2(-0.5f, 0.5f) })
            {
                var d = Vector2.Scale(corner, size);
                var m = new Vector2(c * d.x - sn * d.y, sn * d.x + c * d.y);
                var uv = m_Shape.DesignToUV(m, center);
                float du = MathUtil.WrapDelta(uv.x - center.x);
                minU = Mathf.Min(minU, du); maxU = Mathf.Max(maxU, du);
                minV = Mathf.Min(minV, uv.y); maxV = Mathf.Max(maxV, uv.y);
            }
            var box = BoxFromUV(center.x + minU - 0.01f, center.x + maxU + 0.01f, minV - 0.01f, maxV + 0.01f, 1f);
            Begin(kImage);
            s_CS.SetTexture(kImage, k_Image, depthMap);
            s_CS.SetVector(k_DesignCenter, new Vector4(center.x, center.y, c, sn));
            s_CS.SetVector(k_DesignParams, new Vector4(m_Shape.Rxz, m_Shape.MeridianRadius, 1f, 0f));
            s_CS.SetVector(k_ImageParams, new Vector4(size.x, size.y, bandFrom, bandTo));
            Run(kImage, box, ShapeVec(2f, false));
        }

        /// <summary>Uncarved: solid flesh everywhere.</summary>
        public void Reset()
        {
            Begin(kFill);
            Run(kFill, new Box { I0 = 0, J0 = 0, K0 = 0, NI = W, NJ = H, NK = D }, ShapeVec(2f, false));
            m_Dirty.Clear();
            m_Dirty.Add(new RectInt(0, 0, W, H));
            Flush();
        }

        void MarkAll()
        {
            m_Dirty.Clear();
            m_Dirty.Add(new RectInt(0, 0, W, H));
            Version++;
        }

        // ---- Derived textures ---------------------------------------------------------------------------

        /// <summary>Brings the render copy and the summary up to date with this frame's tools.</summary>
        public void Flush()
        {
            if (m_Dirty.Count == 0) return;
            // Many small boxes: just do the bounding rows across the whole ring.
            if (m_Dirty.Count > 6)
            {
                int j0 = H, j1 = 0;
                foreach (var r in m_Dirty) { j0 = Mathf.Min(j0, r.y); j1 = Mathf.Max(j1, r.yMax); }
                m_Dirty.Clear();
                m_Dirty.Add(new RectInt(0, j0, W, j1 - j0));
            }
            m_Cmd.Clear();
            m_Cmd.SetViewProjectionMatrices(Matrix4x4.identity, m_Proj);
            m_Cmd.SetRenderTarget(Summary, 0);
            m_Props.Clear();
            m_Props.SetTexture(k_VolSrc, Storage);
            m_Props.SetVector(k_VolDims, new Vector4(W, H, D, 0));
            foreach (var r in m_Dirty) DrawRect(r, 1);
            m_Cmd.GenerateMips(Summary);
            Graphics.ExecuteCommandBuffer(m_Cmd);
            m_Cmd.Clear();
            m_Dirty.Clear();
        }

        void DrawRect(RectInt r, int pass)
        {
            float u0 = r.x / (float)W, u1 = r.xMax / (float)W;
            float v0 = r.y / (float)H, v1 = r.yMax / (float)H;
            if (u1 - u0 >= 1f) { Quad(0f, 1f, v0, v1, pass); return; }
            float shift = Mathf.Floor(u0);
            u0 -= shift; u1 -= shift;
            Quad(u0, Mathf.Min(u1, 1f), v0, v1, pass);
            if (u1 > 1f) Quad(0f, u1 - 1f, v0, v1, pass);
        }

        void Quad(float u0, float u1, float v0, float v1, int pass)
        {
            var m = Matrix4x4.TRS(new Vector3(u0, v0, 0), Quaternion.identity, new Vector3(u1 - u0, v1 - v0, 1));
            m_Cmd.DrawMesh(m_Quad, m, m_Blit, 0, pass, m_Props);
        }

        // ---- Snapshots (undo, saving) --------------------------------------------------------------------

        public RenderTexture NewSnapshot() => Make3D(W, H, D, StorageFormat, true, FilterMode.Bilinear, "CarveSnapshot");

        /// <summary>Copies the current state into <paramref name="dst"/> (a <see cref="NewSnapshot"/>), by compute.</summary>
        public void SnapshotTo(RenderTexture dst)
        {
            Begin(kFromSnap);
            s_CS.SetTexture(kFromSnap, k_Vol, dst);
            s_CS.SetTexture(kFromSnap, k_Snap, Storage);
            s_CS.SetInts(k_BoxMin, 0, 0, 0, 0);
            s_CS.SetInts(k_BoxSize, W, H, D, 0);
            s_CS.Dispatch(kFromSnap, (W + 7) / 8, (H + 7) / 8, (D + 3) / 4);
        }

        /// <summary>Restores a state saved by <see cref="SnapshotTo"/> (or an uploaded R8 volume).</summary>
        public void RestoreFrom(Texture src)
        {
            Begin(kFromSnap);
            s_CS.SetTexture(kFromSnap, k_Snap, src);
            Run(kFromSnap, new Box { I0 = 0, J0 = 0, K0 = 0, NI = W, NJ = H, NK = D }, ShapeVec(2f, false));
            MarkAll();
            Flush();
        }

        /// <summary>Reads the whole volume back as W*H*D bytes (x fastest, then y, then z).</summary>
        public void ReadBytes(Action<byte[]> done)
        {
            var snap = NewSnapshot();
            SnapshotTo(snap);
            bool asFloat = s_Float;
            AsyncGPUReadback.Request(snap, 0, 0, W, 0, H, 0, D, asFloat ? TextureFormat.RFloat : TextureFormat.R8, req =>
            {
                byte[] data = null;
                if (!req.hasError)
                {
                    data = new byte[W * H * D];
                    for (int z = 0; z < req.layerCount && z < D; z++)
                    {
                        if (asFloat)
                        {
                            var f = req.GetData<float>(z);
                            int o = z * W * H;
                            for (int i = 0; i < W * H; i++) data[o + i] = (byte)(Mathf.Clamp01(f[i]) * 255f + 0.5f);
                        }
                        else Unity.Collections.NativeArray<byte>.Copy(req.GetData<byte>(z), 0, data, z * W * H, W * H);
                    }
                }
                snap.Release();
                ObjectUtil.SafeDestroy(snap);
                done(data);
            });
        }

        /// <summary>Loads a state read by <see cref="ReadBytes"/>.</summary>
        public void LoadBytes(byte[] data)
        {
            if (data == null || data.Length != W * H * D) return;
            var tex = new Texture3D(W, H, D, TextureFormat.R8, false) { filterMode = FilterMode.Point };
            tex.SetPixelData(data, 0);
            tex.Apply(false, false);
            RestoreFrom(tex);
            ObjectUtil.SafeDestroy(tex);
        }

        // ---- Cut-free pieces ---------------------------------------------------------------------------

        /// <summary>Down-res solid flags (DW x DH x DD floats, 1 = flesh) for finding cut-free pieces.</summary>
        public void RequestSolidCells(Action<float[]> done)
        {
            Begin(kDown);
            s_CS.SetTexture(kDown, k_DownTex, m_Down);
            s_CS.Dispatch(kDown, (DW + 7) / 8, (DH + 7) / 8, (DD + 3) / 4);
            AsyncGPUReadback.Request(m_Down, 0, 0, DW, 0, DH, 0, DD, TextureFormat.RFloat, req =>
            {
                if (req.hasError) { done(null); return; }
                var data = new float[DW * DH * DD];
                for (int z = 0; z < req.layerCount && z < DD; z++)
                    Unity.Collections.NativeArray<float>.Copy(req.GetData<float>(z), 0, data, z * DW * DH, DW * DH);
                done(data);
            });
        }

        /// <summary>Removes the cells labelled 2 (cut-free pieces) from the volume.</summary>
        public void ClearIslands(byte[] labels)
        {
            if (m_Labels == null) m_Labels = new Texture3D(DW, DH, DD, TextureFormat.R8, false) { filterMode = FilterMode.Point };
            m_Labels.SetPixelData(labels, 0);
            m_Labels.Apply(false, false);
            Begin(kClear);
            s_CS.SetTexture(kClear, k_Labels, m_Labels);
            Run(kClear, new Box { I0 = 0, J0 = 0, K0 = 0, NI = W, NJ = H, NK = D }, ShapeVec(2f, false));
            MarkAll();
        }

        public void Dispose()
        {
            void Free(RenderTexture rt) { if (rt != null) { rt.Release(); ObjectUtil.SafeDestroy(rt); } }
            Free(Storage);
            Free(m_Down);
            Free(Summary);
            Storage = Render = Summary = m_Down = null;
            if (ShellPos != null) ObjectUtil.SafeDestroy(ShellPos);
            if (m_Labels != null) ObjectUtil.SafeDestroy(m_Labels);
            if (m_Blit != null) ObjectUtil.SafeDestroy(m_Blit);
            m_Cmd.Release();
        }
    }
}
