using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using GaussianSplat.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace GaussianSplat.Unity
{
    /// <summary>Local Gaussian GLB component. Call the public API on the Unity main thread.</summary>
    [ExecuteAlways, DisallowMultipleComponent, AddComponentMenu("Gaussian Splat/Gaussian Splat Player")]
    public sealed partial class GaussianSplatPlayer : MonoBehaviour
    {
        [Tooltip("Local GLB file, absolute or relative to StreamingAssets (desktop only).")]
        public string modelPath = "GaussianSplatDotNet/robot-animated.glb";
        public Shader gaussianShader;
        [Range(1, 300000)] public int maxGaussians = 50000;
        [Min(0.001f)] public float modelSize = 1f;
        [Range(1, 3)] public float radius = 3f;
        public bool loadOnEnable = true;
        public bool previewInEditor = true;
        public bool playOnLoad = true;
        public bool loop = true;
        public float speed = 1f;

        private GltfScene scene;
        private GltfPlayer player;
        private GaussianSplatMesh backend;
        private double seconds;
        private int clip = -1;
        private bool playing, runtimeStarted;
        private CancellationTokenSource pending;
        // A cancelled decode may still be finishing. Limit CPU preparation to one per component.
        private readonly SemaphoreSlim decodeGate = new SemaphoreSlim(1, 1);

        public int Count => scene == null ? 0 : scene.Model.Splats.Length;
        public int SourceCount => scene == null ? 0 : scene.Model.SourceCount;
        public int ClipCount => scene == null ? 0 : scene.Clips.Length;
        public int ClipIndex => clip;
        public string ClipName => clip >= 0 ? scene.Clips[clip].Name : "Rest pose";
        public double TimeSeconds => seconds;
        public float Duration => clip >= 0 ? scene.Clips[clip].Duration : 0;
        public bool IsPlaying => playing;
        public bool IsLoaded => backend != null;
        public bool IsLoading => pending != null;
        public string LoadedPath { get; private set; }
        public string LastError { get; private set; }

        private void OnEnable()
        {
            if (Application.IsPlaying(gameObject)) StartRuntime();
        }
        private async void StartRuntime()
        {
            if (runtimeStarted || !Application.IsPlaying(gameObject) || !isActiveAndEnabled) return;
            runtimeStarted = true;
            // Also handles Enter Play Mode with scene/domain reload disabled.
            Unload();
            if (!loadOnEnable || string.IsNullOrWhiteSpace(modelPath)) return;
            try { await LoadAsync(modelPath); }
            catch (OperationCanceledException) { }
            catch (Exception e) { if (this != null) Debug.LogError("GaussianSplat: " + e.Message, this); }
        }

        private void RequireRuntime()
        {
            if (this == null || !Application.IsPlaying(gameObject) || !isActiveAndEnabled)
                throw new InvalidOperationException("Load requires an enabled player in Play mode.");
        }
        private static string ResolvePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Choose a GLB file.", nameof(path));
            if (!string.Equals(Path.GetExtension(path), ".glb", StringComparison.OrdinalIgnoreCase))
                throw new NotSupportedException("Unity dev2 accepts Gaussian GLB only.");
            return Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(Application.streamingAssetsPath, path));
        }
        private void ValidateSettings()
        {
            if (maxGaussians < 1 || maxGaussians > 300000 || !Finite(modelSize) || modelSize <= 0)
                throw new ArgumentOutOfRangeException("Invalid budget or model size.");
            if (!Finite(radius) || radius < 1 || radius > 3) throw new ArgumentOutOfRangeException(nameof(radius));
        }
        private Shader GetShader()
        {
            var shader = gaussianShader != null ? gaussianShader : Shader.Find("GaussianSplat/Unity/AnisotropicURP");
            if (shader == null || !shader.isSupported) throw new InvalidOperationException("Gaussian URP shader unavailable or unsupported.");
            return shader;
        }
        private static (GltfScene Scene, GltfPlayer Player) Prepare(string path, int budget, float size)
        {
            // Pure C# only, safe to run on a worker. No Unity API here.
            var model = GltfScene.Load(path, budget);
            var pose = model.CreatePlayer(size);
            pose.Evaluate(model.Clips.Length == 0 ? -1 : 0, 0);
            return (model, pose);
        }
        private void Install(string path, (GltfScene Scene, GltfPlayer Player) prepared, Shader shader, bool preview)
        {
            var nextBackend = new GaussianSplatMesh(transform, prepared.Scene, shader, preview);
            try { nextBackend.SetPose(prepared.Player, radius); }
            catch { nextBackend.Dispose(); throw; }
            // Commit only after successful GPU preparation; the old animation remains alive until then.
            ReleaseModel();
            scene = prepared.Scene; player = prepared.Player; backend = nextBackend;
            clip = scene.Clips.Length == 0 ? -1 : 0;
            seconds = 0; playing = !preview && playOnLoad && clip >= 0;
            LoadedPath = path; LastError = null;
            RenderPipelineManager.beginCameraRendering += SortForCamera;
            if (!preview) Debug.Log($"GaussianSplat: loaded {Count:N0}/{SourceCount:N0}, {ClipCount} clip(s), {ClipName}, duration={Duration:F2}s", this);
        }

        /// <summary>Synchronous desktop GLB load; useful for small files. Does not change modelPath.</summary>
        public void Load(string path)
        {
            RequireRuntime(); CancelLoad(); LastError = null;
            try
            {
                string fullPath = ResolvePath(path); ValidateSettings(); var shader = GetShader();
                Install(fullPath, Prepare(fullPath, maxGaussians, modelSize), shader, false);
            }
            catch (Exception e) { LastError = e.Message; throw; }
        }

        /// <summary>Decode off the main thread, then upload on the Unity thread. Latest request wins.
        /// Cancellation prevents installation, but does not interrupt the GLB parser mid-file.</summary>
        public async Task LoadAsync(string path, CancellationToken cancellationToken = default)
        {
            RequireRuntime(); CancelLoad(); LastError = null;
            var request = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            pending = request;
            var token = request.Token;
            try
            {
                token.ThrowIfCancellationRequested();
                string fullPath = ResolvePath(path); ValidateSettings(); var shader = GetShader();
                int budget = maxGaussians; float size = modelSize;
                // Capture only managed inputs. Do not touch Unity objects on this worker.
                var gate = decodeGate;
                var prepared = await Task.Run(async () =>
                {
                    await gate.WaitAsync(token).ConfigureAwait(false);
                    try { token.ThrowIfCancellationRequested(); return Prepare(fullPath, budget, size); }
                    finally { gate.Release(); }
                }, token);
                // Unity SynchronizationContext resumes here on the main thread.
                token.ThrowIfCancellationRequested();
                if (!ReferenceEquals(pending, request)) throw new OperationCanceledException(token);
                RequireRuntime(); ValidateSettings();
                Install(fullPath, prepared, shader, false);
            }
            catch (Exception e) when (token.IsCancellationRequested)
            {
                throw new OperationCanceledException("Gaussian GLB load cancelled.", e, token);
            }
            catch (Exception e) when (!(e is OperationCanceledException))
            {
                if (ReferenceEquals(pending, request)) LastError = e.Message;
                throw;
            }
            finally
            {
                if (ReferenceEquals(pending, request)) pending = null;
                request.Dispose();
            }
        }

        /// <summary>Create a normal GameObject, load a model, and return its component.
        /// The caller owns the GameObject. Pass a serialized shader reference for player builds.</summary>
        public static async Task<GaussianSplatPlayer> CreateAsync(string path, Shader shader = null,
            Transform parent = null, CancellationToken cancellationToken = default)
        {
            if (!Application.isPlaying || (parent != null && !Application.IsPlaying(parent.gameObject)))
                throw new InvalidOperationException("CreateAsync requires Play mode.");
            cancellationToken.ThrowIfCancellationRequested();
            var obj = new GameObject("Gaussian Object");
            obj.SetActive(false);
            try
            {
                if (parent != null) { obj.transform.SetParent(parent, false); obj.layer = parent.gameObject.layer; }
                var component = obj.AddComponent<GaussianSplatPlayer>();
                component.modelPath = path; component.gaussianShader = shader; component.loadOnEnable = false;
                obj.SetActive(true);
                await component.LoadAsync(path, cancellationToken);
                component.loadOnEnable = true; // reload the initial file if re-enabled later
                return component;
            }
            catch { if (obj != null) Destroy(obj); throw; }
        }
        public void CancelLoad()
        {
            var request = pending; pending = null; request?.Cancel();
        }
        public void SelectClip(int index)
        {
            if (scene == null || index < -1 || index >= scene.Clips.Length) throw new ArgumentOutOfRangeException(nameof(index));
            clip = index; seconds = 0; playing = playing && clip >= 0; ApplyPose();
        }
        public void Play() { if (Application.IsPlaying(gameObject) && clip >= 0) { if (!loop && seconds >= Duration) seconds = 0; playing = true; ApplyPose(); } }
        public void Pause() => playing = false;
        public void Seek(double time)
        {
            if (player == null || double.IsNaN(time) || double.IsInfinity(time)) throw new ArgumentOutOfRangeException(nameof(time));
            seconds = Math.Max(0, time); ApplyPose();
        }
        private static bool Finite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);
        private void LateUpdate()
        {
            if (backend == null || !Application.IsPlaying(gameObject)) return;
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
            if (backend == null || camera == null || camera.cameraType == CameraType.Preview) return;
            backend.SyncLayer(gameObject.layer);
            if ((camera.cullingMask & (1 << gameObject.layer)) != 0) backend.Sort(camera, player);
        }
        private void ReleaseModel()
        {
            RenderPipelineManager.beginCameraRendering -= SortForCamera;
            backend?.Dispose(); backend = null; player = null; scene = null;
            seconds = 0; clip = -1; playing = false; LoadedPath = null;
        }
        public void Unload() { CancelLoad(); ReleaseModel(); LastError = null; }
        private void OnDisable()
        {
#if UNITY_EDITOR
            EditorReleasePreview();
#else
            runtimeStarted = false; Unload();
#endif
        }
        private void OnDestroy() => Unload();
    }
}
