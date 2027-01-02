using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace GSdnt
{
    internal static class ContentSceneMenu
    {
        [MenuItem("GSdnt/Demos/Text Interaction")]
        private static void TextDemo() => CreateDemo(false);
        [MenuItem("GSdnt/Demos/Voice Interaction")]
        private static void VoiceDemo() => CreateDemo(true);
        [MenuItem("GameObject/GSdnt/Content Manager", false, 10)]
        private static void AddContentManager(MenuCommand command)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var shader = FindShader(); if (shader == null) return;
            var go = new GameObject("GSdnt Content");
            GameObjectUtility.SetParentAndAlign(go, command.context as GameObject);
            Undo.RegisterCreatedObjectUndo(go,"Create GSdnt Content");
            var world = Undo.AddComponent<ContentManager>(go);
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
        private static void CreateDemo(bool voice)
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
            var contentRoot = new GameObject("Generated Objects").transform;
            var go = new GameObject(voice ? "Voice Interaction" : "Text Interaction");
            var world = go.AddComponent<ContentManager>();
            world.gaussianShader = shader; world.referenceCamera = camera; world.contentRoot = contentRoot;
            world.enableTextDialogue = !voice; world.summoningEffect = false;
            var panel = go.AddComponent<ContentPanel>();
            panel.controller = world;
            panel.initialTab = voice ? ContentPanel.Tab.Library : ContentPanel.Tab.Chat;
            if (voice)
            {
                var audio = go.AddComponent<AudioSource>(); audio.playOnAwake = false; audio.spatialBlend = 0;
                var dialogue = go.AddComponent<VoiceDialogue>(); dialogue.controller = world; dialogue.output = audio;
            }
            Selection.activeGameObject = go;
            EditorSceneManager.MarkSceneDirty(scene);
            ConnectionSettingsWindow.Open();
            Debug.Log("GSdnt Content demo ready. Save connection settings, press Play, then explicitly start voice if desired.");
        }
    }
    [CustomEditor(typeof(ContentManager),true), CanEditMultipleObjects]
    internal sealed class ContentManagerInspector : Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            if (GUILayout.Button("Open Connection Settings")) ConnectionSettingsWindow.Open();
            EditorGUILayout.HelpBox("Server credentials are kept outside the scene. Assign Content Root and Reference Camera or User Anchor for an existing display/XR scene.",MessageType.Info);
        }
    }
    [CustomEditor(typeof(VoiceDialogue)), CanEditMultipleObjects]
    internal sealed class VoiceDialogueInspector : Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            if (GUILayout.Button("Open Connection Settings")) ConnectionSettingsWindow.Open();
            EditorGUILayout.HelpBox("Assign a dedicated AudioSource and keep one AudioListener. No microphone starts automatically.",MessageType.Info);
        }
    }
}
