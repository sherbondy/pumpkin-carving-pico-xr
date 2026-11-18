using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PumpkinCarving
{
    /// <summary>
    /// A procedurally generated pumpkin. Carvable pumpkins own a <see cref="CarveCanvas"/>;
    /// decorative ones can share a pre-carved mask.
    /// Hierarchy:
    ///   Pumpkin (this)        — origin at the pumpkin's centre
    ///     Outer / Inner        — shell meshes
    ///     StemPivot / Stem     — re-parented onto the lid when the lid is cut free
    ///     Candle               — sits on the floor of the cavity
    /// </summary>
    public sealed class Pumpkin : MonoBehaviour
    {
        public PumpkinShape Shape { get; private set; }
        public CarveCanvas Canvas { get; private set; }
        public Candle Candle { get; private set; }
        public MeshCollider ShellCollider { get; private set; }
        public Transform StemPivot { get; private set; }
        public MeshRenderer OuterRenderer => m_Outer;
        public float BottomOffset { get; private set; }
        public bool IsCarvable => Canvas != null;
        public bool LidRemoved { get; set; }
        public float Variant { get; private set; }

        /// <summary>Clipped by the immersive reveal (environment pumpkins).</summary>
        public bool RevealAffected { get; set; }

        /// <summary>External mask for decorative jack-o'-lanterns.</summary>
        public Texture StaticMask { get; set; }

        MeshRenderer m_Outer, m_Inner, m_Stem;
        PumpkinCarver m_Carver;
        MaterialPropertyBlock m_Mpb;
        Mesh m_OuterMesh, m_InnerMesh, m_StemMesh;
        static Material s_Shell, s_Flesh, s_Stem, s_ShellVol, s_FleshVol;

        static readonly int k_CarveMask = Shader.PropertyToID("_CarveMask");
        static readonly int k_SkinBake = Shader.PropertyToID("_SkinBake");

        /// <summary>The skin's noise, baked once in UV space (sampled instead of computed per pixel).</summary>
        public RenderTexture SkinBake { get; private set; }
        static readonly int k_Shape = Shader.PropertyToID("_Shape");
        static readonly int k_CandlePos = Shader.PropertyToID("_CandlePosWS");
        static readonly int k_CandleColor = Shader.PropertyToID("_CandleColor");
        static readonly int k_Variant = Shader.PropertyToID("_Variant");
        static readonly int k_Reveal = Shader.PropertyToID("_RevealAffected");

        public static readonly List<Pumpkin> All = new List<Pumpkin>();

        public static Material ShellMaterial => s_Shell != null ? s_Shell : s_Shell = PumpkinAssets.NewMaterial("PumpkinCarving/PumpkinShell", "PumpkinShell");
        public static Material FleshMaterial => s_Flesh != null ? s_Flesh : s_Flesh = PumpkinAssets.NewMaterial("PumpkinCarving/PumpkinFlesh", "PumpkinFlesh");
        public static Material StemMaterial => s_Stem != null ? s_Stem : s_Stem = PumpkinAssets.NewMaterial("PumpkinCarving/PumpkinStem", "PumpkinStem");
        /// <summary>Carvable pumpkins render their wall from the 3D carve volume.</summary>
        static Material ShellVolumeMaterial => s_ShellVol != null ? s_ShellVol : s_ShellVol = VolumeVariant("PumpkinCarving/PumpkinShell", "PumpkinShellVolume");
        static Material FleshVolumeMaterial => s_FleshVol != null ? s_FleshVol : s_FleshVol = VolumeVariant("PumpkinCarving/PumpkinFlesh", "PumpkinFleshVolume");

        static Material VolumeVariant(string shader, string name)
        {
            var m = PumpkinAssets.NewMaterial(shader, name);
            m.EnableKeyword("_VOLUME");
            m.SetFloat("_Volume", 1f);
            return m;
        }

        // Region highlight, lid and photo print state (carvable pumpkins).
        public Texture Regions { get; set; }
        public int GlowRegion { get; set; }
        public float GlowAmount { get; set; }
        Texture2D m_LidMask;
        Texture m_PrintTex;
        Vector4 m_PrintParams, m_PrintSize;
        /// <summary>Skin colours of this variety (see PumpkinVariety).</summary>
        public Vector4 SkinA, SkinB, SkinParams;
        public PumpkinKind Kind { get; set; }

        static readonly int k_CarveVol = Shader.PropertyToID("_CarveVol");
        static readonly int k_CarveMarks = Shader.PropertyToID("_CarveMarks");
        static readonly int k_Regions = Shader.PropertyToID("_Regions");
        static readonly int k_RegionsTexel = Shader.PropertyToID("_Regions_TexelSize");
        static readonly int k_MaskTexel = Shader.PropertyToID("_CarveMask_TexelSize");
        static readonly int k_RegionParams = Shader.PropertyToID("_RegionParams");
        static readonly int k_LidMask = Shader.PropertyToID("_LidMask");
        static readonly int k_LidSeated = Shader.PropertyToID("_LidSeated");
        static readonly int k_PhotoTex = Shader.PropertyToID("_PhotoTex");
        static readonly int k_PhotoParams = Shader.PropertyToID("_PhotoParams");
        static readonly int k_PhotoSize = Shader.PropertyToID("_PhotoSize");
        static readonly int k_VolDims = Shader.PropertyToID("_VolDims");
        static readonly int k_SkinA = Shader.PropertyToID("_SkinA");
        static readonly int k_SkinB = Shader.PropertyToID("_SkinB");
        static readonly int k_SkinParams = Shader.PropertyToID("_SkinParams");

        public static Pumpkin Create(string name, PumpkinParams p, bool carvable, int detail, Transform parent = null)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            var pk = go.AddComponent<Pumpkin>();
            pk.Build(p, carvable, detail);
            return pk;
        }

        /// <param name="detail">0 = background, 1 = medium, 2 = hero.</param>
        public void Build(PumpkinParams p, bool carvable, int detail)
        {
            Shape = new PumpkinShape(p);
            Variant = MathUtil.Hash01(p.seed * 7 + 99) * 10f;
            m_Mpb = new MaterialPropertyBlock();
            int segU = detail >= 2 ? 192 : detail == 1 ? 96 : 48;
            int segV = detail >= 2 ? 96 : detail == 1 ? 48 : 24;

            m_OuterMesh = PumpkinMeshBuilder.BuildShell(Shape, segU, segV, false);
            m_Outer = MakePart("Outer", m_OuterMesh, carvable ? ShellVolumeMaterial : ShellMaterial, transform);
            // Fine meridian streaks need ~2 texels per stripe on a carving pumpkin seen up close.
            ProceduralBake.Release(SkinBake);
            SkinBake = carvable ? ProceduralBake.Skin(m_OuterMesh, Variant, 2048, 512)
                : ProceduralBake.Skin(m_OuterMesh, Variant, detail >= 1 ? 512 : 256, detail >= 1 ? 128 : 64);
            m_Outer.shadowCastingMode = ShadowCastingMode.On;

            if (carvable || detail >= 1)
            {
                m_InnerMesh = PumpkinMeshBuilder.BuildShell(Shape, segU / 2, segV / 2, true);
                m_Inner = MakePart("Inner", m_InnerMesh, carvable ? FleshVolumeMaterial : FleshMaterial, transform);
                m_Inner.shadowCastingMode = ShadowCastingMode.Off;
            }

            StemPivot = new GameObject("StemPivot").transform;
            StemPivot.SetParent(transform, false);
            m_StemMesh = PumpkinMeshBuilder.BuildStem(Shape);
            m_Stem = MakePart("Stem", m_StemMesh, StemMaterial, StemPivot);

            BottomOffset = -Shape.BottomY();

            if (carvable)
            {
                Canvas = new CarveCanvas(Shape, PumpkinAssets.FindShader("Hidden/PumpkinCarving/CarveBrush"));
                ShellCollider = m_Outer.gameObject.AddComponent<MeshCollider>();
                ShellCollider.sharedMesh = m_OuterMesh;
            }

            var candleGo = new GameObject("Candle");
            candleGo.transform.SetParent(transform, false);
            // Candle stands on the cavity floor.
            float floorY = Shape.Evaluate(0f, 1f, Shape.Thickness).y;
            candleGo.transform.localPosition = new Vector3(0f, floorY + 0.004f, 0f);
            Candle = candleGo.AddComponent<Candle>();
            Candle.Build(Shape.Rxz / 0.145f);

            if (!All.Contains(this)) All.Add(this);
            ApplyProperties();
        }

        MeshRenderer MakePart(string partName, Mesh mesh, Material mat, Transform parent)
        {
            var go = new GameObject(partName);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return mr;
        }

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() => All.Remove(this);

        void LateUpdate()
        {
            Canvas?.Flush();
            ApplyProperties();
        }

        public Texture CurrentMask => Canvas != null ? Canvas.Mask : StaticMask != null ? StaticMask : Texture2D.blackTexture;

        public Vector3 FlameWorldPosition => Candle != null ? Candle.FlamePosition : transform.position;

        /// <summary>Pushes per-pumpkin state into the shared materials.</summary>
        public void ApplyProperties()
        {
            if (m_Mpb == null || Shape == null) return;
            var flame = FlameWorldPosition;
            float intensity = Candle != null ? Candle.Intensity : 0f;
            m_Mpb.Clear();
            m_Mpb.SetTexture(k_CarveMask, CurrentMask);
            if (SkinBake != null) m_Mpb.SetTexture(k_SkinBake, SkinBake);
            m_Mpb.SetVector(k_Shape, Shape.ShaderShape);
            m_Mpb.SetVector(k_CandlePos, new Vector4(flame.x, flame.y, flame.z, intensity));
            m_Mpb.SetColor(k_CandleColor, Candle != null ? Candle.LightColor : Color.black);
            m_Mpb.SetFloat(k_Variant, Variant);
            m_Mpb.SetFloat(k_Reveal, RevealAffected ? 1f : 0f);
            m_Mpb.SetVector(k_SkinA, SkinA);
            m_Mpb.SetVector(k_SkinB, SkinB);
            m_Mpb.SetVector(k_SkinParams, SkinParams);
            var mask = CurrentMask;
            m_Mpb.SetVector(k_MaskTexel, new Vector4(1f / mask.width, 1f / mask.height, mask.width, mask.height));
            if (Canvas != null)
            {
                m_Mpb.SetTexture(k_CarveVol, Canvas.Volume.Render);
                m_Mpb.SetTexture(k_CarveMarks, Canvas.Marks);
                m_Mpb.SetVector(k_VolDims, new Vector4(CarveVolume.W, CarveVolume.H, CarveVolume.D, 0f));
                var regions = Regions != null ? Regions : Texture2D.blackTexture;
                m_Mpb.SetTexture(k_Regions, regions);
                m_Mpb.SetVector(k_RegionsTexel, new Vector4(1f / regions.width, 1f / regions.height, regions.width, regions.height));
                m_Mpb.SetVector(k_RegionParams, new Vector4(GlowRegion, GlowAmount, Time.time, 0f));
                m_Mpb.SetTexture(k_LidMask, m_LidMask != null ? (Texture)m_LidMask : Texture2D.blackTexture);
                var carver = m_Carver != null ? m_Carver : m_Carver = GetComponent<PumpkinCarver>();
                m_Mpb.SetFloat(k_LidSeated, m_LidMask != null && carver != null && carver.Lid != null && carver.LidOn ? 1f : 0f);
                m_Mpb.SetTexture(k_PhotoTex, m_PrintTex != null ? m_PrintTex : Texture2D.blackTexture);
                m_Mpb.SetVector(k_PhotoParams, m_PrintParams);
                m_Mpb.SetVector(k_PhotoSize, m_PrintTex != null ? m_PrintSize : Vector4.zero);
            }
            if (m_Outer != null) m_Outer.SetPropertyBlock(m_Mpb);
            if (m_Inner != null) m_Inner.SetPropertyBlock(m_Mpb);
            if (m_Stem != null) m_Stem.SetPropertyBlock(m_Mpb);
        }

        /// <summary>Marks the lid's patch of the shell (dilated a cell), hidden while the lid sits on it.</summary>
        public void SetLidMask(Island lid, int w, int h)
        {
            if (m_LidMask != null) ObjectUtil.SafeDestroy(m_LidMask);
            m_LidMask = null;
            if (lid == null) return;
            var px = new byte[w * h];
            foreach (int packed in lid.Pixels)
            {
                int x = packed % (w * 2) % w, y = packed / (w * 2);
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int yy = y + dy;
                    if (yy < 0 || yy >= h) continue;
                    px[yy * w + (x + dx + w) % w] = 255;
                }
            }
            m_LidMask = new Texture2D(w, h, TextureFormat.R8, false, true) { filterMode = FilterMode.Point, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp };
            m_LidMask.SetPixelData(px, 0);
            m_LidMask.Apply(false, true);
        }

        /// <summary>Lays a picture on the skin like a paper print (null removes it).</summary>
        public void SetPrint(Texture tex, Vector2 centerUV, float rotation, Vector2 size, float opacity)
        {
            m_PrintTex = tex;
            m_PrintParams = new Vector4(centerUV.x, centerUV.y, Mathf.Cos(rotation), Mathf.Sin(rotation));
            m_PrintSize = new Vector4(size.x, size.y, opacity, 0f);
        }

        // ---- Geometry queries ---------------------------------------------------------------------

        public Vector3 SurfacePoint(Vector2 uv, float depth = 0f) => transform.TransformPoint(Shape.Evaluate(uv.x, uv.y, depth));
        public Vector3 SurfaceNormal(Vector2 uv) => transform.TransformDirection(Shape.Normal(uv.x, uv.y)).normalized;

        /// <summary>Ray against the outer shell. Returns the shell UV of the hit.</summary>
        public bool Raycast(Ray ray, float maxDistance, out RaycastHit hit)
        {
            hit = default;
            return ShellCollider != null && ShellCollider.Raycast(ray, out hit, maxDistance);
        }

        Vector2 m_FocusDir;
        float m_FocusV, m_FocusWeight;

        /// <summary>Records carving at <paramref name="uv"/> (weighted by how much), so exports can face the carving.</summary>
        public void NoteCarving(Vector2 uv, float weight)
        {
            if (weight <= 0f) return;
            float a = uv.x * MathUtil.TwoPi;
            m_FocusDir += new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * weight;
            m_FocusV += uv.y * weight;
            m_FocusWeight += weight;
        }

        /// <summary>The middle of the carving so far (UV), if anything has been carved.</summary>
        public bool TryGetCarveFocus(out Vector2 uv)
        {
            uv = default;
            if (m_FocusWeight <= 0f || m_FocusDir.sqrMagnitude < 1e-8f) return false;
            float a = Mathf.Atan2(m_FocusDir.y, m_FocusDir.x);
            uv = new Vector2(Mathf.Repeat(a / MathUtil.TwoPi, 1f), m_FocusV / m_FocusWeight);
            return true;
        }

        /// <summary>Radial penetration of a world point below the outer surface (positive = inside the skin).</summary>
        public float Penetration(Vector3 worldPoint, out Vector2 uv)
        {
            var local = transform.InverseTransformPoint(worldPoint);
            float d = Shape.RadialDepth(local, out uv);
            return -d * transform.lossyScale.x;
        }

        /// <summary>Front-facing UV (the side of the pumpkin that faces a world position).</summary>
        public Vector2 FacingUV(Vector3 worldPos, float v = 0.53f)
        {
            var local = transform.InverseTransformPoint(worldPos);
            float phi = Mathf.Atan2(local.z, local.x);
            if (phi < 0f) phi += MathUtil.TwoPi;
            return new Vector2(phi / MathUtil.TwoPi, v);
        }

        void OnDestroy()
        {
            All.Remove(this);
            Canvas?.Dispose();
            if (m_LidMask != null) ObjectUtil.SafeDestroy(m_LidMask);
            ProceduralBake.Release(SkinBake);
            ObjectUtil.SafeDestroy(m_OuterMesh);
            ObjectUtil.SafeDestroy(m_InnerMesh);
            ObjectUtil.SafeDestroy(m_StemMesh);
        }
    }
}
