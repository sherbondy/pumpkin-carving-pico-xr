using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PumpkinCarving
{
    /// <summary>Parameters for a single brush application on the shell's surface.</summary>
    public struct BrushStroke
    {
        public float Radius;        // metres on the surface
        public float Softness;      // edge anti-aliasing width (m)
        public Vector4 Value;       // R cut, G depth fraction, B guide
        public ColorWriteMask Mask;
        public int Profile;         // 0 flat, 1 bowl, 2 soft dot
        public bool Erase;          // restore / erase instead of carve / mark
        public bool Ink;            // marker ink (marks R)

        public static BrushStroke Cut(float radius) => new BrushStroke
        { Radius = radius, Softness = 0.0009f, Value = new Vector4(1, 0, 0, 0), Mask = ColorWriteMask.Red };

        public static BrushStroke Depth(float radius, float depth, int profile = 1) => new BrushStroke
        { Radius = radius, Softness = 0.0008f, Value = new Vector4(0, depth, 0, 0), Mask = ColorWriteMask.Green, Profile = profile };

        public static BrushStroke Guide(float radius) => new BrushStroke
        { Radius = radius, Softness = 0.0004f, Value = new Vector4(0, 0, 1, 0), Mask = ColorWriteMask.Blue, Profile = 2 };

        public static BrushStroke Restore(float radius) => new BrushStroke
        { Radius = radius, Softness = 0.002f, Value = Vector4.zero, Mask = ColorWriteMask.Red | ColorWriteMask.Green | ColorWriteMask.Blue, Erase = true };

        public static BrushStroke Marker(float radius) => new BrushStroke
        { Radius = radius, Softness = 0.0005f, Value = new Vector4(1, 0, 0, 0), Mask = ColorWriteMask.Red, Ink = true };

        /// <summary>Takes marker ink off the skin (nothing else: no carving, no stencil dots).</summary>
        public static BrushStroke InkEraser(float radius) => new BrushStroke
        { Radius = radius, Softness = 0.0008f, Value = Vector4.zero, Mask = ColorWriteMask.Red, Ink = true, Erase = true };
    }

    /// <summary>
    /// Everything carved and drawn on one pumpkin:
    ///  - the wall itself, a 3D volume (<see cref="CarveVolume"/>): every cut, gouge and etch;
    ///  - <see cref="Marks"/>, a UV-space RGBA texture of what's drawn on the skin (R marker ink,
    ///    B pounced stencil guides).
    /// Surface brushes (stencils, auto-carve) keep their 2D form: cuts go straight through the wall,
    /// depth brushes in to their depth. Hand tools carve the volume directly with their 3D shape.
    /// Undo snapshots both.
    /// </summary>
    public sealed class CarveCanvas : IDisposable
    {
        public const int MarksWidth = 1024;
        public const int MarksHeight = 512;
        static int UndoLevels => CarveVolume.UndoLevels;

        public CarveVolume Volume { get; private set; }
        /// <summary>Per-column carve summary (R open through, G carved depth): shadows, light, exports.</summary>
        public RenderTexture Mask => Volume.Summary;
        /// <summary>Drawn on the skin: R marker ink, B stencil guides.</summary>
        public RenderTexture Marks { get; private set; }
        public int Version { get; private set; }
        /// <summary>Counts anything that put flesh back (undo, regrow), which can rejoin a cut-free piece.</summary>
        public int RestoreCount { get; private set; }
        public PumpkinShape Shape => m_Shape;

        readonly PumpkinShape m_Shape;
        readonly Shader m_Shader;
        readonly Mesh m_Quad;
        readonly CommandBuffer m_Cmd = new CommandBuffer { name = "PumpkinMarks" };
        readonly MaterialPropertyBlock m_Props = new MaterialPropertyBlock();
        readonly Dictionary<int, Material> m_Materials = new Dictionary<int, Material>();
        readonly Vector4[] m_PolyBuffer = new Vector4[128];
        readonly RenderTexture[] m_UndoVol = new RenderTexture[8];
        readonly RenderTexture[] m_UndoMarks = new RenderTexture[8];
        readonly Matrix4x4 m_Proj;
        int m_UndoHead, m_UndoCount;
        bool m_MipsDirty;

        static readonly int k_SegAB = Shader.PropertyToID("_SegAB");
        static readonly int k_SegMetric = Shader.PropertyToID("_SegMetric");
        static readonly int k_Value = Shader.PropertyToID("_Value");
        static readonly int k_Profile = Shader.PropertyToID("_Profile");
        static readonly int k_Poly = Shader.PropertyToID("_Poly");
        static readonly int k_PolyCount = Shader.PropertyToID("_PolyCount");
        static readonly int k_DesignCenter = Shader.PropertyToID("_DesignCenter");
        static readonly int k_DesignParams = Shader.PropertyToID("_DesignParams");
        static readonly int k_MainTex = Shader.PropertyToID("_MainTex");

        /// <summary>A stencil cut "through" goes this deep (past the inner wall).</summary>
        public const float Through = 1.3f;

        public CarveCanvas(PumpkinShape shape, Shader brushShader)
        {
            m_Shape = shape;
            m_Shader = brushShader;
            m_Quad = ProcMesh.UnitQuad();
            Volume = new CarveVolume(shape);
            Marks = CreateMarksTexture("CarveMarks");
            m_Proj = GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(0, 1, 0, 1, -1, 1), false);
            ClearMarks(ColorWriteMask.All);
        }

        static RenderTexture CreateMarksTexture(string name)
        {
            var rt = new RenderTexture(MarksWidth, MarksHeight, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
            {
                name = name,
                useMipMap = true,
                autoGenerateMips = false,
                wrapModeU = TextureWrapMode.Repeat,
                wrapModeV = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 0,
            };
            rt.Create();
            return rt;
        }

        // ---- Marks (2D) ---------------------------------------------------------------------------------

        Material GetMaterial(bool erase, ColorWriteMask mask)
        {
            int key = (erase ? 100 : 0) + (int)mask;
            if (!m_Materials.TryGetValue(key, out var m) || m == null)
            {
                m = new Material(m_Shader) { hideFlags = HideFlags.HideAndDontSave };
                m.SetFloat("_BlendOp", (float)(erase ? BlendOp.Min : BlendOp.Max));
                m.SetFloat("_ColorMask", (float)mask);
                m_Materials[key] = m;
            }
            return m;
        }

        void Begin()
        {
            m_Cmd.Clear();
            m_Cmd.SetRenderTarget(Marks, 0);
            m_Cmd.SetViewProjectionMatrices(Matrix4x4.identity, m_Proj);
        }

        void End()
        {
            Graphics.ExecuteCommandBuffer(m_Cmd);
            m_Cmd.Clear();
            m_MipsDirty = true;
            Version++;
        }

        void DrawRect(Material mat, int pass, float u0, float u1, float v0, float v1)
        {
            var m = Matrix4x4.TRS(new Vector3(u0, v0, 0), Quaternion.identity, new Vector3(u1 - u0, v1 - v0, 1));
            m_Cmd.DrawMesh(m_Quad, m, mat, 0, pass, m_Props);
        }

        void DrawWrapped(Material mat, int pass, float minU, float maxU, float minV, float maxV)
        {
            minV = Mathf.Clamp01(minV);
            maxV = Mathf.Clamp01(maxV);
            if (maxV <= minV) return;
            if (maxU - minU >= 1f)
            {
                DrawRect(mat, pass, 0f, 1f, minV, maxV);
                return;
            }
            float shift = Mathf.Floor(minU);
            minU -= shift;
            maxU -= shift;
            DrawRect(mat, pass, minU, maxU, minV, maxV);
            if (maxU > 1f) DrawRect(mat, pass, minU - 1f, maxU - 1f, minV, maxV);
        }

        static ColorWriteMask MarksChannel(in BrushStroke s) => s.Ink ? ColorWriteMask.Red : ColorWriteMask.Blue;

        void MarkSegment(Vector2 a, Vector2 b, in BrushStroke s, ColorWriteMask channel)
        {
            var bu = new Vector2(a.x + MathUtil.WrapDelta(b.x - a.x), b.y);
            var mid = (a + bu) * 0.5f;
            var metric = m_Shape.Metric(Mathf.Repeat(mid.x, 1f), Mathf.Clamp(mid.y, 0.02f, 0.98f));
            float reach = s.Radius + s.Softness * 2f;
            float ru = reach / metric.x, rv = reach / metric.y;
            m_Props.Clear();
            m_Props.SetVector(k_SegAB, new Vector4(a.x, a.y, bu.x, bu.y));
            m_Props.SetVector(k_SegMetric, new Vector4(metric.x, metric.y, s.Radius, s.Softness));
            m_Props.SetVector(k_Value, channel == ColorWriteMask.Red ? new Vector4(s.Erase ? 0 : 1, 0, 0, 0) : new Vector4(0, 0, s.Erase ? 0 : 1, 0));
            m_Props.SetFloat(k_Profile, s.Profile);
            DrawWrapped(GetMaterial(s.Erase, channel), 0, Mathf.Min(a.x, bu.x) - ru, Mathf.Max(a.x, bu.x) + ru,
                Mathf.Min(a.y, bu.y) - rv, Mathf.Max(a.y, bu.y) + rv);
        }

        // ---- Brushes -----------------------------------------------------------------------------------

        /// <summary>Stamp a capsule between two UV points.</summary>
        public void Segment(Vector2 a, Vector2 b, in BrushStroke s)
        {
            if (IsMarks(s))
            {
                Begin();
                MarkSegment(a, b, s, MarksChannel(s));
                End();
                return;
            }
            VolumeSegment(a, b, s);
        }

        /// <summary>Stamp a polyline.</summary>
        public void Polyline(IReadOnlyList<Vector2> uvs, in BrushStroke s)
        {
            if (uvs.Count == 0) return;
            if (IsMarks(s))
            {
                Begin();
                var ch = MarksChannel(s);
                if (uvs.Count == 1) MarkSegment(uvs[0], uvs[0], s, ch);
                for (int i = 1; i < uvs.Count; i++) MarkSegment(uvs[i - 1], uvs[i], s, ch);
                End();
                return;
            }
            if (uvs.Count == 1) VolumeSegment(uvs[0], uvs[0], s);
            for (int i = 1; i < uvs.Count; i++) VolumeSegment(uvs[i - 1], uvs[i], s);
        }

        static bool IsMarks(in BrushStroke s) => s.Ink || s.Mask == ColorWriteMask.Blue;

        void VolumeSegment(Vector2 a, Vector2 b, in BrushStroke s)
        {
            if (s.Erase)
            {
                RestoreCount++;
                Volume.UVSegment(a, b, s.Radius, 2f, 0, true);
                if ((s.Mask & ColorWriteMask.Blue) != 0)
                {
                    Begin();
                    MarkSegment(a, b, s, ColorWriteMask.Blue);
                    MarkSegment(a, b, s, ColorWriteMask.Red);
                    End();
                }
            }
            else if ((s.Mask & ColorWriteMask.Red) != 0) Volume.UVSegment(a, b, s.Radius, Through, 0);
            else Volume.UVSegment(a, b, s.Radius, s.Value.y, s.Profile == 1 ? 1 : 0);
            Version++;
        }

        /// <summary>
        /// Fill a polygon given in design space (metres, +y towards the stem), wrapped onto the
        /// shell around <paramref name="centerUV"/> like a paper stencil.
        /// </summary>
        public void Polygon(IReadOnlyList<Vector2> design, Vector2 centerUV, float rotation, float scale, in BrushStroke s)
        {
            if (!IsMarks(s))
            {
                if (s.Erase) { RestoreCount++; Volume.UVPolygon(design, centerUV, rotation, scale, 2f, true); }
                else Volume.UVPolygon(design, centerUV, rotation, scale, (s.Mask & ColorWriteMask.Red) != 0 ? Through : s.Value.y);
                Version++;
                return;
            }
            int n = Mathf.Min(design.Count, 256);
            if (n < 3) return;
            float c = Mathf.Cos(rotation), sn = Mathf.Sin(rotation);
            float minU = float.MaxValue, maxU = float.MinValue, minV = float.MaxValue, maxV = float.MinValue;
            Array.Clear(m_PolyBuffer, 0, m_PolyBuffer.Length);
            for (int i = 0; i < n; i++)
            {
                var d = design[i];
                if ((i & 1) == 0) { m_PolyBuffer[i >> 1].x = d.x; m_PolyBuffer[i >> 1].y = d.y; }
                else { m_PolyBuffer[i >> 1].z = d.x; m_PolyBuffer[i >> 1].w = d.y; }
                var m = new Vector2(c * d.x - sn * d.y, sn * d.x + c * d.y) * scale;
                var uv = m_Shape.DesignToUV(m, centerUV);
                float du = MathUtil.WrapDelta(uv.x - centerUV.x);
                minU = Mathf.Min(minU, du); maxU = Mathf.Max(maxU, du);
                minV = Mathf.Min(minV, uv.y); maxV = Mathf.Max(maxV, uv.y);
            }
            float padU = (maxU - minU) * 0.08f + 0.004f, padV = (maxV - minV) * 0.08f + 0.004f;
            var ch = MarksChannel(s);
            Begin();
            m_Props.Clear();
            m_Props.SetVectorArray(k_Poly, m_PolyBuffer);
            m_Props.SetFloat(k_PolyCount, n);
            m_Props.SetVector(k_DesignCenter, new Vector4(centerUV.x, centerUV.y, c, sn));
            m_Props.SetVector(k_DesignParams, new Vector4(m_Shape.Rxz, m_Shape.MeridianRadius, scale, Mathf.Max(s.Softness, 0.0009f)));
            m_Props.SetVector(k_Value, ch == ColorWriteMask.Red ? new Vector4(s.Erase ? 0 : 1, 0, 0, 0) : new Vector4(0, 0, s.Erase ? 0 : 1, 0));
            DrawWrapped(GetMaterial(s.Erase, ch), 1, centerUV.x + minU - padU, centerUV.x + maxU + padU, minV - padV, maxV + padV);
            End();
        }

        /// <summary>Clears what's drawn on the skin in the given channels (R ink, B guides).</summary>
        public void ClearMarks(ColorWriteMask mask)
        {
            Begin();
            m_Props.Clear();
            m_Props.SetTexture(k_MainTex, Texture2D.whiteTexture);
            m_Props.SetVector(k_Value, Vector4.zero);
            DrawRect(GetMaterial(true, mask), 3, 0f, 1f, 0f, 1f);
            End();
            Flush();
        }

        /// <summary>
        /// Legacy entry point: Blue clears the stencil guides; Red, Green or both reset the carving too.
        /// </summary>
        public void ClearChannels(ColorWriteMask mask)
        {
            if ((mask & (ColorWriteMask.Red | ColorWriteMask.Green)) != 0) { Volume.Reset(); Version++; }
            if ((mask & ColorWriteMask.Blue) != 0) ClearMarks(ColorWriteMask.Blue);
        }

        /// <summary>Uncarved and unmarked.</summary>
        public void Clear()
        {
            Volume.Reset();
            ClearMarks(ColorWriteMask.All);
            Version++;
        }

        /// <summary>Brings the volume's derived textures and the marks' mips up to date (once a frame).</summary>
        public void Flush()
        {
            Volume.Flush();
            if (!m_MipsDirty) return;
            m_MipsDirty = false;
            Marks.GenerateMips();
        }

        // ---- 3D tools (pumpkin-local space) ------------------------------------------------------------------

        /// <summary>Carves (or restores) a capsule; see <see cref="CarveVolume.Capsule"/>.</summary>
        public void Capsule(Vector3 a, Vector3 b, float radius, float maxDepth = 2f, int region = -1, bool restore = false)
        {
            if (restore) RestoreCount++;
            Volume.Capsule(a, b, radius, maxDepth, region, restore);
            Version++;
        }

        /// <summary>A cookie cutter pushed in along its axis; see <see cref="CarveVolume.Prism"/>.</summary>
        public void Prism(Vector3 origin, Vector3 right, Vector3 up, Vector3 axis, IReadOnlyList<Vector2> poly, float kerf, float length)
        {
            Volume.Prism(origin, right, up, axis, poly, kerf, length);
            Version++;
        }

        /// <summary>A depth map laid on like a print; see <see cref="CarveVolume.Image"/>.</summary>
        public void Image(Texture depthMap, Vector2 center, float rotation, Vector2 size, float bandFrom = 0f, float bandTo = 1f)
        {
            Volume.Image(depthMap, center, rotation, size, bandFrom, bandTo);
            Version++;
        }

        /// <summary>Clears the marker ink.</summary>
        public void ClearInk() => ClearMarks(ColorWriteMask.Red);

        // ---- Undo -------------------------------------------------------------------------------------------

        public bool CanUndo => m_UndoCount > 0;

        public void PushUndo()
        {
            if (m_UndoVol[m_UndoHead] == null) m_UndoVol[m_UndoHead] = Volume.NewSnapshot();
            if (m_UndoMarks[m_UndoHead] == null) m_UndoMarks[m_UndoHead] = CreateMarksTexture("MarksUndo");
            Volume.SnapshotTo(m_UndoVol[m_UndoHead]);
            Graphics.CopyTexture(Marks, m_UndoMarks[m_UndoHead]);
            m_UndoHead = (m_UndoHead + 1) % UndoLevels;
            m_UndoCount = Mathf.Min(m_UndoCount + 1, UndoLevels);
        }

        public bool Undo()
        {
            if (m_UndoCount == 0) return false;
            m_UndoHead = (m_UndoHead - 1 + UndoLevels) % UndoLevels;
            m_UndoCount--;
            RestoreCount++;
            Volume.RestoreFrom(m_UndoVol[m_UndoHead]);
            Graphics.CopyTexture(m_UndoMarks[m_UndoHead], Marks);
            Version++;
            return true;
        }

        public void ClearUndo() => m_UndoCount = 0;

        // ---- Readback ------------------------------------------------------------------------------------

        /// <summary>Marker ink as a MarksWidth x MarksHeight byte map (row 0 = v 0), for finding drawn regions.</summary>
        public void RequestInkReadback(Action<byte[]> callback)
        {
            if (!SystemInfo.supportsAsyncGPUReadback) { callback?.Invoke(null); return; }
            AsyncGPUReadback.Request(Marks, 0, TextureFormat.RGBA32, req =>
            {
                byte[] ink = null;
                if (!req.hasError)
                {
                    var raw = req.GetData<byte>();
                    ink = new byte[MarksWidth * MarksHeight];
                    for (int i = 0; i < ink.Length; i++) ink[i] = raw[i * 4];
                }
                callback?.Invoke(ink);
            });
        }

        /// <summary>A copy of the summary that outlives this canvas (pre-carved patch lanterns, saved pumpkins).</summary>
        public RenderTexture BakeSummary()
        {
            Flush();
            var rt = new RenderTexture(CarveVolume.W, CarveVolume.H, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
            {
                name = "BakedCarve", useMipMap = true, autoGenerateMips = false,
                wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear,
            };
            rt.Create();
            Graphics.Blit(Volume.Summary, rt);
            rt.GenerateMips();
            return rt;
        }

        public void Dispose()
        {
            Volume?.Dispose();
            Volume = null;
            if (Marks != null) { Marks.Release(); ObjectUtil.SafeDestroy(Marks); Marks = null; }
            foreach (var rt in m_UndoVol)
                if (rt != null) { rt.Release(); ObjectUtil.SafeDestroy(rt); }
            foreach (var rt in m_UndoMarks)
                if (rt != null) { rt.Release(); ObjectUtil.SafeDestroy(rt); }
            foreach (var m in m_Materials.Values)
                if (m != null) ObjectUtil.SafeDestroy(m);
            m_Cmd.Release();
        }
    }
}
