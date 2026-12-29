using GaussianSplat.Core.Remote;

// Search separately, then explicitly select a UUID; never trust an arbitrary first hit.
try
{
    if (args.Length is >= 2 and <= 4 && args[0] == "list" && args[1] is "object" or "scene")
    {
        using var cancel = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
        return HubSamples.List(args[1], args.Length >= 3 ? args[2] : "", args.Length == 4 ? int.Parse(args[3]) : 0, cancel.Token).GetAwaiter().GetResult();
    }
    if (args.Length is < 4 or > 5 || args[0] != "show" || args[1] is not ("object" or "scene") ||
        (args.Length == 5 && args[4] != "--xr"))
    {
        Console.Error.WriteLine("Hub list object|scene [query] [offset]\nHub show object|scene UUID ASSETS [--xr]"); return 2;
    }
    string kind = args[1]; Guid id = Guid.Parse(args[2]); bool xr = args.Contains("--xr");
    var quality = SampleHost.Quality(xr, kind == "scene" ? 100_000 : 50_000);
    return SampleHost.Run("Hub model", args[3], xr, quality, async (ct, report) =>
    {
        using var client = new RemoteClient(HubSamples.Profile(), HubSamples.Cache());
        report(await client.TestConnectionAsync(ct));
        return await HubSamples.Download(client, kind, id, quality, ct, report);
    });
}
catch (OperationCanceledException) { return 130; }
catch (Exception e) { Console.Error.WriteLine($"Hub sample failed: {e.GetType().Name}. Check arguments, key, TLS and Hub settings."); return 1; }
