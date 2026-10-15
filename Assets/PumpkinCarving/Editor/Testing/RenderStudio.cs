using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PumpkinCarving.EditorTools
{
    /// <summary>
    /// Edit-mode render harness for fast look-development iterations without entering play mode:
    /// builds a small studio scene, carves pumpkins with stencils and renders still frames to
    /// Screenshots/studio/*.png.
    ///   Unity -batchmode -projectPath . -executeMethod PumpkinCarving.EditorTools.RenderStudio.RenderAllBatch
    /// </summary>
    public static class RenderStudio
    {
        const int W = 1280, H = 960;
        static string OutDir => Path.Combine(Directory.GetCurrentDirectory(), "Screenshots", "studio");

        [MenuItem("Pumpkin Carving/Testing/Render Studio Shots")]
        public static void RenderAll()
        {
            Directory.CreateDirectory(OutDir);
            ShaderUtil.allowAsyncCompilation = false;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("Studio").transform;
            var rig = LightingRig.Create(root);

            var cam = new GameObject("StudioCamera").AddComponent<Camera>();
            cam.transform.SetParent(root);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.16f, 0.16f, 0.18f, 1f);
            cam.nearClipPlane = 0.02f;
            cam.farClipPlane = 200f;
            cam.fieldOfView = 40f;
            cam.allowHDR = false;
            cam.allowMSAA = true;
            var camData = cam.GetUniversalAdditionalCameraData();
            camData.renderShadows = true;
            camData.renderPostProcessing = false;

            // Table and a back wall to catch the projected light.
            var table = MakeBox(root, "Table", new Vector3(0, 0.72f, 0), new Vector3(1.4f, 0.04f, 0.9f), new Color(0.42f, 0.27f, 0.16f), 1);
            MakeBox(root, "Wall", new Vector3(0, 1.4f, 1.2f), new Vector3(4f, 2.8f, 0.05f), new Color(0.55f, 0.53f, 0.5f), 0);
            MakeBox(root, "Floor", new Vector3(0, -0.01f, 0), new Vector3(6f, 0.02f, 6f), new Color(0.35f, 0.3f, 0.26f), 1);
            MakeBox(root, "SideWall", new Vector3(-1.6f, 1.4f, 0), new Vector3(0.05f, 2.8f, 4f), new Color(0.55f, 0.53f, 0.5f), 0);

            var hero = Pumpkin.Create("HeroPumpkin", PumpkinParams.Hero(7), true, 2, root);
            hero.transform.position = new Vector3(0f, 0.74f + hero.BottomOffset, 0f);
            // Face (u=0.75 → -z) towards the camera side.
            hero.transform.rotation = Quaternion.identity;
            var faceUV = new Vector2(0.75f, 0.52f);

            var second = Pumpkin.Create("WitchPumpkin", PumpkinParams.Hero(21), true, 2, root);
            second.transform.position = new Vector3(0.42f, 0.74f + second.BottomOffset, 0.12f);
            second.transform.rotation = Quaternion.Euler(0, -25f, 0);

            void Shot(string name, Vector3 camPos, Vector3 target, float fov = 40f)
            {
                cam.transform.position = camPos;
                cam.transform.LookAt(target);
                cam.fieldOfView = fov;
                foreach (var p in Pumpkin.All)
                {
                    p.Candle.Tick(2.3f, 0.016f);
                    p.Canvas?.Flush();
                    p.ApplyProperties();
                }
                rig.ApplyGlobals(2.3f);
                Render(cam, Path.Combine(OutDir, name + ".png"));
            }

            Vector3 heroC = hero.transform.position;
            rig.SetMood(LightingMood.Room, 0f);
            Shot("01_day_uncarved", heroC + new Vector3(-0.25f, 0.28f, -0.75f), heroC);

            StencilCarver.ApplyGuides(hero.Canvas, StencilLibrary.Get("classic"), faceUV);
            Shot("02_day_guides", heroC + new Vector3(0f, 0.12f, -0.62f), heroC);

            StencilCarver.ClearGuides(hero.Canvas);
            StencilCarver.ApplyInstant(hero.Canvas, StencilLibrary.Get("classic"), faceUV);
            var secondFace = second.FacingUV(heroC + new Vector3(0f, 0.12f, -0.62f));
            StencilCarver.ApplyInstant(second.Canvas, StencilLibrary.Get("witch"), secondFace);
            Shot("03_day_classic", heroC + new Vector3(0f, 0.12f, -0.62f), heroC);
            Shot("04_day_classic_angle", heroC + new Vector3(-0.42f, 0.2f, -0.42f), heroC);
            Shot("05_closeup_eye", heroC + new Vector3(-0.08f, 0.1f, -0.26f), hero.SurfacePoint(new Vector2(0.75f - 0.05f, 0.42f)), 35f);

            rig.SetMood(LightingMood.RoomNight, 0f);
            foreach (var p in Pumpkin.All) p.Candle.SetLit(true, true);
            Shot("06_night_classic", heroC + new Vector3(0f, 0.12f, -0.62f), heroC);
            Shot("07_night_pair", heroC + new Vector3(0.1f, 0.35f, -1.05f), heroC + new Vector3(0.2f, 0f, 0f));
            Shot("08_night_projection", heroC + new Vector3(0.9f, 0.6f, -1.6f), heroC + new Vector3(-0.3f, -0.1f, 0f), 55f);
            Shot("09_night_witch", second.transform.position + second.transform.rotation * new Vector3(0f, 0.08f, -0.55f), second.transform.position);

            foreach (var id in new[] { "fright", "ghost", "bats", "kitty", "skull", "web" })
            {
                hero.Canvas.Clear();
                StencilCarver.ApplyInstant(hero.Canvas, StencilLibrary.Get(id), faceUV);
                Shot("10_stencil_" + id, heroC + new Vector3(0f, 0.1f, -0.6f), heroC);
            }

            Debug.Log("[RenderStudio] Wrote shots to " + OutDir);
        }

        /// <summary>Kerf-trace a stencil, detect islands synchronously and lay the chunks out for inspection.</summary>
        public static void ChunkTestBatch()
        {
            try
            {
                Directory.CreateDirectory(OutDir);
                ShaderUtil.allowAsyncCompilation = false;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var root = new GameObject("Studio").transform;
                var rig = LightingRig.Create(root);
                var cam = new GameObject("Cam").AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.16f, 0.16f, 0.18f, 1f);
                cam.nearClipPlane = 0.02f;
                cam.fieldOfView = 40f;
                MakeBox(root, "Table", new Vector3(0, 0.72f, 0), new Vector3(1.4f, 0.04f, 0.9f), new Color(0.42f, 0.27f, 0.16f), 1);
                var pk = Pumpkin.Create("P", PumpkinParams.Hero(7), true, 2, root);
                pk.transform.position = new Vector3(0, 0.74f + pk.BottomOffset, 0);
                var face = new Vector2(0.75f, 0.52f);
                foreach (var s in StencilLibrary.Get("classic").Shapes)
                    pk.Canvas.Polyline(StencilCarver.ToUV(pk.Shape, s.Points, face, true), BrushStroke.Cut(0.0015f));
                // Lid too.
                var lid = new List<Vector2>();
                for (int i = 0; i <= 192; i++)
                {
                    float u = i / 192f;
                    float tri = Mathf.Abs(Mathf.Repeat(u * 12f, 1f) * 2f - 1f) * 2f - 1f;
                    lid.Add(new Vector2(Mathf.Repeat(u, 1f), 0.175f + tri * 0.022f));
                }
                pk.Canvas.Polyline(lid, BrushStroke.Cut(0.0018f));
                pk.Canvas.Flush();
                byte[] data = null;
                pk.Canvas.RequestCutReadback(b => data = b);
                UnityEngine.Rendering.AsyncGPUReadback.WaitAllRequests();
                var islands = IslandDetector.Find(data, CarveCanvas.ReadbackWidth, CarveCanvas.ReadbackHeight);
                Debug.Log($"[ChunkTest] islands={islands.Count}");
                int k = 0;
                foreach (var isl in islands)
                {
                    Debug.Log($"[ChunkTest] island count={isl.Count} top={isl.TouchesTop} bbox=({isl.MinX},{isl.MinY})-({isl.MaxX},{isl.MaxY}) seam={isl.CrossesSeam}");
                    if (isl.Count <= 0) continue;
                    var cd = ChunkBuilder.Build(pk.Shape, isl, CarveCanvas.ReadbackWidth, CarveCanvas.ReadbackHeight);
                    Debug.Log($"[ChunkTest]   chunk verts={cd.Positions.Count} skinTris={cd.Skin.Count / 3} fleshTris={cd.Flesh.Count / 3} lid={cd.IsLid}");
                    var c = PumpkinChunk.Spawn(pk, cd, false);
                    c.Persistent = true;
                    c.transform.position += pk.transform.TransformDirection(cd.OutwardNormal) * 0.06f + Vector3.right * (k - 2) * 0.0f;
                    k++;
                }
                var tex = IslandDetector.ToTexture(islands, CarveCanvas.ReadbackWidth, CarveCanvas.ReadbackHeight);
                pk.Canvas.StampTexture(tex, BrushStroke.Cut(0f));
                pk.Canvas.Flush();
                var c0 = pk.transform.position;
                void Shot(string n, Vector3 pos)
                {
                    cam.transform.position = pos;
                    cam.transform.LookAt(c0);
                    pk.Candle.Tick(1f, 0.016f);
                    pk.ApplyProperties();
                    rig.ApplyGlobals(1f);
                    Render(cam, Path.Combine(OutDir, n + ".png"));
                }
                Shot("chunk_front", c0 + new Vector3(0f, 0.1f, -0.75f));
                Shot("chunk_side", c0 + new Vector3(-0.6f, 0.25f, -0.45f));
                Shot("chunk_below", c0 + new Vector3(0.25f, -0.05f, -0.6f));
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        public const string IconPath = "Assets/PumpkinCarving/Branding/AppIcon.png";

        /// <summary>Renders the lit classic jack-o'-lantern as the 1024² app icon and assigns it.</summary>
        [MenuItem("Pumpkin Carving/Build/Render App Icon")]
        public static void RenderAppIcon()
        {
            ShaderUtil.allowAsyncCompilation = false;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("IconStudio").transform;
            var rig = LightingRig.Create(root);
            // Warm room light keeps the skin bright orange at launcher sizes; the lit candle still
            // makes the face glow.
            rig.SetMood(LightingMood.Room, 0f);

            var cam = new GameObject("IconCamera").AddComponent<Camera>();
            cam.transform.SetParent(root);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.10f, 0.035f, 0.17f, 1f);
            cam.nearClipPlane = 0.02f;
            cam.farClipPlane = 50f;
            cam.allowHDR = false;
            cam.allowMSAA = true;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = false;

            var pk = Pumpkin.Create("IconPumpkin", PumpkinParams.Hero(7), true, 2, root);
            pk.transform.position = new Vector3(0f, pk.BottomOffset, 0f);
            pk.transform.rotation = Quaternion.identity;
            StencilCarver.ApplyInstant(pk.Canvas, StencilLibrary.Get("classic"), new Vector2(0.75f, 0.5f));
            pk.Candle.SetLit(true, true);

            var c = pk.transform.position + Vector3.up * 0.02f;
            cam.transform.position = c + new Vector3(0f, 0.06f, -0.62f);
            cam.transform.LookAt(c);
            cam.fieldOfView = 36f;
            pk.Candle.Tick(2.3f, 0.016f);
            pk.Canvas?.Flush();
            pk.ApplyProperties();
            rig.ApplyGlobals(2.3f);

            Directory.CreateDirectory(Path.GetDirectoryName(IconPath));
            Render(cam, IconPath, 1024, 1024);
            AssetDatabase.ImportAsset(IconPath, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(IconPath);
            importer.textureType = TextureImporterType.Default;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            AssetDatabase.SaveAssets();
            Debug.Log("[RenderStudio] App icon written to " + IconPath);
        }

        public static void RenderAppIconBatch()
        {
            try
            {
                RenderAppIcon();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        public static void RenderAllBatch()
        {
            try
            {
                RenderAll();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        static GameObject MakeBox(Transform parent, string name, Vector3 pos, Vector3 size, Color color, int pattern)
        {
            var b = new MeshBuilder();
            ProcMesh.AddBox(b, Vector3.zero, size, Quaternion.identity, Color.white);
            var go = new GameObject(name);
            go.transform.SetParent(parent);
            go.transform.position = pos;
            go.AddComponent<MeshFilter>().sharedMesh = b.ToMesh(name);
            var mat = PumpkinAssets.NewMaterial("PumpkinCarving/EnvLit");
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Pattern", pattern);
            mat.SetFloat("_Rough", 0.75f);
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        public static void Render(Camera cam, string path) => Render(cam, path, W, H);

        public static void Render(Camera cam, string path, int w, int h)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
        }
    }
}
