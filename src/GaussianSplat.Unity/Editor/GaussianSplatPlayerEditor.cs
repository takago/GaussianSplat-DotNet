using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GaussianSplat.Unity
{
    // Only authoring scenes are previewed; never create generated children in a prefab asset/stage.
    [InitializeOnLoad]
    internal static class GaussianPreviewDriver
    {
        private static double nextUpdate;
        static GaussianPreviewDriver()
        {
            EditorApplication.update += Update;
            EditorApplication.playModeStateChanged += PlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload += ReleaseAll;
            EditorApplication.quitting += ReleaseAll;
        }
        private static GaussianSplatPlayer[] Players() => Resources.FindObjectsOfTypeAll<GaussianSplatPlayer>();
        private static bool InScene(GaussianSplatPlayer p) => p != null && !EditorUtility.IsPersistent(p) &&
            p.gameObject.scene.IsValid() && p.gameObject.scene.isLoaded;
        private static void Update()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (EditorApplication.timeSinceStartup < nextUpdate) return;
            nextUpdate = EditorApplication.timeSinceStartup + .35;
            bool changed = false;
            foreach (var p in Players())
            {
                if (!InScene(p) || !p.isActiveAndEnabled) continue;
                if (PrefabStageUtility.GetPrefabStage(p.gameObject) != null || EditorSceneManager.IsPreviewScene(p.gameObject.scene)) continue;
                changed |= p.EditorRefreshPreview();
            }
            if (changed) SceneView.RepaintAll();
        }
        private static void ReleaseAll()
        {
            foreach (var p in Players()) if (InScene(p)) p.EditorReleasePreview();
        }
        private static void PlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode || state == PlayModeStateChange.ExitingPlayMode) ReleaseAll();
            if (state == PlayModeStateChange.EnteredPlayMode)
                foreach (var p in Players()) if (InScene(p) && p.isActiveAndEnabled && Application.IsPlaying(p.gameObject)) p.EditorEnterPlayMode();
            if (state == PlayModeStateChange.EnteredEditMode) nextUpdate = 0;
        }
    }

    [CustomEditor(typeof(GaussianSplatPlayer))]
    public sealed class GaussianSplatPlayerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var p = (GaussianSplatPlayer)target;
            serializedObject.Update();
            var path = serializedObject.FindProperty("modelPath");
            EditorGUILayout.LabelField("Model", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(path, new GUIContent("Model file"));
            using (new EditorGUI.DisabledScope(Application.isPlaying))
            {
                if (GUILayout.Button("Browse model..."))
                {
                    string file = EditorUtility.OpenFilePanelWithFilters("Choose trusted local Gaussian model", Application.streamingAssetsPath, new[] { "Gaussian models", "glb,spz,ply,splat" });
                    if (!string.IsNullOrEmpty(file)) path.stringValue = PortablePath(file);
                }
                // Accept GLB files from Project view, if imported as Unity objects. Retain a standard file path.
                var asset = EditorGUILayout.ObjectField("Choose project model", null, typeof(UnityEngine.Object), false);
                if (asset != null)
                {
                    string file = AssetDatabase.GetAssetPath(asset);
                    if (GaussianSplatPlayer.SupportsPath(file)) path.stringValue = PortablePath(Path.GetFullPath(file));
                    else Debug.LogWarning("Choose GLB, SPZ, PLY or SPLAT.", p);
                }
                EditorGUILayout.PropertyField(serializedObject.FindProperty("previewInEditor"));
            }
            EditorGUILayout.PropertyField(serializedObject.FindProperty("loadOnEnable"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("gaussianShader"));
            var quality = serializedObject.FindProperty("quality");
            EditorGUILayout.PropertyField(quality);
            if (quality.enumValueIndex == (int)GaussianObjectQuality.Custom)
                EditorGUILayout.PropertyField(serializedObject.FindProperty("maxGaussians"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("staticSourceRdf"));
            EditorGUILayout.HelpBox("Static models: adaptive selection when over budget; Full keeps all valid records (up to 1,048,576). GLB uses uniform sampling. Auto is provisional, not measured XR tuning.", MessageType.Info);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("modelSize"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("radius"));
            EditorGUILayout.Space(); EditorGUILayout.LabelField("Animation", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("playOnLoad"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("loop"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("speed"));
            serializedObject.ApplyModifiedProperties();
            if (p.IsLoading) EditorGUILayout.HelpBox("Loading model (CPU preparation)...", MessageType.Info);
            else if (p.IsLoaded) EditorGUILayout.LabelField($"{p.Count:N0}/{p.SourceCount:N0} Gaussians | {p.ClipCount} clip(s)");
            if (!string.IsNullOrEmpty(p.LastError)) EditorGUILayout.HelpBox(p.LastError, MessageType.Warning);
            if (!Application.isPlaying && GUILayout.Button("Refresh preview"))
            {
                // Let the next editor update rebuild; safe outside Inspector serialization.
                EditorApplication.delayCall += () => { if (p != null && !Application.isPlaying) p.EditorReleasePreview(); };
            }
            if (Application.isPlaying && p.IsLoading && GUILayout.Button("Cancel load")) p.CancelLoad();
            if (Application.isPlaying && p.IsLoaded && GUILayout.Button("Unload")) p.Unload();
            if (!Application.isPlaying) EditorGUILayout.HelpBox("Scene preview shows the initial pose. Keep portable models under StreamingAssets; absolute paths are local to this machine.", MessageType.Info);
        }
        private static string PortablePath(string path)
        {
            string full = Path.GetFullPath(path);
            string root = Path.GetFullPath(Application.streamingAssetsPath).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return full.StartsWith(root, StringComparison.Ordinal) ? full.Substring(root.Length).Replace('\\', '/') : full;
        }
        [MenuItem("GameObject/Gaussian Splat/Gaussian Object", false, 10)]
        private static void AddObject(MenuCommand command)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var go = new GameObject("Gaussian Object");
            GameObjectUtility.SetParentAndAlign(go, command.context as GameObject);
            go.AddComponent<GaussianSplatPlayer>();
            Undo.RegisterCreatedObjectUndo(go, "Create Gaussian Object");
            Selection.activeGameObject = go;
        }
    }
}
