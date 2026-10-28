using System;
using System.IO;
using UnityEngine;

namespace PumpkinCarving
{
    public enum ExportKind { Photo, Gif, Model }

    /// <summary>
    /// Puts finished exports where people can find them: on the headset in the shared Pictures and
    /// Download folders (shown by the Files app, MediaStore needs no storage permission for an
    /// app's own files), in the Editor under Exports/ next to the project.
    /// </summary>
    public static class ExportSaver
    {
        public const string Folder = "Carve-o-Lantern";

        static string s_CachePath, s_ExportsPath;
        static int s_MainThread = -1;

        /// <summary>Call on the main thread first: Unity's paths can't be read from a worker.</summary>
        public static void Init()
        {
            s_MainThread = System.Threading.Thread.CurrentThread.ManagedThreadId;
            s_CachePath = Application.temporaryCachePath;
            s_ExportsPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Exports"));
        }

        public static string FileName(ExportKind kind)
        {
            string ext = kind == ExportKind.Photo ? "jpg" : kind == ExportKind.Gif ? "gif" : "glb";
            return $"CarveOLantern_{DateTime.Now:yyyyMMdd_HHmmss}.{ext}";
        }

        /// <summary>Where it ends up, for the status line ("Pictures/Carve-o-Lantern").</summary>
        public static string Destination(ExportKind kind) => kind == ExportKind.Model ? "Download/" + Folder : "Pictures/" + Folder;

        static string Mime(ExportKind kind) => kind == ExportKind.Photo ? "image/jpeg" : kind == ExportKind.Gif ? "image/gif" : "model/gltf-binary";

        /// <summary>
        /// Writes <paramref name="bytes"/> and publishes it. Safe to call from a worker thread.
        /// Returns a description of where it went, or throws.
        /// </summary>
        public static string Save(ExportKind kind, string fileName, byte[] bytes)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            // Stage in the app's cache, then let Java stream it into MediaStore.
            string temp = Path.Combine(s_CachePath, fileName);
            File.WriteAllBytes(temp, bytes);
            bool worker = System.Threading.Thread.CurrentThread.ManagedThreadId != s_MainThread;
            if (worker) AndroidJNI.AttachCurrentThread();
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var resolver = activity.Call<AndroidJavaObject>("getContentResolver"))
                using (var values = new AndroidJavaObject("android.content.ContentValues"))
                using (var collectionClass = new AndroidJavaClass(kind == ExportKind.Model ? "android.provider.MediaStore$Downloads" : "android.provider.MediaStore$Images$Media"))
                using (var collection = collectionClass.GetStatic<AndroidJavaObject>("EXTERNAL_CONTENT_URI"))
                {
                    values.Call("put", "_display_name", fileName);
                    values.Call("put", "mime_type", Mime(kind));
                    values.Call("put", "relative_path", Destination(kind));
                    using (var uri = resolver.Call<AndroidJavaObject>("insert", collection, values))
                    {
                        if (uri == null) throw new Exception("MediaStore insert failed");
                        using (var output = resolver.Call<AndroidJavaObject>("openOutputStream", uri))
                        using (var input = new AndroidJavaObject("java.io.FileInputStream", temp))
                        using (var fileUtils = new AndroidJavaClass("android.os.FileUtils"))
                        {
                            fileUtils.CallStatic<long>("copy", input, output);
                            output.Call("close");
                            input.Call("close");
                        }
                    }
                }
            }
            finally
            {
                try { File.Delete(temp); } catch (Exception) { }
                if (worker) AndroidJNI.DetachCurrentThread();
            }
            return Destination(kind) + "/" + fileName;
#else
            string dir = s_ExportsPath;
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, fileName);
            File.WriteAllBytes(path, bytes);
            return path;
#endif
        }
    }
}
