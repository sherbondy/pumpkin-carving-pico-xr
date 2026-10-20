using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace PumpkinCarving.EditorTools
{
    /// <summary>
    /// Reproducible APK builds for PICO (Android, IL2CPP, ARM64, Vulkan).
    ///   Release: Unity -batchmode -projectPath . -executeMethod PumpkinCarving.EditorTools.BuildScript.BuildRelease
    ///   Dev:     ... BuildScript.BuildDevelopment
    /// Release builds are signed with Keystore/keystore.properties when present (kept out of git);
    /// otherwise Unity's debug key is used.
    /// </summary>
    public static class BuildScript
    {
        public const string OutDir = "Builds";

        [MenuItem("Pumpkin Carving/Build/Release APK")]
        public static void BuildRelease() => Build(false);

        [MenuItem("Pumpkin Carving/Build/Development APK")]
        public static void BuildDevelopment() => Build(true);

        static void Build(bool development)
        {
            int exit = 0;
            try
            {
                ProjectConfigurator.ConfigureAll();
                FontBuilder.EnsureCjk();
                string missing = FontBuilder.MissingCjkGlyphs();
                if (missing.Length > 0)
                    throw new Exception("Chinese UI text needs glyphs the baked font lacks: " + missing + " (put the CJK source font in FontSources/, see FontBuilder)");
                AssetRegistryBuilder.Rebuild();
                if (!File.Exists(SceneBuilder.ScenePath)) SceneBuilder.Build();
                ConfigureSigning(!development);

                Directory.CreateDirectory(OutDir);
                string name = development
                    ? $"CarveOLantern-{ProjectConfigurator.Version}-dev.apk"
                    : $"CarveOLantern-{ProjectConfigurator.Version}.apk";
                var opts = new BuildPlayerOptions
                {
                    scenes = new[] { SceneBuilder.ScenePath },
                    locationPathName = Path.Combine(OutDir, name),
                    target = BuildTarget.Android,
                    targetGroup = BuildTargetGroup.Android,
                    options = development ? BuildOptions.Development : BuildOptions.None,
                };
                EditorUserBuildSettings.buildAppBundle = false;
                EditorUserBuildSettings.development = development;
                PlayerSettings.Android.minifyRelease = false; // PICO docs: R8/minify can crash at runtime
                var report = BuildPipeline.BuildPlayer(opts);
                var s = report.summary;
                Debug.Log($"[BuildScript] {s.result} {s.outputPath} {s.totalSize / (1024f * 1024f):F1} MB in {s.totalTime} errors={s.totalErrors} warnings={s.totalWarnings}");
                if (s.result != BuildResult.Succeeded) exit = 1;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                exit = 1;
            }
            finally
            {
                // Don't leave a machine-specific keystore path in ProjectSettings.
                PlayerSettings.Android.useCustomKeystore = false;
                PlayerSettings.Android.keystoreName = "";
                PlayerSettings.Android.keyaliasName = "";
                AssetDatabase.SaveAssets();
            }
            if (Application.isBatchMode) EditorApplication.Exit(exit);
        }

        static void ConfigureSigning(bool release)
        {
            const string props = "Keystore/keystore.properties";
            if (!release || !File.Exists(props))
            {
                PlayerSettings.Android.useCustomKeystore = false;
                return;
            }
            var kv = new Dictionary<string, string>();
            foreach (var line in File.ReadAllLines(props))
            {
                int i = line.IndexOf('=');
                if (i > 0) kv[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
            }
            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = Path.GetFullPath(kv["storeFile"]);
            PlayerSettings.Android.keystorePass = kv["storePassword"];
            PlayerSettings.Android.keyaliasName = kv["keyAlias"];
            PlayerSettings.Android.keyaliasPass = kv["keyPassword"];
        }
    }
}
