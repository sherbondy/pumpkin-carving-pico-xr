using System.IO;
using UnityEditor.Android;
using UnityEngine;

namespace PumpkinCarving.EditorTools
{
    /// <summary>
    /// Gives the launcher label a Simplified Chinese name: Unity writes only res/values/strings.xml,
    /// so this adds values-zh next to it in the generated Gradle project.
    /// </summary>
    public sealed class LocalizedAppName : IPostGenerateGradleAndroidProject
    {
        public const string ChineseName = "南瓜灯工坊";

        public int callbackOrder => 100;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            // path is the unityLibrary module; the label belongs to the launcher module beside it.
            string res = Path.GetFullPath(Path.Combine(path, "..", "launcher", "src", "main", "res"));
            if (!Directory.Exists(res))
            {
                Debug.LogWarning("[LocalizedAppName] launcher res folder not found at " + res);
                return;
            }
            string dir = Path.Combine(res, "values-zh");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "strings.xml"),
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<resources>\n  <string name=\"app_name\">" + ChineseName + "</string>\n</resources>\n");
            Debug.Log("[LocalizedAppName] Added values-zh app_name");
        }
    }
}
