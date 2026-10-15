#if ENABLE_PICO_XR_SDK
using System;
using System.Reflection;
using ByteDance.PICO.XR;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>
    /// Works around a crash in PICO Unity SDK 6.1.1: when the system log level changes (the PICO
    /// emulator does this at startup), XR_TYPE_EVENT_LOG_LEVEL_CHANGE is delivered synchronously on
    /// a Java thread and the loader's handler calls PLog.d, which reads Time.frameCount off the
    /// Unity main thread. The resulting managed exception inside a native callback aborts the app.
    ///
    /// We re-register the event callback with a guard that handles the log-level event without
    /// touching Unity APIs, forwards every other event to the loader's original handler, and never
    /// lets a managed exception escape into native code.
    /// </summary>
    public static class PicoEventGuard
    {
        static XrEventDataBufferCallBack s_Original;
        static XrEventDataBufferCallBack s_Guard;   // kept alive: native code holds this pointer
        public static bool Installed { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void InstallEarly() => Install();

        /// <summary>Idempotent; call again after anything that may re-register the SDK callback.</summary>
        public static void Install()
        {
            if (Application.isEditor) return;
            try
            {
                if (s_Original == null)
                {
                    var mi = typeof(PXR_Loader).GetMethod("XrEventDataBufferFunction",
                        BindingFlags.NonPublic | BindingFlags.Static, null,
                        new[] { typeof(XrEventDataBuffer).MakeByRefType() }, null);
                    if (mi == null)
                    {
                        Debug.LogWarning("[PicoEventGuard] Loader event handler not found; guard not installed.");
                        return;
                    }
                    s_Original = (XrEventDataBufferCallBack)Delegate.CreateDelegate(typeof(XrEventDataBufferCallBack), mi);
                    s_Guard = Guarded;
                }
                PXR_Plugin.System.UPxr_SetXrEventDataBufferCallBack(s_Guard);
                if (!Installed) Debug.Log("[PicoEventGuard] Installed.");
                Installed = true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PicoEventGuard] Install failed: " + e.Message);
            }
        }

        [AOT.MonoPInvokeCallback(typeof(XrEventDataBufferCallBack))]
        static void Guarded(ref XrEventDataBuffer eventDB)
        {
            try
            {
                if (eventDB.type == XrStructureType.XR_TYPE_EVENT_LOG_LEVEL_CHANGE)
                {
                    if (eventDB.data != null && eventDB.data.Length >= 8)
                        PLog.logLevel = (PLog.LogLevel)BitConverter.ToInt32(eventDB.data, 4);
                    return;
                }
                s_Original?.Invoke(ref eventDB);
            }
            catch (Exception)
            {
                // Never let a managed exception unwind into the native caller.
            }
        }
    }
}
#endif
