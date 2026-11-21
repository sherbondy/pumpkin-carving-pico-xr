using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PumpkinCarving
{
    /// <summary>
    /// Pictures of each kind of pumpkin for the Library tab's New buttons, rendered from the real
    /// models (shape, ribs, skin, warts): all at one scale on a shared baseline, so a Tall one stands
    /// visibly taller than a Classic and a Mini is small. Rendered once, a kind a frame, out of view.
    /// </summary>
    public static class KindThumbnails
    {
        public const int Size = 256;
        const int Layer = 29;
        static readonly Dictionary<PumpkinKind, Texture2D> s_Thumbs = new Dictionary<PumpkinKind, Texture2D>();
        static bool s_Rendering;

        public static Texture2D Get(PumpkinKind k) => s_Thumbs.TryGetValue(k, out var t) ? t : null;
        public static bool Ready => s_Thumbs.Count == PumpkinVariety.All.Length;

        /// <summary>Renders the missing thumbnails (one per frame); <paramref name="each"/> is told as each one lands.</summary>
        public static IEnumerator RenderAll(System.Action<PumpkinKind, Texture2D> each)
        {
            if (s_Rendering) yield break;
            s_Rendering = true;
            var camGo = new GameObject("KindThumbCamera");
            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.stereoTargetEye = StereoTargetEyeMask.None;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.cullingMask = 1 << Layer;
            cam.allowHDR = false;
            cam.allowMSAA = true;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 10f;
            cam.fieldOfView = 18f;
            var data = camGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
            data.renderShadows = false;
            data.requiresDepthOption = CameraOverrideOption.Off;
            data.requiresColorOption = CameraOverrideOption.Off;
            // Out of the way, high above everything.
            var stage = new Vector3(0f, 400f, 0f);
            // Framed for the tallest kind with its stem: a little from above, as you'd see one on a table.
            const float frameH = 0.42f, elevation = 12f;
            var target = stage + Vector3.up * (frameH * 0.48f);
            float dist = frameH * 0.5f / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) + 0.2f;
            var dir = new Vector3(0f, Mathf.Sin(elevation * Mathf.Deg2Rad), -Mathf.Cos(elevation * Mathf.Deg2Rad));
            camGo.transform.SetPositionAndRotation(target + dir * dist, Quaternion.LookRotation(-dir, Vector3.up));
            cam.aspect = 1f;

            foreach (var kind in PumpkinVariety.All)
            {
                if (s_Thumbs.ContainsKey(kind)) continue;
                var pk = Pumpkin.Create("KindThumb_" + kind, PumpkinVariety.Params(kind, 7), false, 1);
                PumpkinVariety.Apply(pk, kind);
                // At icon size a warty skin's bumps would vanish: more of them, so they read.
                if (kind == PumpkinKind.Warty) pk.SkinParams.x = 1.8f;
                pk.Candle.gameObject.SetActive(false);
                // Standing on the shared baseline, its best side (the lobes, not a groove) to camera.
                pk.transform.SetPositionAndRotation(stage + Vector3.up * pk.BottomOffset, Quaternion.Euler(0f, 90f + 180f / Mathf.Max(3, pk.Shape.Params.ribs), 0f));
                foreach (var t in pk.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
                pk.ApplyProperties();
                var rt = RenderTexture.GetTemporary(new RenderTextureDescriptor(Size, Size, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 4 });
                var flat = RenderTexture.GetTemporary(new RenderTextureDescriptor(Size, Size, RenderTextureFormat.ARGB32, 0) { sRGB = true });
                cam.targetTexture = rt;
                var request = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
                if (RenderPipeline.SupportsRenderRequest(cam, request)) RenderPipeline.SubmitRenderRequest(cam, request);
                else cam.Render();
                cam.targetTexture = null;
                // Resolve before reading (reading an MSAA target came out magenta on the emulator).
                Graphics.Blit(rt, flat);
                var prev = RenderTexture.active;
                RenderTexture.active = flat;
                var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, true) { name = "Kind_" + kind, wrapMode = TextureWrapMode.Clamp };
                tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                tex.Apply(true, true);
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(flat);
                RenderTexture.ReleaseTemporary(rt);
                Object.Destroy(pk.gameObject);
                s_Thumbs[kind] = tex;
                each?.Invoke(kind, tex);
                yield return null;
            }
            Object.Destroy(camGo);
            s_Rendering = false;
        }
    }
}
