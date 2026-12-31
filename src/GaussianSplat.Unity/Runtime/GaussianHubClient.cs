using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using GaussianSplat.Core.Remote;
using UnityEngine;

namespace GaussianSplat.Unity
{
    /// <summary>Object-only Hub client. Construct and call on the Unity main thread.
    /// Never store an administrator key in a scene, prefab or public build.</summary>
    public sealed class GaussianHubClient : IDisposable
    {
        private readonly RemoteClient remote;
        private readonly ServerProfile profile;
        public HubObjects Objects { get; }
        public HubGeneration Jobs => Objects.Jobs;
        public GaussianHubClient(ServerProfile profile, string cacheDirectory)
        {
            this.profile = profile ?? throw new ArgumentNullException(nameof(profile));
            remote = new RemoteClient(profile, cacheDirectory);
            if (profile.TransportWarning() is string warning)
                Debug.LogWarning("GaussianSplat Hub: " + warning);
            Objects = new HubObjects(remote);
        }
        public void Dispose() => remote.Dispose();
        public Task<string> TestConnectionAsync(CancellationToken ct = default) => remote.TestConnectionAsync(ct);
        public Task<RemotePage> ListAsync(string query = "", int offset = 0, CancellationToken ct = default) => Objects.ListAsync(query, offset, ct);
        // Convenience API: signature and hash verification, decoding, then normal Unity GameObject creation.
        public async Task<GaussianSplatPlayer> CreateAsync(Guid id, Shader shader, Transform parent = null,
            CancellationToken ct = default, GaussianObjectQuality quality = GaussianObjectQuality.Balanced)
        {
            var file = await Objects.DownloadAsync(id, ct);
            return await DisplayDownloadedAsync(file, shader, parent, ct, quality);
        }
        // Explicit budget overloads preserve the existing public method signatures.
        public async Task<GaussianSplatPlayer> CreateAsync(Guid id, Shader shader, GaussianObjectQuality quality,
            int maxGaussians, Transform parent = null, CancellationToken ct = default)
        {
            _ = GaussianObjectQualities.Budget(quality, maxGaussians, Application.platform == RuntimePlatform.Android);
            var file = await Objects.DownloadAsync(id, ct);
            return await DisplayDownloadedAsync(file, shader, quality, maxGaussians, parent, ct);
        }
        public async Task LoadAsync(GaussianSplatPlayer target, Guid id, GaussianObjectQuality quality,
            int maxGaussians, CancellationToken ct = default)
        {
            _ = GaussianObjectQualities.Budget(quality, maxGaussians, Application.platform == RuntimePlatform.Android);
            var file = await Objects.DownloadAsync(id, ct);
            await LoadDownloadedAsync(target, file, quality, maxGaussians, ct);
        }
        // Only use results obtained from this client's verified Objects API.
        public async Task LoadDownloadedAsync(GaussianSplatPlayer target, RemoteDownload file,
            GaussianObjectQuality quality, int maxGaussians, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            if (target == null) throw new InvalidOperationException("Target was removed.");
            if (file.Manifest.Kind != "object" || !profile.AcceptsManifestTrust(file.Manifest.Trust))
                throw new InvalidDataException("Hub Object does not satisfy the signature policy.");
            if (!target.staticSourceRdf && file.Manifest.Format == "spz") throw new InvalidOperationException("Hub SPZ uses RDF; enable Static Source Rdf.");
            _ = GaussianObjectQualities.Budget(quality, maxGaussians, Application.platform == RuntimePlatform.Android);
            var oldQuality = target.quality; int oldBudget = target.maxGaussians;
            target.quality = quality; target.maxGaussians = maxGaussians;
            try {
                await target.LoadAsync(file.Path, ct, file.Manifest.GaussianCount);
                target.loadOnEnable = false;
            }
            catch {
                if (target != null) { target.quality = oldQuality; target.maxGaussians = oldBudget; }
                throw;
            }
        }
        public async Task LoadAsync(GaussianSplatPlayer target, Guid id, CancellationToken ct = default)
        {
            var file = await Objects.DownloadAsync(id, ct);
            ct.ThrowIfCancellationRequested();
            if (target == null) throw new InvalidOperationException("Target was removed.");
            if (!target.staticSourceRdf && file.Manifest.Format == "spz") throw new InvalidOperationException("Hub SPZ uses RDF; enable Static Source Rdf.");
            await target.LoadAsync(file.Path, ct, file.Manifest.GaussianCount);
            target.loadOnEnable = false; // require another verified Hub load after disable/re-enable
        }
        // Keep the original static API strict for existing callers. For an actual
        // download from this client's Objects API, use DisplayDownloadedAsync.
        public static Task<GaussianSplatPlayer> DisplayAsync(RemoteDownload file, Shader shader, Transform parent = null,
            CancellationToken ct = default, GaussianObjectQuality quality = GaussianObjectQuality.Balanced)
            => DisplayWithPolicyAsync(file, new ServerProfile { Signature = SignaturePolicy.Required }, shader, parent, ct, quality);

        public Task<GaussianSplatPlayer> DisplayDownloadedAsync(RemoteDownload file, Shader shader, Transform parent = null,
            CancellationToken ct = default, GaussianObjectQuality quality = GaussianObjectQuality.Balanced)
            => DisplayWithPolicyAsync(file, profile, shader, parent, ct, quality);

        public Task<GaussianSplatPlayer> DisplayDownloadedAsync(RemoteDownload file, Shader shader, GaussianObjectQuality quality,
            int maxGaussians, Transform parent = null, CancellationToken ct = default)
            => DisplayWithPolicyAsync(file, profile, shader, parent, ct, quality, maxGaussians);

        private static async Task<GaussianSplatPlayer> DisplayWithPolicyAsync(RemoteDownload file, ServerProfile profile, Shader shader,
            Transform parent, CancellationToken ct, GaussianObjectQuality quality, int maxGaussians = 50000)
        {
            if (file.Manifest.Kind != "object" || !profile.AcceptsManifestTrust(file.Manifest.Trust)) throw new InvalidDataException("Hub Object does not satisfy the signature policy.");
            var model = await GaussianSplatPlayer.CreateAsync(file.Path, shader, parent, ct, quality, maxGaussians: maxGaussians, expectedSourceCount: file.Manifest.GaussianCount);
            model.loadOnEnable = false;
            return model;
        }
        // The user-local store is shared by desktop Unity projects; explicit environment API remains available.
        public static ServerProfile ResolveProfile() => HubProfileStore.Resolve(HubProfileStore.DefaultPath());
        public static GaussianHubClient FromSettings() => FromProfile(ResolveProfile());
        public static GaussianHubClient FromEnvironment() => FromProfile(ServerProfile.FromHubEnvironment("Unity Hub"));
        public static GaussianHubClient FromProfile(ServerProfile profile)
        {
            string cache = Environment.GetEnvironmentVariable("GS_HUB_CACHE") ?? Path.Combine(Application.persistentDataPath, "server-cache");
            Directory.CreateDirectory(cache);
            return new GaussianHubClient(profile, cache);
        }
    }
}
