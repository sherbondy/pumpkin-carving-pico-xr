using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PumpkinCarving.EditorTools
{
    /// <summary>
    /// Enters play mode in the main scene so the runtime AutoPilot (driven by command-line args)
    /// can run a scripted session and write frames:
    ///   Unity -projectPath . -executeMethod PumpkinCarving.EditorTools.PlayModeRunner.Run
    ///         -autopilot tour -autopilotCapture Screenshots/play -autopilotQuit
    /// </summary>
    public static class PlayModeRunner
    {
        public static void Run()
        {
            ShaderUtil.allowAsyncCompilation = false;
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath);
            EditorApplication.isPlaying = true;
        }

        [MenuItem("Pumpkin Carving/Testing/Play (Editor Simulation)")]
        public static void Play()
        {
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath);
            EditorApplication.isPlaying = true;
        }
    }
}
