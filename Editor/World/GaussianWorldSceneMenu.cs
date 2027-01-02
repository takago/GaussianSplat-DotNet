using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace GaussianSplat.Unity
{
    internal static class GaussianWorldSceneMenu
    {
        [MenuItem("GaussianSplat/Samples/Gaussian AI World (Text)")]
        private static void TextDemo() => CreateSample(false);
        [MenuItem("GaussianSplat/Samples/Gaussian AI World (Voice)")]
        private static void VoiceDemo() => CreateSample(true);
        [MenuItem("GameObject/GaussianSplat/World Controller", false, 10)]
        private static void AddWorld(MenuCommand command)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var shader = FindShader(); if (shader == null) return;
            var go = new GameObject("Gaussian World");
            GameObjectUtility.SetParentAndAlign(go, command.context as GameObject);
            Undo.RegisterCreatedObjectUndo(go,"Create Gaussian World");
            var world = Undo.AddComponent<GaussianWorldController>(go);
            world.gaussianShader = shader;
            // Existing scene cameras, root and user frame are owned by the host.
            world.referenceCamera = Camera.main;
            Selection.activeGameObject = go;
            EditorSceneManager.MarkSceneDirty(go.scene);
        }
        private static Shader FindShader()
        {
            if (GraphicsSettings.currentRenderPipeline == null || !GraphicsSettings.currentRenderPipeline.GetType().FullName.Contains("Universal"))
            { Debug.LogError("Create or open a Unity Universal 3D (URP) project first."); return null; }
            var shader = Shader.Find("GaussianSplat/Unity/AnisotropicURP");
            if (shader == null || !shader.isSupported) { Debug.LogError("Gaussian shader unavailable. Check shader compilation."); return null; }
            return shader;
        }
        // Samples~ is deliberately not imported into Assets. Only the two trusted,
        // bundled models are copied for the portable runtime loader. Never overwrite.
        private static bool EnsureModels()
        {
            try
            {
                var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/jp.takago.gaussiansplat/package.json");
                if (package == null) throw new InvalidOperationException("Package not found.");
                string source = Path.Combine(package.resolvedPath,"Samples~","Examples","Models");
                string target = Path.Combine(Application.streamingAssetsPath,"GaussianSplatDotNet");
                Directory.CreateDirectory(target);
                foreach (string name in new[]{"robot-animated.glb","summoning-circle-flat.glb"})
                {
                    string destination = Path.Combine(target,name);
                    if (!File.Exists(destination)) File.Copy(Path.Combine(source,name),destination,false);
                }
                AssetDatabase.Refresh(); return true;
            }
            catch (Exception e) { Debug.LogError("Bundled models could not be installed: " + e.GetType().Name); return false; }
        }
        private static void CreateSample(bool voice)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var shader = FindShader(); if (shader == null) return;
            // New demo scene is explicit; never replace a user's unsaved scene silently.
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!EnsureModels()) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.AddComponent<Camera>();
            cameraObject.AddComponent<AudioListener>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.18f,.20f,.23f,1);
            camera.nearClipPlane = .05f; camera.farClipPlane = 100; camera.fieldOfView = 60;
            camera.transform.SetPositionAndRotation(new Vector3(0,1.6f,-3), Quaternion.Euler(16,0,0));
            var worldRoot = new GameObject("Generated Objects").transform;
            var go = new GameObject(voice ? "Gaussian AI World (Voice)" : "Gaussian AI World (Text)");
            var world = go.AddComponent<GaussianWorldController>();
            world.gaussianShader = shader; world.referenceCamera = camera; world.worldRoot = worldRoot;
            world.enableTextDialogue = !voice; world.summoningEffect = false;
            var panel = go.AddComponent<GaussianWorldPanel>();
            panel.controller = world;
            panel.initialTab = voice ? GaussianWorldPanel.Tab.Library : GaussianWorldPanel.Tab.Chat;
            if (voice)
            {
                var audio = go.AddComponent<AudioSource>(); audio.playOnAwake = false; audio.spatialBlend = 0;
                var dialogue = go.AddComponent<GaussianVoiceDialogue>(); dialogue.controller = world; dialogue.output = audio;
            }
            Selection.activeGameObject = go;
            EditorSceneManager.MarkSceneDirty(scene);
            GaussianWorldSettingsWindow.Open();
            Debug.Log("Gaussian AI World sample ready. Save connection settings, press Play, then explicitly start voice if desired.");
        }
    }
    [CustomEditor(typeof(GaussianWorldController),true), CanEditMultipleObjects]
    internal sealed class GaussianWorldControllerInspector : Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            if (GUILayout.Button("Open AI World Connection Settings")) GaussianWorldSettingsWindow.Open();
            EditorGUILayout.HelpBox("Server credentials are kept outside the scene. Assign World Root and Reference Camera or User Anchor for an existing display/XR scene.",MessageType.Info);
        }
    }
    [CustomEditor(typeof(GaussianVoiceDialogue)), CanEditMultipleObjects]
    internal sealed class GaussianVoiceDialogueInspector : Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            if (GUILayout.Button("Open AI World Connection Settings")) GaussianWorldSettingsWindow.Open();
            EditorGUILayout.HelpBox("Assign a dedicated AudioSource and keep one AudioListener. No microphone starts automatically.",MessageType.Info);
        }
    }
}
