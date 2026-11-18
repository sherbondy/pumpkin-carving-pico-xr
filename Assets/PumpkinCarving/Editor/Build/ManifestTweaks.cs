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
            XmlElement skip = null;
            foreach (XmlNode n in app.ChildNodes)
                if (n is XmlElement e && e.Name == "meta-data" && e.GetAttribute("name", AndroidNs) == name) skip = e;
            if (skip == null)
            {
                skip = doc.CreateElement("meta-data");
                skip.SetAttribute("name", AndroidNs, name);
                app.AppendChild(skip);
            }
            skip.SetAttribute("value", AndroidNs, "true");

            // The photo picker / camera helper (Plugins/Android/PhotoPickerActivity.java).
            const string picker = "com.pumpkincarving.photo.PhotoPickerActivity";
            bool hasPicker = false;
            foreach (XmlNode n in app.ChildNodes)
                if (n is XmlElement e && e.Name == "activity" && e.GetAttribute("name", AndroidNs) == picker) hasPicker = true;
            if (!hasPicker)
            {
                var act = doc.CreateElement("activity");
                act.SetAttribute("name", AndroidNs, picker);
                act.SetAttribute("exported", AndroidNs, "false");
                act.SetAttribute("theme", AndroidNs, "@android:style/Theme.Translucent.NoTitleBar");
                act.SetAttribute("configChanges", AndroidNs, "orientation|screenSize|keyboardHidden|screenLayout|uiMode|density");
                app.AppendChild(act);
            }
            // Package visibility (Android 11+): we ask whether a camera app exists.
            var root = doc.DocumentElement;
            bool hasQueries = false;
            foreach (XmlNode n in root.ChildNodes) if (n is XmlElement e && e.Name == "queries") hasQueries = true;
            if (!hasQueries)
            {
                var queries = doc.CreateElement("queries");
                var intent = doc.CreateElement("intent");
                var action = doc.CreateElement("action");
                action.SetAttribute("name", AndroidNs, "android.media.action.IMAGE_CAPTURE");
                intent.AppendChild(action);
                queries.AppendChild(intent);
                root.AppendChild(queries);
            }
            doc.Save(manifest);
            Debug.Log("[ManifestTweaks] Permissions dialog skipped; photo picker activity and camera query added");
        }
    }
}
