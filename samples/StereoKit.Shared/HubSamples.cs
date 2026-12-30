using GaussianSplat.Core;
using GaussianSplat.Core.Remote;

internal static class HubSamples
{
    // Keys are supplied at runtime. No API key is stored in source, arguments,
    // generated packages, or sample settings files.
    internal static ServerProfile Profile(bool generation = false)
    {
        string url = Environment.GetEnvironmentVariable("GS_HUB_URL")
            ?? throw new InvalidOperationException("Set GS_HUB_URL.");
        string pemPath = Environment.GetEnvironmentVariable("GS_HUB_PUBLIC_KEY")
            ?? throw new InvalidOperationException("Set GS_HUB_PUBLIC_KEY to an independently trusted PEM file.");
        string key = Environment.GetEnvironmentVariable("GS_API_KEY") ?? "";
        if (generation && key.Length == 0) throw new InvalidOperationException("Set GS_API_KEY privately for generation.");
        var uri = new Uri(url, UriKind.Absolute);
        bool loopback = uri.IsLoopback && Environment.GetEnvironmentVariable("GS_HUB_ALLOW_LOOPBACK_HTTP") == "1";
        if (uri.Scheme != "https" && !(uri.Scheme == "http" && loopback))
            throw new InvalidOperationException("Use HTTPS (or explicitly enabled loopback HTTP over a trusted SSH tunnel).");
        if (new FileInfo(pemPath).Length > 4096) throw new InvalidDataException("Public key PEM too large.");
        var profile = new ServerProfile { Name = "Hub sample", Url = url, ApiKey = key,
            VerifyTls = Environment.GetEnvironmentVariable("GS_HUB_VERIFY_TLS") != "0", AllowInsecureHttp = loopback, Signature = SignaturePolicy.Required,
            PublicKeyPem = File.ReadAllText(pemPath) };
        _ = profile.BaseUri(); // validate URL and P-256 public key
        if (!profile.VerifyTls)
            Console.Error.WriteLine("WARNING: TLS certificate verification OFF (development only). API keys and uploads may be intercepted. Model signatures remain required.");
        return profile;
    }

    internal static string Cache()
    {
        string path = Environment.GetEnvironmentVariable("GS_HUB_CACHE") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "gaussiansplat-samples");
        if (!OperatingSystem.IsWindows()) Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        else Directory.CreateDirectory(path);
        return path;
    }

    internal static async Task<Prepared> Download(RemoteClient client, string kind, Guid id,
        DynamicQuality quality, CancellationToken ct, Action<string> report, string? format = null)
    {
        var manifest = await client.DetailAsync(kind, id, ct);
        if (format is not null && manifest.Format != format) throw new InvalidDataException("Job result format differs from manifest.");
        report($"Verified manifest: {manifest.Format}, {manifest.GaussianCount:N0} Gaussians");
        // DownloadAsync rechecks manifest identity, signature and every asset hash;
        // cached content is rehashed too. No filenames are trusted from display names.
        var file = await client.DownloadAsync(manifest, ct: ct);
        report(file.Cached ? "Verified cache; loading..." : "Verified download; loading...");
        string? sidecar = file.Manifest.Assets.Any(a => a.Role == "camera")
            ? Path.Combine(Path.GetDirectoryName(file.Path)!, "model.cameras.json") : null;
        var model = SampleHost.Load(file.Path, kind == "scene", quality, ct, sidecar);
        if (model.Data.SourceCount != file.Manifest.GaussianCount)
            throw new InvalidDataException("Decoded model count differs from manifest.");
        return model;
    }

    internal static async Task<int> List(string kind, string query, int offset, CancellationToken ct)
    {
        using var client = new RemoteClient(Profile(), Cache());
        Console.WriteLine(await client.TestConnectionAsync(ct));
        var page = await client.ListAsync(kind, query, offset, ct);
        foreach (var m in page.Items) Console.WriteLine($"{m.Id} | {m.Format} | {m.GaussianCount:N0} | {m.Trust} | {m.Name}");
        Console.WriteLine($"Total={page.Total}, offset={page.Offset}, rejected={page.Rejected}; page size={RemoteClient.PageSize}");
        return page.Rejected == 0 ? 0 : 1;
    }
}
