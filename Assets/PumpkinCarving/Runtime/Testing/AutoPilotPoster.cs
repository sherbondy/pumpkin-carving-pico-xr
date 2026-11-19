using System.Collections;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace PumpkinCarving
{
    /// <summary>
    /// Key-art renders for the store poster (editor only; see Docs/make-poster.sh): a classic
    /// jack-o'-lantern, carved and lit, out in Spooky Hollow with the haunted manor and the moon
    /// behind it. Writes &lt;dir&gt;/poster_&lt;name&gt;.png for each shot.
    ///   -autopilot poster -autopilotCapture &lt;dir&gt; [-posterSize 2560x1440]
    ///   [-posterShots "name:yaw:dist:fov:height:sx:sy:turn|..."] [-posterStencil classic]
    /// Each shot puts the camera <c>dist</c> m from the pumpkin (horizontally) on the side away from
    /// the manor, swung <c>yaw</c>° round from there, <c>height</c> m above the pumpkin's centre, with
    /// a vertical field of view of <c>fov</c>°. The pumpkin lands at (<c>sx</c>, <c>sy</c>) on screen
    /// (-1..1, +x right, +y down) and its face is turned <c>turn</c>° away from the camera.
    /// </summary>
    public sealed partial class AutoPilot
    {
        // The App Poster's framing (Docs/make-poster.sh): low and close, the pumpkin right of
        // centre under the manor and the moon, the saw at its cheek. Six moments, as the bats,
        // candles and fireflies drift.
        const string k_PosterFraming = "6:0.75:38:-0.11:0.24:0.28:10:0.09:0:0.12:30:30";
        const string k_DefaultPosterShots =
            "1:" + k_PosterFraming + "|2:" + k_PosterFraming + "|3:" + k_PosterFraming + "|" +
            "4:" + k_PosterFraming + "|5:" + k_PosterFraming + "|6:" + k_PosterFraming;

        IEnumerator Poster()
        {
            if (m_Rig == null || string.IsNullOrEmpty(m_Spec.CaptureDir))
            {
                Debug.LogWarning("[AutoPilot] poster needs the editor and -autopilotCapture");
                yield break;
            }
            string shots = k_DefaultPosterShots, stencil = "classic";
            int w = 2560, h = 1440;
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] == "-posterShots") shots = args[i + 1];
                if (args[i] == "-posterStencil") stencil = args[i + 1];
                if (args[i] == "-posterSize")
                {
                    var s = args[i + 1].Split('x');
                    w = int.Parse(s[0]);
                    h = int.Parse(s[1]);
                }
            }

            m_Recorder = gameObject.AddComponent<FrameRecorder>();
            m_Recorder.Use(m_App.Head);
            var bench = m_App.Bench;
            m_App.Environment.SetDecorations(true);
            m_App.Environment.SetSpiders(false);
            m_App.SetFingertipTools(false, false);
            m_App.SetFlameStyle(FlameStyle.Classic);

            // A fresh classic pumpkin, the stencil pounced on the side facing the viewer and carved.
            bench.SpinTo(0f);
            Pose(Front(0.62f, 0.2f));
            m_App.NewPumpkin(PumpkinKind.Classic);
            yield return Wait(1.0f);
            StencilDesign design = StencilLibrary.All[0];
            foreach (var d in StencilLibrary.All) if (d.Id == stencil) design = d;
            m_App.TransferStencil(design);
            yield return Wait(1.2f);
            m_App.AutoCarveCurrent();
            yield return Wait(0.5f);
            m_App.Auto.Skip();
            float guard = 0f;
            while (m_App.Auto.Running && guard < 20f) { guard += Time.deltaTime; yield return null; }
            yield return Wait(1.0f);

            // Lid, candle, night; then through the portal into the Hollow.
            m_App.ToggleCandle();
            guard = 0f;
            while (bench.Busy && guard < 15f) { guard += Time.deltaTime; yield return null; }
            yield return Wait(1.5f);
            m_App.Environment.SetMode(WorldMode.Immersive);
            // Long enough for the portal's reveal to reach the manor on the hill.
            yield return Wait(14.0f);
            m_App.Panel.gameObject.SetActive(false);
            // Clear away the pieces the carving popped out (the lid stays on).
            foreach (var chunk in PumpkinChunk.Live)
                if (chunk != null && !chunk.Persistent && chunk.name != "PumpkinLid") chunk.gameObject.SetActive(false);
            yield return Wait(1.0f);

            var hollow = FindFirstObjectByType<SpookyHollow>();
            var c = bench.PumpkinCenter;
            var toHouse = hollow != null ? hollow.HouseCenter - c : -m_Front;
            toHouse.y = 0f;
            toHouse.Normalize();
            var inv = CultureInfo.InvariantCulture;
            foreach (var spec in shots.Split('|'))
            {
                var f = spec.Split(':');
                if (f.Length < 8) continue;
                string name = f[0];
                float yaw = float.Parse(f[1], inv), dist = float.Parse(f[2], inv), fov = float.Parse(f[3], inv);
                float height = float.Parse(f[4], inv), sx = float.Parse(f[5], inv), sy = float.Parse(f[6], inv);
                float turn = float.Parse(f[7], inv);

                var dir = Quaternion.AngleAxis(yaw, Vector3.up) * -toHouse;
                var pos = c + dir * dist + Vector3.up * height;
                // Face the camera (the stencil was put on the m_Front side at spin 0), plus a turn.
                bench.SpinTo(Vector3.SignedAngle(m_Front, dir, Vector3.up) + turn);
                // Swing the view so the pumpkin lands at (sx, sy) on screen.
                float tanV = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
                float tanH = tanV * w / h;
                var look = Quaternion.LookRotation(c - pos, Vector3.up);
                float yawOff = Mathf.Atan(sx * tanH) * Mathf.Rad2Deg;
                float pitchOff = Mathf.Atan(sy * tanV) * Mathf.Rad2Deg;
                var rot = Quaternion.AngleAxis(-yawOff, Vector3.up) * look * Quaternion.Euler(-pitchOff, 0f, 0f);
                m_Recorder.FieldOfView = fov;
                PosterKnife(f, c, rot);
                Pose(new Pose(pos, rot));
                yield return Wait(0.8f);
                Pose(new Pose(pos, rot));
                yield return null;
                // The turntable's hold-to-turn buttons (the app shows them again next frame).
                foreach (var b in bench.GetComponentsInChildren<UIButton3D>()) b.gameObject.SetActive(false);
                // Only the floating saw: the tray (cut off at the frame's edge) and docked tools go.
                m_App.Rack.Tray.gameObject.SetActive(false);
                foreach (var t in m_App.Rack.Tools) if (t.Docked) t.gameObject.SetActive(false);
                m_Recorder.Still(Path.Combine(m_Spec.CaptureDir, "poster_" + name + ".png"), w, h);
                Debug.Log($"[Poster] {name} yaw={yaw} dist={dist} fov={fov} h={height} at=({sx},{sy}) turn={turn} cam={pos} pumpkin={c} house={(hollow != null ? hollow.HouseCenter : Vector3.zero)}");
            }
        }

        /// <summary>
        /// Optional shot fields 9-13, "kx:ky:kz:a:b": the pumpkin saw floating beside the pumpkin,
        /// its tip kx/ky m right/up of the pumpkin's centre and kz m towards the camera, pointing a°
        /// below screen-left and b° into the scene, blade flat to the camera. Without them it docks.
        /// </summary>
        void PosterKnife(string[] f, Vector3 c, Quaternion cam)
        {
            FloatingTool knife = null;
            foreach (var t in m_App.Rack.Tools) if (t.Tool == CarveTool.Knife) knife = t;
            if (knife == null) return;
            if (f.Length < 13)
            {
                if (!knife.Docked) m_App.Rack.Dock(knife, true);
                return;
            }
            var inv = CultureInfo.InvariantCulture;
            float kx = float.Parse(f[8], inv), ky = float.Parse(f[9], inv), kz = float.Parse(f[10], inv);
            float a = float.Parse(f[11], inv) * Mathf.Deg2Rad, b = float.Parse(f[12], inv) * Mathf.Deg2Rad;
            var right = cam * Vector3.right;
            var up = cam * Vector3.up;
            var fwd = cam * Vector3.forward;
            var tip = c + right * kx + up * ky - fwd * kz;
            var dir = ((-right * Mathf.Cos(a) - up * Mathf.Sin(a)) * Mathf.Cos(b) + fwd * Mathf.Sin(b)).normalized;
            var bladeUp = Vector3.Cross(dir, fwd);
            if (Vector3.Dot(bladeUp, Vector3.up) < 0f) bladeUp = -bladeUp;
            knife.SetFloating();
            knife.transform.SetPositionAndRotation(tip, Quaternion.LookRotation(dir, bladeUp));
        }
    }
}
