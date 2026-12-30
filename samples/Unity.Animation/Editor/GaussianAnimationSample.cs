using System.IO;
using GaussianSplat.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace GaussianSplat.Unity.Samples
{
    internal static class GaussianAnimationSample
    {
        [MenuItem("GaussianSplat/Samples/Robot animation")]
        private static void Robot() => Create("robot-animated.glb");
        [MenuItem("GaussianSplat/Samples/Torus animation")]
        private static void Torus() => Create("torus-animated.glb");
        [MenuItem("GaussianSplat/Samples/Magic circle animation")]
        private static void Circle() => Create("magic-circle.glb");
        [MenuItem("GaussianSplat/Samples/Nembutsu animation")]
        private static void Nembutsu() => Create("magic-circle-namuamidabutsu.glb");
        [MenuItem("GaussianSplat/Samples/Static torus")]
        private static void Static() => Create("torus-static.glb");
        [MenuItem("GaussianSplat/Samples/Open local Gaussian GLB")]
        private static void Local()
        {
            string path = EditorUtility.OpenFilePanel("Open trusted local Gaussian GLB", "", "glb");
            if (!string.IsNullOrEmpty(path)) Create(path);
        }
        private static void Create(string file)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("Exit Play mode first."); return; }
            if (GraphicsSettings.currentRenderPipeline == null ||
                !GraphicsSettings.currentRenderPipeline.GetType().FullName.Contains("Universal"))
            { Debug.LogError("Create/open a Unity Universal 3D (URP) project first."); return; }
            string relative = Path.IsPathRooted(file) ? file : "GaussianSplatDotNet/" + file;
            string path = Path.IsPathRooted(relative) ? relative : Path.Combine(Application.streamingAssetsPath, relative);
            if (!File.Exists(path)) { Debug.LogError("Missing GLB: " + path); return; }
            var shader = Shader.Find("GaussianSplat/Unity/AnisotropicURP");
            if (shader == null || !shader.isSupported) { Debug.LogError("Gaussian shader unavailable. Inspect Unity shader errors."); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Main Camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.035f,.045f,.06f,1);
            camera.nearClipPlane = .05f; camera.farClipPlane = 100f; camera.fieldOfView = 45f;
            camera.transform.position = new Vector3(0,.65f,-2.4f);
            camera.transform.rotation = Quaternion.LookRotation(-camera.transform.position,Vector3.up);
            var obj = new GameObject("Gaussian animation");
            var player = obj.AddComponent<GaussianSplatPlayer>();
            player.gaussianShader = shader; player.modelPath = relative;
            obj.AddComponent<GaussianAnimationControls>();
            Selection.activeGameObject = obj;
            EditorSceneManager.MarkSceneDirty(obj.scene);
            Debug.Log("GaussianSplat sample ready. Press Play. Use Game view playback controls.");
        }
    }
}
