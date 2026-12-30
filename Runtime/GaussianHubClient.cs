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
        public HubObjects Objects { get; }
        public HubGeneration Jobs => Objects.Jobs;
        public GaussianHubClient(ServerProfile profile, string cacheDirectory)
        {
            if (profile.Signature != SignaturePolicy.Required)
                throw new ArgumentException("Require a pinned signing key and verified signatures.");
            if (!profile.VerifyTls)
                Debug.LogWarning("GaussianSplat Hub: TLS certificate verification OFF (development only). API keys and uploads may be intercepted. Model signatures remain required.");
            remote = new RemoteClient(profile, cacheDirectory);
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
            return await DisplayAsync(file, shader, parent, ct, quality);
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
        public static async Task<GaussianSplatPlayer> DisplayAsync(RemoteDownload file, Shader shader, Transform parent = null,
            CancellationToken ct = default, GaussianObjectQuality quality = GaussianObjectQuality.Balanced)
        {
            if (file.Manifest.Kind != "object" || file.Manifest.Trust != "Verified") throw new InvalidDataException("Expected verified Hub Object.");
            var model = await GaussianSplatPlayer.CreateAsync(file.Path, shader, parent, ct, quality, expectedSourceCount: file.Manifest.GaussianCount);
            model.loadOnEnable = false;
            return model;
        }
        // Desktop developer convenience. Secrets come from process environment, not Unity serialization.
        public static GaussianHubClient FromEnvironment()
        {
            string url = Environment.GetEnvironmentVariable("GS_HUB_URL") ?? throw new InvalidOperationException("Set GS_HUB_URL.");
            string pem = Environment.GetEnvironmentVariable("GS_HUB_PUBLIC_KEY") ?? throw new InvalidOperationException("Set GS_HUB_PUBLIC_KEY (trusted PEM path).");
            var uri = new Uri(url, UriKind.Absolute);
            bool loopback = uri.IsLoopback && Environment.GetEnvironmentVariable("GS_HUB_ALLOW_LOOPBACK_HTTP") == "1";
            if (uri.Scheme != "https" && !(uri.Scheme == "http" && loopback)) throw new InvalidOperationException("Use HTTPS or explicit loopback tunnel HTTP.");
            if (new FileInfo(pem).Length > 4096) throw new InvalidDataException("Public key too large.");
            var profile = new ServerProfile { Name = "Unity Hub", Url = url, ApiKey = Environment.GetEnvironmentVariable("GS_API_KEY") ?? "",
                VerifyTls = Environment.GetEnvironmentVariable("GS_HUB_VERIFY_TLS") != "0", AllowInsecureHttp = loopback, Signature = SignaturePolicy.Required, PublicKeyPem = File.ReadAllText(pem) };
            string cache = Environment.GetEnvironmentVariable("GS_HUB_CACHE") ?? Path.Combine(Application.persistentDataPath, "server-cache");
            Directory.CreateDirectory(cache);
            return new GaussianHubClient(profile, cache);
        }
    }
}
