using System.IO;
using System.Xml;
using UnityEditor.Android;
using UnityEngine;

namespace PumpkinCarving.EditorTools
{
    /// <summary>
    /// Stops Unity requesting every runtime permission the moment the app starts (system prompts
    /// over a black screen before anything has loaded). The app asks itself, after explaining why,
    /// once passthrough is up (PermissionGate).
    /// </summary>
    public sealed class ManifestTweaks : IPostGenerateGradleAndroidProject
    {
        const string AndroidNs = "http://schemas.android.com/apk/res/android";

        public int callbackOrder => 110;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            string manifest = Path.Combine(path, "src", "main", "AndroidManifest.xml");
            if (!File.Exists(manifest))
            {
                Debug.LogWarning("[ManifestTweaks] No manifest at " + manifest);
                return;
            }
            var doc = new XmlDocument();
            doc.Load(manifest);
            var app = doc.SelectSingleNode("/manifest/application") as XmlElement;
            if (app == null) return;
            const string name = "unityplayer.SkipPermissionsDialog";
            foreach (XmlNode n in app.ChildNodes)
                if (n is XmlElement e && e.Name == "meta-data" && e.GetAttribute("name", AndroidNs) == name)
                {
                    e.SetAttribute("value", AndroidNs, "true");
                    doc.Save(manifest);
                    return;
                }
            var meta = doc.CreateElement("meta-data");
            meta.SetAttribute("name", AndroidNs, name);
            meta.SetAttribute("value", AndroidNs, "true");
            app.AppendChild(meta);
            doc.Save(manifest);
            Debug.Log("[ManifestTweaks] Added " + name);
        }
    }
}
