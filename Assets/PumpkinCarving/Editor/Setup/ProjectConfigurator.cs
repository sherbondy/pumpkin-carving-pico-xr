using System;
using System.IO;
using System.Linq;
using ByteDance.PICO.XR;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Management;

namespace PumpkinCarving.EditorTools
{
    /// <summary>
    /// Idempotent project setup for PICO XR mode (PICO OS 6), applied by script instead of the
    /// PICO Portal so the configuration is reviewable and reproducible:
    ///   - Android / IL2CPP / ARM64 / Vulkan / Linear / Landscape-Left / Activity entry
    ///   - URP tuned for mobile XR passthrough (no HDR, no post, MSAA 4x, Forward, one shadow cascade)
    ///   - XR Plug-in Management with the PICO loader, Multiview stereo
    ///   - PICO project flags: VST, plane detection, spatial anchors, hand + eye tracking
    /// Batch mode: Unity -batchmode -projectPath . -executeMethod PumpkinCarving.EditorTools.ProjectConfigurator.ConfigureBatch
    /// </summary>
    public static class ProjectConfigurator
    {
        public const string ProductName = "Carve-o-Lantern";
        public const string CompanyName = "Pumpkin Carving Studio";
        public const string AppId = "com.pumpkincarving.carveolantern";
        public const string Version = "1.1.0";
        public const int VersionCode = 2;
        const string SettingsDir = "Assets/PumpkinCarving/Settings";

        [MenuItem("Pumpkin Carving/Configure Project (PICO XR)")]
        public static void ConfigureAll()
        {
            ConfigurePlayer();
            ConfigureRendering();
            ConfigureXR();
            ConfigurePico();
            AssetDatabase.SaveAssets();
            Debug.Log("[ProjectConfigurator] Project configured for PICO XR (PICO OS 6).");
        }

        /// <summary>Full setup: project settings, TMP fonts, asset registry and the main scene.</summary>
        public static void SetupAllBatch()
        {
            try
            {
                ConfigureAll();
                FontBuilder.BuildAll();
                AssetRegistryBuilder.Rebuild();
                SceneBuilder.Build();
                AssetDatabase.SaveAssets();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        public static void ConfigureBatch()
        {
            try
            {
                ConfigureAll();
                AssetRegistryBuilder.Rebuild();
                AssetDatabase.SaveAssets();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        static void ConfigurePlayer()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);

            var android = NamedBuildTarget.Android;
            PlayerSettings.companyName = CompanyName;
            PlayerSettings.productName = ProductName;
            PlayerSettings.SetApplicationIdentifier(android, AppId);
            PlayerSettings.bundleVersion = Version;
            PlayerSettings.Android.bundleVersionCode = VersionCode;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity;
            PlayerSettings.SetMobileMTRendering(android, true);
            PlayerSettings.graphicsJobs = false;
            PlayerSettings.runInBackground = true;
            PlayerSettings.Android.forceSDCardPermission = false;
            PlayerSettings.Android.optimizedFramePacing = false;
            PlayerSettings.SetManagedStrippingLevel(android, ManagedStrippingLevel.Low);
            PlayerSettings.stripEngineCode = true;
            PlayerSettings.SetIl2CppCompilerConfiguration(android, Il2CppCompilerConfiguration.Release);
            // No Unity splash: in a headset it's a black void between the system loading screen and
            // your room (optional on every plan since Unity 6). The app turns passthrough on first thing.
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.SplashScreen.showUnityLogo = false;
            PlayerSettings.SplashScreen.backgroundColor = new Color(0.03f, 0.02f, 0.05f);
            // CPU/GPU frame times for in-app profiling (FrameTimingManager); negligible overhead.
            PlayerSettings.enableFrameTimingStats = true;
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;

            // Both input backends: the PICO SDK debugger and some samples still call UnityEngine.Input.
            var ps = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset").FirstOrDefault();
            if (ps != null)
            {
                var so = new SerializedObject(ps);
                var input = so.FindProperty("activeInputHandler");
                if (input != null) input.intValue = 2;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            // ENABLE_PICO_XR_SDK guards the hand/eye/input APIs; make sure Android has it.
            var defines = PlayerSettings.GetScriptingDefineSymbols(android).Split(';').Where(s => s.Length > 0).ToList();
            if (!defines.Contains("ENABLE_PICO_XR_SDK")) defines.Add("ENABLE_PICO_XR_SDK");
            PlayerSettings.SetScriptingDefineSymbols(android, string.Join(";", defines));
        }

        public static UniversalRenderPipelineAsset ConfigureRendering()
        {
            Directory.CreateDirectory(SettingsDir);
            string rendererPath = SettingsDir + "/PumpkinXR_Renderer.asset";
            string assetPath = SettingsDir + "/PumpkinXR_URP.asset";

            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            if (renderer == null)
            {
                renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, rendererPath);
            }
            renderer.postProcessData = null;            // VST requires all post-processing off
            renderer.renderingMode = RenderingMode.Forward;
            renderer.depthPrimingMode = DepthPrimingMode.Disabled;
            renderer.intermediateTextureMode = IntermediateTextureMode.Auto;
            EditorUtility.SetDirty(renderer);

            var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(assetPath);
            if (urp == null)
            {
                urp = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(urp, assetPath);
            }
            urp.supportsHDR = false;                    // VST + Vulkan requires HDR off
            urp.msaaSampleCount = 4;
            urp.renderScale = 1f;
            urp.supportsCameraDepthTexture = false;
            urp.supportsCameraOpaqueTexture = false;
            urp.mainLightShadowmapResolution = 2048;
            urp.shadowDistance = 9f;
            urp.shadowCascadeCount = 1;
            // A few settings are only exposed through serialization.
            var so = new SerializedObject(urp);
            so.FindProperty("m_MainLightRenderingMode").intValue = (int)LightRenderingMode.PerPixel;
            so.FindProperty("m_MainLightShadowsSupported").boolValue = true;
            so.FindProperty("m_AdditionalLightsRenderingMode").intValue = (int)LightRenderingMode.Disabled;
            so.FindProperty("m_SoftShadowsSupported").boolValue = true;
            so.FindProperty("m_SoftShadowQuality").intValue = (int)SoftShadowQuality.Medium;
            so.ApplyModifiedPropertiesWithoutUndo();
            urp.supportsDynamicBatching = false;
            urp.useSRPBatcher = true;
            EditorUtility.SetDirty(urp);

            GraphicsSettings.defaultRenderPipeline = urp;
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = urp;
                QualitySettings.vSyncCount = 0;
                QualitySettings.antiAliasing = 0;
                QualitySettings.anisotropicFiltering = AnisotropicFiltering.Enable;
            }
            QualitySettings.SetQualityLevel(QualitySettings.names.Length - 1, true);
            return urp;
        }

        static void ConfigureXR()
        {
            Directory.CreateDirectory("Assets/XR/Settings");
            EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.settingsKey, out XRGeneralSettingsPerBuildTarget perBT);
            if (perBT == null)
            {
                perBT = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>("Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
                if (perBT == null)
                {
                    perBT = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                    AssetDatabase.CreateAsset(perBT, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
                }
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.settingsKey, perBT, true);
            }
            if (!perBT.HasSettingsForBuildTarget(BuildTargetGroup.Android))
                perBT.CreateDefaultSettingsForBuildTarget(BuildTargetGroup.Android);
            if (!perBT.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android))
                perBT.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);
            var manager = perBT.ManagerSettingsForBuildTarget(BuildTargetGroup.Android);
            XRPackageMetadataStore.AssignLoader(manager, "ByteDance.PICO.XR.PXR_Loader", BuildTargetGroup.Android);
            perBT.SettingsForBuildTarget(BuildTargetGroup.Android).InitManagerOnStart = true;
            EditorUtility.SetDirty(perBT);

            var settings = PXR_Settings.GetSettings();
            if (settings == null)
            {
                var guid = AssetDatabase.FindAssets("t:PXR_Settings").FirstOrDefault();
                if (guid != null) settings = AssetDatabase.LoadAssetAtPath<PXR_Settings>(AssetDatabase.GUIDToAssetPath(guid));
            }
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<PXR_Settings>();
                AssetDatabase.CreateAsset(settings, "Assets/XR/Settings/PXR_Settings.asset");
            }
            settings.appMode = PXR_Settings.AppMode.XR;
            settings.stereoRenderingModeAndroid = PXR_Settings.StereoRenderingModeAndroid.Multiview;
            settings.systemDisplayFrequency = PXR_Settings.SystemDisplayFrequency.Default;
            settings.optimizeBufferDiscards = true;
            settings.enableAppSpaceWarp = false;
            EditorUtility.SetDirty(settings);
            EditorBuildSettings.AddConfigObject("ByteDance.PICO.XR.Settings", settings, true);
        }

        static void ConfigurePico()
        {
            var pc = PXR_ProjectSetting.GetProjectConfig();
            pc.isSpatialAdapter = false;
            pc.handTracking = true;
            pc.handTrackingSupportType = HandTrackingSupport.ControllersAndHands;
            pc.adaptiveHand = false;
            pc.eyeTracking = true;
            pc.eyetrackingCalibration = false;
            pc.videoSeeThrough = true;
            pc.planeDetection = true;
            pc.spatialAnchor = true;
            pc.sceneCapture = false;
            pc.spatialMesh = false;
            pc.enableRecommendMSAA = false;
            pc.openMRC = true;
            EditorUtility.SetDirty(pc);
            AssetDatabase.SaveAssets();
        }
    }
}
