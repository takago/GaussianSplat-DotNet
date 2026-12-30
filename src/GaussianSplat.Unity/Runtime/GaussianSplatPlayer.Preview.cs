#if UNITY_EDITOR
using System;
using UnityEngine;

namespace GaussianSplat.Unity
{
    public sealed partial class GaussianSplatPlayer
    {
        // Called by the Editor driver on its update loop, never from OnValidate or a render callback.
        private (string Path, int Budget, GaussianObjectQuality Quality, bool Rdf, float Size, Shader Shader, ColorSpace Color)? previewKey;
        private float previewRadius = -1;

        public bool EditorRefreshPreview()
        {
            if (Application.IsPlaying(gameObject) || !isActiveAndEnabled) return false;
            if (!previewInEditor || string.IsNullOrWhiteSpace(modelPath))
            {
                bool changed = previewKey.HasValue || IsLoaded || LastError != null;
                if (changed) EditorReleasePreview();
                return changed;
            }
            var key = (modelPath, maxGaussians, quality, staticSourceRdf, modelSize, gaussianShader, QualitySettings.activeColorSpace);
            if (previewKey.HasValue && previewKey.Value.Equals(key) && (backend != null || previewRadius.Equals(radius)))
            {
                if (backend == null || previewRadius.Equals(radius)) return false;
                backend.SetRadius(Mathf.Clamp(radius, 1, 3)); previewRadius = radius;
                return true;
            }
            // In edit mode reload synchronously once per settings change. Failed loads are not retried each update.
            EditorReleasePreview();
            previewKey = key; previewRadius = radius;
            try
            {
                string fullPath = ResolvePath(modelPath); ValidateSettings();
                var shader = GetShader();
                Install(fullPath, Prepare(fullPath, EffectiveBudget(), modelSize, quality == GaussianObjectQuality.Full, staticSourceRdf), shader, true);
            }
            catch (Exception e) { LastError = e.Message; Debug.LogWarning("GaussianSplat preview: " + e.Message, this); }
            return true;
        }
        public void EditorReleasePreview()
        {
            previewKey = null; previewRadius = -1;
            runtimeStarted = false; Unload();
        }
        public void EditorEnterPlayMode() => StartRuntime();
        private void Reset()
        {
            gaussianShader = Shader.Find("GaussianSplat/Unity/AnisotropicURP");
        }
    }
}
#endif
