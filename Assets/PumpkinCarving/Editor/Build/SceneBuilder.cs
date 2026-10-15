using ByteDance.PICO.XR;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PumpkinCarving.EditorTools
{
    /// <summary>
    /// Builds the single app scene: XR Origin (floor tracking) + head camera configured for
    /// passthrough (solid clear, alpha 0, HDR off, no post), PXR_Manager, and the app root.
    /// Everything else is created procedurally at runtime.
    /// </summary>
    public static class SceneBuilder
    {
        public const string ScenePath = "Assets/PumpkinCarving/Scenes/PumpkinCarving.unity";

        [MenuItem("Pumpkin Carving/Build Main Scene")]
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var originGo = new GameObject("XR Origin");
            var origin = originGo.AddComponent<XROrigin>();
            var offset = new GameObject("Camera Offset");
            offset.transform.SetParent(originGo.transform, false);

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            camGo.transform.SetParent(offset.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.55f, -0.15f);
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.nearClipPlane = 0.03f;
            cam.farClipPlane = 600f;
            cam.allowHDR = false;   // required for VST on Unity 6 + Vulkan
            cam.allowMSAA = true;
            camGo.AddComponent<AudioListener>();
            var data = camGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
            data.renderShadows = true;
            data.requiresDepthOption = CameraOverrideOption.Off;
            data.requiresColorOption = CameraOverrideOption.Off;

            var tpd = camGo.AddComponent<TrackedPoseDriver>();
            tpd.positionInput = new InputActionProperty(new InputAction("HeadPosition", InputActionType.Value, "<XRHMD>/centerEyePosition", expectedControlType: "Vector3"));
            tpd.rotationInput = new InputActionProperty(new InputAction("HeadRotation", InputActionType.Value, "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion"));
            tpd.trackingStateInput = new InputActionProperty(new InputAction("HeadTrackingState", InputActionType.Value, "<XRHMD>/trackingState", expectedControlType: "Integer"));

            origin.Camera = cam;
            origin.CameraFloorOffsetObject = offset;
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
            origin.CameraYOffset = 1.55f;

            var mgr = originGo.AddComponent<PXR_Manager>();
            mgr.usePremultipliedAlpha = true;   // eye buffer is composited premultiplied over VST
            mgr.eyeTracking = true;

            var app = new GameObject("PumpkinApp");
            app.AddComponent<PumpkinApp>();

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.4f, 0.4f, 0.42f);
            RenderSettings.fog = false;

            System.IO.Directory.CreateDirectory("Assets/PumpkinCarving/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("[SceneBuilder] Saved " + ScenePath);
        }
    }
}
