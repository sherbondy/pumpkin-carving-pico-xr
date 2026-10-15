using System.Linq;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

namespace PumpkinCarving.EditorTools
{
    /// <summary>
    /// One-shot package bootstrap that goes through the Unity Package Manager API
    /// (never hand-edits Packages/manifest.json). Run in batch mode:
    ///   Unity -batchmode -projectPath . -executeMethod PumpkinCarving.EditorTools.PackageBootstrap.Run
    /// The editor exits by itself once the request completes.
    /// </summary>
    public static class PackageBootstrap
    {
        const string PicoXrSdk = "https://github.com/Pico-Developer/PICO-Unity-SDK.git?path=/XR#main";

        static readonly string[] k_Add =
        {
            "com.unity.render-pipelines.universal",
            "com.unity.inputsystem",
            "com.unity.xr.management",
            "com.unity.xr.core-utils",
            "com.unity.xr.hands",
            "com.unity.xr.interaction.toolkit",
            "com.unity.ugui",
            "com.unity.test-framework",
            PicoXrSdk,
        };

        static readonly string[] k_Remove =
        {
            "com.unity.multiplayer.center",
        };

        static AddAndRemoveRequest s_Request;

        public static void Run()
        {
            Debug.Log("[PackageBootstrap] Requesting packages: " + string.Join(", ", k_Add));
            s_Request = Client.AddAndRemove(k_Add, k_Remove);
            EditorApplication.update += Poll;
        }

        static void Poll()
        {
            if (s_Request == null || !s_Request.IsCompleted)
                return;
            EditorApplication.update -= Poll;

            if (s_Request.Status == StatusCode.Success)
            {
                foreach (var p in s_Request.Result.OrderBy(p => p.name))
                    Debug.Log($"[PackageBootstrap] {p.name} {p.version} ({p.source})");
                Debug.Log("[PackageBootstrap] SUCCESS");
                if (Application.isBatchMode)
                    EditorApplication.Exit(0);
            }
            else
            {
                Debug.LogError("[PackageBootstrap] FAILED: " + s_Request.Error?.message);
                if (Application.isBatchMode)
                    EditorApplication.Exit(1);
            }
        }
    }
}
