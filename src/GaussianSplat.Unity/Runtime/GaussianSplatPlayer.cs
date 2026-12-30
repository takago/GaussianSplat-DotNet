using System;
using System.IO;
using GaussianSplat.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace GaussianSplat.Unity
{
    /// <summary>GLB Gaussian node animation in Unity URP. All calls are on the Unity main thread.</summary>
    [DisallowMultipleComponent]
    public sealed class GaussianSplatPlayer : MonoBehaviour
    {
        [Tooltip("Local GLB file, absolute or relative to StreamingAssets (desktop only).")]
        public string modelPath = "GaussianSplatDotNet/robot-animated.glb";
        public Shader gaussianShader;
        [Range(1, 300000)] public int maxGaussians = 50000;
        [Min(0.001f)] public float modelSize = 1f;
        [Range(1, 3)] public float radius = 3f;
        public bool playOnLoad = true;
        public bool loop = true;
        public float speed = 1f;
        private GltfScene scene;
        private GltfPlayer player;
        private GaussianSplatMesh backend;
        private double seconds;
        private int clip = -1;
        private bool playing;

        public int Count => scene == null ? 0 : scene.Model.Splats.Length;
        public int SourceCount => scene == null ? 0 : scene.Model.SourceCount;
        public int ClipCount => scene == null ? 0 : scene.Clips.Length;
        public int ClipIndex => clip;
        public string ClipName => clip >= 0 ? scene.Clips[clip].Name : "Rest pose";
        public double TimeSeconds => seconds;
        public float Duration => clip >= 0 ? scene.Clips[clip].Duration : 0;
        public bool IsPlaying => playing;
        public bool IsLoaded => backend != null;

        private void OnEnable()
        {
            if (!Application.isPlaying) return;
            try
            {
                Load(Path.IsPathRooted(modelPath) ? modelPath : Path.Combine(Application.streamingAssetsPath, modelPath));
            }
            catch (Exception e) { Debug.LogError("GaussianSplat: " + e.Message, this); }
        }

        /// <summary>Load a trusted local GLB, replacing the old model only after successful preparation.</summary>
        public void Load(string path)
        {
            if (!Application.isPlaying || !isActiveAndEnabled)
                throw new InvalidOperationException("Load requires an enabled player in Play mode.");
            if (!string.Equals(Path.GetExtension(path), ".glb", StringComparison.OrdinalIgnoreCase))
                throw new NotSupportedException("Unity dev1 accepts Gaussian GLB only.");
            if (maxGaussians < 1 || maxGaussians > 300000 || !Finite(modelSize) || modelSize <= 0)
                throw new ArgumentOutOfRangeException("Invalid budget or model size.");
            if (!Finite(radius) || radius < 1 || radius > 3) throw new ArgumentOutOfRangeException(nameof(radius));
            var shader = gaussianShader != null ? gaussianShader : Shader.Find("GaussianSplat/Unity/AnisotropicURP");
            if (shader == null || !shader.isSupported) throw new InvalidOperationException("Gaussian URP shader unavailable or unsupported.");
            var next = GltfScene.Load(path, maxGaussians);
            var nextPlayer = next.CreatePlayer(modelSize);
            int nextClip = next.Clips.Length == 0 ? -1 : 0;
            nextPlayer.Evaluate(nextClip, 0, loop);
            var nextBackend = new GaussianSplatMesh(transform, next, shader);
            try { nextBackend.SetPose(nextPlayer, radius); }
            catch { nextBackend.Dispose(); throw; }
            Unload();
            scene = next; player = nextPlayer; backend = nextBackend;
            clip = nextClip; seconds = 0; playing = playOnLoad && clip >= 0;
            RenderPipelineManager.beginCameraRendering += SortForCamera;
            Debug.Log($"GaussianSplat: loaded {Count:N0}/{SourceCount:N0}, {ClipCount} clip(s), {ClipName}, duration={Duration:F2}s", this);
        }

        public void SelectClip(int index)
        {
            if (scene == null || index < -1 || index >= scene.Clips.Length) throw new ArgumentOutOfRangeException(nameof(index));
            clip = index; seconds = 0; playing = playing && clip >= 0; ApplyPose();
        }
        public void Play() { if (clip >= 0) { if (!loop && seconds >= Duration) seconds = 0; playing = true; ApplyPose(); } }
        public void Pause() => playing = false;
        public void Seek(double time)
        {
            if (player == null || double.IsNaN(time) || double.IsInfinity(time)) throw new ArgumentOutOfRangeException(nameof(time));
            seconds = Math.Max(0, time); ApplyPose();
        }
        private static bool Finite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);
        private void LateUpdate()
        {
            if (backend == null) return;
            if (playing && clip >= 0 && Finite(speed))
            {
                seconds = Math.Max(0, seconds + Time.deltaTime * speed);
                if (!loop && seconds >= Duration) { seconds = Duration; playing = false; }
                ApplyPose();
            }
            else backend.SetRadius(Mathf.Clamp(radius, 1, 3));
        }
        private void ApplyPose()
        {
            if (backend == null) return;
            if (loop && Duration > 0) seconds %= Duration;
            else if (clip >= 0) seconds = Math.Min(seconds, Duration);
            player.Evaluate(clip, seconds, loop);
            backend.SetPose(player, Mathf.Clamp(radius, 1, 3));
        }
        private void SortForCamera(ScriptableRenderContext context, Camera camera)
        {
            if (backend != null && camera != null &&
                (camera.cullingMask & (1 << gameObject.layer)) != 0 && camera.cameraType != CameraType.Preview)
                backend.Sort(camera, player);
        }
        public void Unload()
        {
            RenderPipelineManager.beginCameraRendering -= SortForCamera;
            backend?.Dispose(); backend = null; player = null; scene = null;
            seconds = 0; clip = -1; playing = false;
        }
        private void OnDisable() => Unload();
        private void OnDestroy() => Unload();
    }
}
