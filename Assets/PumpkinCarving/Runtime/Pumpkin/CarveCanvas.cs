using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace PumpkinCarving
{
    /// <summary>Parameters for a single brush application.</summary>
    public struct BrushStroke
    {
        public float Radius;        // meters on the surface
        public float Softness;      // edge anti-aliasing width (m)
        public Vector4 Value;       // target value per channel (R cut, G depth, B guide)
        public ColorWriteMask Mask;
        public int Profile;         // 0 flat, 1 bowl, 2 soft dot
        public bool Erase;          // min-blend towards Value instead of max-blend

        public static BrushStroke Cut(float radius) => new BrushStroke
        { Radius = radius, Softness = 0.0009f, Value = new Vector4(1, 0, 0, 0), Mask = ColorWriteMask.Red };

        public static BrushStroke Depth(float radius, float depth, int profile = 1) => new BrushStroke
        { Radius = radius, Softness = 0.0008f, Value = new Vector4(0, depth, 0, 0), Mask = ColorWriteMask.Green, Profile = profile };

        public static BrushStroke Guide(float radius) => new BrushStroke
        { Radius = radius, Softness = 0.0004f, Value = new Vector4(0, 0, 1, 0), Mask = ColorWriteMask.Blue, Profile = 2 };

        public static BrushStroke Restore(float radius) => new BrushStroke
        { Radius = radius, Softness = 0.002f, Value = Vector4.zero, Mask = ColorWriteMask.Red | ColorWriteMask.Green | ColorWriteMask.Blue, Erase = true };
    }

    /// <summary>
    /// The carve state of one pumpkin: an RGBA mask in the shell's UV space
    /// (R = cut through, G = carved depth fraction, B = stencil guide marks).
    /// All writes happen on the GPU through small UV-space quads with max/min blending, so a
    /// stroke costs a few hundred pixels rather than a full-texture pass.
    /// </summary>
    public sealed class CarveCanvas : IDisposable
    {
        public const int Width = 2048;
        public const int Height = 1024;
        public const int ReadbackWidth = 1024;
        public const int ReadbackHeight = 512;
        const int UndoLevels = 8;

        public RenderTexture Mask { get; private set; }
        public int Version { get; private set; }
        public PumpkinShape Shape => m_Shape;

        readonly PumpkinShape m_Shape;
        readonly Shader m_Shader;
        readonly Mesh m_Quad;
        readonly CommandBuffer m_Cmd = new CommandBuffer { name = "PumpkinCarve" };
        readonly MaterialPropertyBlock m_Props = new MaterialPropertyBlock();
        readonly Dictionary<int, Material> m_Materials = new Dictionary<int, Material>();
        readonly Vector4[] m_PolyBuffer = new Vector4[128];
        readonly RenderTexture[] m_Undo = new RenderTexture[UndoLevels];
        readonly Matrix4x4 m_Proj;
        int m_UndoHead, m_UndoCount;
        bool m_MipsDirty;
        Material m_Down;

        static readonly int k_SegAB = Shader.PropertyToID("_SegAB");
        static readonly int k_SegMetric = Shader.PropertyToID("_SegMetric");
        static readonly int k_Value = Shader.PropertyToID("_Value");
        static readonly int k_Profile = Shader.PropertyToID("_Profile");
        static readonly int k_Poly = Shader.PropertyToID("_Poly");
        static readonly int k_PolyCount = Shader.PropertyToID("_PolyCount");
        static readonly int k_DesignCenter = Shader.PropertyToID("_DesignCenter");
        static readonly int k_DesignParams = Shader.PropertyToID("_DesignParams");
        static readonly int k_MainTex = Shader.PropertyToID("_MainTex");

        public CarveCanvas(PumpkinShape shape, Shader brushShader)
        {
            m_Shape = shape;
            m_Shader = brushShader;
            m_Quad = ProcMesh.UnitQuad();
            Mask = CreateMaskTexture("CarveMask");
            m_Proj = GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(0, 1, 0, 1, -1, 1), false);
            Clear();
        }

        static RenderTexture CreateMaskTexture(string name)
        {
            var rt = new RenderTexture(Width, Height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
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
            m_Cmd.SetRenderTarget(Mask, 0);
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

        public void Clear()
        {
            Begin();
            m_Cmd.ClearRenderTarget(false, true, Color.clear);
            End();
            Flush();
        }

        /// <summary>Stamp a capsule between two UV points.</summary>
        public void Segment(Vector2 a, Vector2 b, in BrushStroke s)
        {
            Begin();
            AddSegment(a, b, s);
            End();
        }

        /// <summary>Stamp a polyline in one command buffer.</summary>
        public void Polyline(IReadOnlyList<Vector2> uvs, in BrushStroke s)
        {
            if (uvs.Count == 0) return;
            Begin();
            if (uvs.Count == 1) AddSegment(uvs[0], uvs[0], s);
            for (int i = 1; i < uvs.Count; i++) AddSegment(uvs[i - 1], uvs[i], s);
            End();
        }

        void AddSegment(Vector2 a, Vector2 b, in BrushStroke s)
        {
            var bu = new Vector2(a.x + MathUtil.WrapDelta(b.x - a.x), b.y);
            var mid = (a + bu) * 0.5f;
            var metric = m_Shape.Metric(Mathf.Repeat(mid.x, 1f), Mathf.Clamp(mid.y, 0.02f, 0.98f));
            float reach = s.Radius + s.Softness * 2f;
            float ru = reach / metric.x, rv = reach / metric.y;
            m_Props.Clear();
            m_Props.SetVector(k_SegAB, new Vector4(a.x, a.y, bu.x, bu.y));
            m_Props.SetVector(k_SegMetric, new Vector4(metric.x, metric.y, s.Radius, s.Softness));
            m_Props.SetVector(k_Value, s.Value);
            m_Props.SetFloat(k_Profile, s.Profile);
            var mat = GetMaterial(s.Erase, s.Mask);
            DrawWrapped(mat, 0, Mathf.Min(a.x, bu.x) - ru, Mathf.Max(a.x, bu.x) + ru,
                Mathf.Min(a.y, bu.y) - rv, Mathf.Max(a.y, bu.y) + rv);
        }

        /// <summary>
        /// Fill a polygon given in design space (meters, +y towards the stem), wrapped onto the
        /// shell around <paramref name="centerUV"/> like a paper stencil.
        /// </summary>
        public void Polygon(IReadOnlyList<Vector2> design, Vector2 centerUV, float rotation, float scale, in BrushStroke s)
        {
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

            Begin();
            m_Props.Clear();
            m_Props.SetVectorArray(k_Poly, m_PolyBuffer);
            m_Props.SetFloat(k_PolyCount, n);
            m_Props.SetVector(k_DesignCenter, new Vector4(centerUV.x, centerUV.y, c, sn));
            m_Props.SetVector(k_DesignParams, new Vector4(m_Shape.Rxz, m_Shape.MeridianRadius, scale, Mathf.Max(s.Softness, 0.0009f)));
            m_Props.SetVector(k_Value, s.Value);
            var mat = GetMaterial(s.Erase, s.Mask);
            DrawWrapped(mat, 1, centerUV.x + minU - padU, centerUV.x + maxU + padU, minV - padV, maxV + padV);
            End();
        }

        /// <summary>Max-blend a full-canvas texture (e.g. detected islands) into the cut channel.</summary>
        public void StampTexture(Texture tex, in BrushStroke s)
        {
            Begin();
            m_Props.Clear();
            m_Props.SetTexture(k_MainTex, tex);
            m_Props.SetVector(k_Value, s.Value);
            DrawRect(GetMaterial(s.Erase, s.Mask), 3, 0f, 1f, 0f, 1f);
            End();
        }

        /// <summary>Resets the given channels to zero across the whole canvas.</summary>
        public void ClearChannels(ColorWriteMask mask) =>
            StampTexture(Texture2D.whiteTexture, new BrushStroke { Value = Vector4.zero, Mask = mask, Erase = true });

        /// <summary>Regenerates mips once per frame after edits (used by the parallax early-out).</summary>
        public void Flush()
        {
            if (!m_MipsDirty) return;
            m_MipsDirty = false;
            Mask.GenerateMips();
        }

        // ---- Undo -------------------------------------------------------------------------------

        public bool CanUndo => m_UndoCount > 0;

        public void PushUndo()
        {
            var rt = m_Undo[m_UndoHead];
            if (rt == null)
                rt = m_Undo[m_UndoHead] = CreateMaskTexture("CarveUndo");
            Graphics.CopyTexture(Mask, rt);
            m_UndoHead = (m_UndoHead + 1) % UndoLevels;
            m_UndoCount = Mathf.Min(m_UndoCount + 1, UndoLevels);
        }

        public bool Undo()
        {
            if (m_UndoCount == 0) return false;
            m_UndoHead = (m_UndoHead - 1 + UndoLevels) % UndoLevels;
            m_UndoCount--;
            Graphics.CopyTexture(m_Undo[m_UndoHead], Mask);
            Version++;
            return true;
        }

        public void ClearUndo() => m_UndoCount = 0;

        // ---- Readback ----------------------------------------------------------------------------

        /// <summary>
        /// Downsamples the cut channel (max filter) and reads it back asynchronously.
        /// The callback receives a ReadbackWidth x ReadbackHeight byte copy, row 0 = v 0.
        /// </summary>
        public void RequestCutReadback(Action<byte[]> callback)
        {
            if (!SystemInfo.supportsAsyncGPUReadback)
            {
                callback?.Invoke(null);
                return;
            }
            if (m_Down == null) m_Down = new Material(m_Shader) { hideFlags = HideFlags.HideAndDontSave };
            var dst = RenderTexture.GetTemporary(ReadbackWidth, ReadbackHeight, 0, RenderTextureFormat.R8, RenderTextureReadWrite.Linear);
            dst.filterMode = FilterMode.Point;
            Graphics.Blit(Mask, dst, m_Down, 2);
            AsyncGPUReadback.Request(dst, 0, TextureFormat.R8, req =>
            {
                byte[] data = null;
                if (!req.hasError)
                {
                    NativeArray<byte> raw = req.GetData<byte>();
                    data = raw.ToArray();
                }
                RenderTexture.ReleaseTemporary(dst);
                callback?.Invoke(data);
            });
        }

        public void Dispose()
        {
            if (Mask != null) { Mask.Release(); ObjectUtil.SafeDestroy(Mask); Mask = null; }
            foreach (var rt in m_Undo)
                if (rt != null) { rt.Release(); ObjectUtil.SafeDestroy(rt); }
            foreach (var m in m_Materials.Values)
                if (m != null) ObjectUtil.SafeDestroy(m);
            if (m_Down != null) ObjectUtil.SafeDestroy(m_Down);
            m_Cmd.Release();
        }
    }
}
