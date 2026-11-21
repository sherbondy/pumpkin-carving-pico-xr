using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PumpkinCarving
{
    /// <summary>
    /// An off-screen camera that frames the pumpkin for exports. Passthrough can't be captured, so
    /// in your room it brings a little studio: a gradient backdrop and a floor that catches the
    /// pumpkin's shadow and its jack-o'-lantern light. In Spooky Hollow the hollow is the backdrop.
    /// The panel, tools and room stand-ins are hidden for the shot (for that render only, so the
    /// headset view never changes).
    /// </summary>
    public sealed class PumpkinPhotographer : MonoBehaviour
    {
        PumpkinApp m_App;
        Camera m_Cam;
        GameObject m_Studio;
        Transform m_Floor;
        Material m_Backdrop, m_FloorMat;
        readonly List<Renderer> m_Hide = new List<Renderer>();
        readonly List<bool> m_WasEnabled = new List<bool>();

        public static PumpkinPhotographer Create(PumpkinApp app)
        {
            var go = new GameObject("Photographer");
            go.transform.SetParent(app.transform, false);
            var ph = go.AddComponent<PumpkinPhotographer>();
            ph.m_App = app;
            ph.Build();
            return ph;
        }

        void Build()
        {
            var camGo = new GameObject("ExportCamera");
            camGo.transform.SetParent(transform, false);
            m_Cam = camGo.AddComponent<Camera>();
            m_Cam.enabled = false;
            m_Cam.stereoTargetEye = StereoTargetEyeMask.None;
            m_Cam.clearFlags = CameraClearFlags.SolidColor;
            m_Cam.backgroundColor = new Color(0.01f, 0.01f, 0.02f, 1f);
            m_Cam.nearClipPlane = 0.02f;
            m_Cam.farClipPlane = 600f;
            m_Cam.allowHDR = false;
            m_Cam.allowMSAA = true;
            // Your hands are drawn for the headset (and test cameras), never into an export.
            m_Cam.cullingMask = ~(1 << HandVisuals.Layer);
            var data = camGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
            data.renderShadows = true;
            data.requiresDepthOption = CameraOverrideOption.Off;
            data.requiresColorOption = CameraOverrideOption.Off;

            m_Studio = new GameObject("PhotoStudio");
            m_Studio.transform.SetParent(transform, false);
            var sky = new GameObject("Backdrop");
            sky.transform.SetParent(m_Studio.transform, false);
            sky.transform.localScale = Vector3.one * 3f;
            sky.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Sphere("Backdrop", 1f, 48, 24);
            m_Backdrop = PumpkinAssets.NewMaterial("PumpkinCarving/Backdrop", "Backdrop");
            var skyMr = sky.AddComponent<MeshRenderer>();
            skyMr.sharedMaterial = m_Backdrop;
            skyMr.shadowCastingMode = ShadowCastingMode.Off;
            var floor = new GameObject("StudioFloor");
            floor.transform.SetParent(m_Studio.transform, false);
            floor.AddComponent<MeshFilter>().sharedMesh = ProcMesh.Disc("StudioFloor", 1f, 72, Color.white);
            m_FloorMat = PumpkinAssets.NewMaterial("PumpkinCarving/EnvLit", "StudioFloor");
            m_FloorMat.SetFloat("_Pattern", 1f);
            m_FloorMat.SetFloat("_PatternScale", 1.6f);
            m_FloorMat.SetFloat("_Rough", 0.8f);
            var floorMr = floor.AddComponent<MeshRenderer>();
            floorMr.sharedMaterial = m_FloorMat;
            floorMr.shadowCastingMode = ShadowCastingMode.Off;
            m_Floor = floor.transform;
            m_Studio.SetActive(false);
        }

        /// <summary>
        /// A flattering view from a little above, of the side that faces you (as the pumpkin stands
        /// on the turntable now), turned by <paramref name="azimuthDeg"/> around the stem.
        /// </summary>
        public Pose Frame(float azimuthDeg, out float fov)
        {
            fov = 30f;
            var bench = m_App.Bench;
            var p = bench.Pumpkin;
            var c = bench.PumpkinCenter;
            float scale = p != null ? p.transform.lossyScale.y : 1f;
            float r = p != null ? p.Shape.Rxz * scale : 0.15f;
            float top = p != null ? p.StemPivot.position.y + p.Shape.Params.stemLength * scale : c.y + 0.2f;
            float bottom = (p != null ? c.y - p.Shape.Ry * scale : c.y - 0.12f) - 0.035f;
            // The side of the pumpkin you're looking at right now, as you've turned it on the tray.
            var fwd = m_App.Head.transform.position - c;
            fwd.y = 0f;
            fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : -bench.transform.forward;
            fwd = Quaternion.AngleAxis(azimuthDeg, Vector3.up) * fwd;
            var target = new Vector3(c.x, (top + bottom) * 0.5f, c.z);
            float half = Mathf.Max((top - bottom) * 0.5f, r) * 1.3f;
            float dist = half / Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) + r * 0.4f;
            const float elevation = 14f;
            var dir = fwd * Mathf.Cos(elevation * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(elevation * Mathf.Deg2Rad);
            var pos = target + dir * dist;
            return new Pose(pos, Quaternion.LookRotation(target - pos, Vector3.up));
        }

        /// <summary>Collects what to hide; call when an export starts (UI and tools may rebuild between exports).</summary>
        public void Prepare()
        {
            m_Hide.Clear();
            void Add(GameObject go)
            {
                if (go == null) return;
                m_Hide.AddRange(go.GetComponentsInChildren<Renderer>(true));
            }
            if (m_App.Panel != null) Add(m_App.Panel.gameObject);
            if (m_App.PlaceHandle != null) Add(m_App.PlaceHandle.gameObject);
            if (m_App.HeightHandle != null) Add(m_App.HeightHandle.gameObject);
            Add(PointerCursors.Instance != null ? PointerCursors.Instance.gameObject : null);
            // The tool rack and floating tools, the tray's turn buttons and displayed pumpkins.
            if (m_App.Rack != null) Add(m_App.Rack.gameObject);
            if (m_App.Shelf != null) Add(m_App.Shelf.gameObject);
            Add(m_App.Bench.transform.Find("Button_TurnLeft")?.gameObject);
            Add(m_App.Bench.transform.Find("Button_TurnRight")?.gameObject);
            if (m_App.Carving != null) Add(m_App.Carving.transform.Find("ToolVisualizer")?.gameObject);
            if (m_App.Placement != null) Add(m_App.Placement.transform.Find("PlacementReticle")?.gameObject);
            foreach (var card in FindObjectsByType<LoadingCard>(FindObjectsSortMode.None)) Add(card.gameObject);
            // Passthrough stand-ins: light receivers on real surfaces, the station's shadow catcher,
            // and the Editor's simulated room.
            foreach (Transform child in m_App.transform)
                if (child.name.StartsWith("Surface_")) Add(child.gameObject);
            Add(m_App.Bench.transform.Find("ShadowCatcher")?.gameObject);
            Add(GameObject.Find("SimulatedPassthroughRoom"));
        }

        /// <summary>Renders the pumpkin from <paramref name="pose"/> into <paramref name="target"/>.</summary>
        public void Render(RenderTexture target, Pose pose, float fov)
        {
            bool immersive = m_App.Environment != null && m_App.Environment.Mode == WorldMode.Immersive;
            if (!immersive) SetUpStudio();
            m_Studio.SetActive(!immersive);
            m_WasEnabled.Clear();
            foreach (var r in m_Hide)
            {
                m_WasEnabled.Add(r != null && r.enabled);
                if (r != null) r.enabled = false;
            }

            m_Cam.transform.SetPositionAndRotation(pose.position, pose.rotation);
            m_Cam.fieldOfView = fov;
            m_Cam.aspect = target.width / (float)target.height;
            m_Cam.targetTexture = target;
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
            if (RenderPipeline.SupportsRenderRequest(m_Cam, request)) RenderPipeline.SubmitRenderRequest(m_Cam, request);
            else m_Cam.Render();
            m_Cam.targetTexture = null;

            for (int i = 0; i < m_Hide.Count; i++)
                if (m_Hide[i] != null) m_Hide[i].enabled = m_WasEnabled[i];
            m_Studio.SetActive(false);
        }

        void SetUpStudio()
        {
            var bench = m_App.Bench;
            var c = bench.PumpkinCenter;
            m_Studio.transform.position = c;
            // The floor sits on whatever the station stands on (a table, or the floor under the stump).
            m_Floor.position = new Vector3(c.x, bench.transform.position.y - 0.0015f, c.z);
            m_Floor.localScale = Vector3.one * 1.6f;
            bool night = (m_App.Environment != null && m_App.Environment.Night) || (bench.Pumpkin != null && bench.Pumpkin.Candle.Lit);
            m_Backdrop.SetVector("_Center", c);
            if (night)
            {
                m_Backdrop.SetColor("_Top", new Color(0.012f, 0.012f, 0.03f));
                m_Backdrop.SetColor("_Horizon", new Color(0.07f, 0.045f, 0.1f));
                m_Backdrop.SetColor("_Glow", new Color(0.28f, 0.1f, 0.03f));
                m_FloorMat.SetColor("_BaseColor", new Color(0.42f, 0.3f, 0.21f));
            }
            else
            {
                m_Backdrop.SetColor("_Top", new Color(0.12f, 0.1f, 0.16f));
                m_Backdrop.SetColor("_Horizon", new Color(0.42f, 0.33f, 0.36f));
                m_Backdrop.SetColor("_Glow", new Color(0.5f, 0.28f, 0.1f));
                m_FloorMat.SetColor("_BaseColor", new Color(0.38f, 0.27f, 0.18f));
            }
        }

        void OnDestroy()
        {
            ObjectUtil.SafeDestroy(m_Backdrop);
            ObjectUtil.SafeDestroy(m_FloorMat);
        }
    }
}
