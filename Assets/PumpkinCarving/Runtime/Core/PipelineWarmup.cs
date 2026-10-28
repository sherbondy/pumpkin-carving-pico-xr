using System;
using System.IO;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace PumpkinCarving
{
    /// <summary>
    /// Vulkan builds each pipeline (shader variant x render state x target format) the first time
    /// it's drawn, stalling that frame: the first photo, the first night, the first walk into
    /// Spooky Hollow. The states the app uses are recorded on the headset once (launch with the
    /// intent extra traceStates=1, run the exportperf autopilot, pull
    /// files/PipelineStates.graphicsstate into Resources/PipelineStates.bytes) and at launch
    /// they're warmed up on job threads while the loading card is up, so those frames find their
    /// pipelines ready. Without a recording it does nothing.
    /// </summary>
    public static class PipelineWarmup
    {
        const string ResourceName = "PipelineStates";
        static GraphicsStateCollection s_Warm, s_Trace;
        static JobHandle s_Job;
        static bool s_Pending;
        static float s_StartTime;

        public static string TracePath => Path.Combine(Application.persistentDataPath, ResourceName + ".graphicsstate");

        /// <summary>Starts the warm-up (or a trace, when asked for one). Call once at launch.</summary>
        public static void Begin()
        {
            if (Application.isEditor) return;
            try
            {
                if (TraceRequested())
                {
                    s_Trace = new GraphicsStateCollection();
                    Debug.Log($"[Pipelines] Tracing graphics states: {s_Trace.BeginTrace()}");
                    return;
                }
                var asset = Resources.Load<TextAsset>(ResourceName);
                if (asset == null)
                {
                    Debug.Log("[Pipelines] No recorded graphics states to warm up");
                    return;
                }
                // The collection loads from a file, so the recording is unpacked to the cache.
                var path = Path.Combine(Application.temporaryCachePath, ResourceName + ".graphicsstate");
                File.WriteAllBytes(path, asset.bytes);
                Resources.UnloadAsset(asset);
                s_Warm = new GraphicsStateCollection();
                if (!s_Warm.LoadFromFile(path) || s_Warm.graphicsDeviceType != SystemInfo.graphicsDeviceType)
                {
                    Debug.Log($"[Pipelines] Recording not usable here ({s_Warm.graphicsDeviceType} vs {SystemInfo.graphicsDeviceType})");
                    s_Warm = null;
                    return;
                }
                s_StartTime = Time.realtimeSinceStartup;
                s_Job = s_Warm.WarmUp();
                JobHandle.ScheduleBatchedJobs();
                s_Pending = true;
                Debug.Log($"[Pipelines] Warming {s_Warm.totalGraphicsStateCount} graphics states for {s_Warm.variantCount} shader variants");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Pipelines] Warm-up skipped: " + e.Message);
            }
        }

        /// <summary>Notes when the warm-up has finished (cheap; call every frame).</summary>
        public static void Poll()
        {
            if (!s_Pending || !s_Job.IsCompleted) return;
            s_Pending = false;
            s_Job.Complete();
            Debug.Log($"[Pipelines] Warm-up done in {Time.realtimeSinceStartup - s_StartTime:F1}s ({s_Warm.completedWarmupCount} warmed)");
        }

        /// <summary>Ends a trace and saves it for pulling off the headset (the autopilot calls this when done).</summary>
        public static void SaveTrace()
        {
            if (s_Trace == null || !s_Trace.isTracing) return;
            s_Trace.EndTrace();
            bool saved = s_Trace.SaveToFile(TracePath);
            Debug.Log($"[Pipelines] Trace: {s_Trace.variantCount} shader variants, {s_Trace.totalGraphicsStateCount} graphics states, saved={saved} to {TracePath}");
        }

        static bool TraceRequested()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var intent = activity.Call<AndroidJavaObject>("getIntent"))
                    return intent.Call<string>("getStringExtra", "traceStates") == "1";
            }
            catch (Exception)
            {
                return false;
            }
#else
            return false;
#endif
        }
    }
}
