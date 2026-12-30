using GaussianSplat.Core.Remote;

// The prompt goes to Hub, not directly to an LLM or image generator.
// Commands: list, generate (explicit new job), resume (existing job, no new charge).
try
{
    if (args.Length == 1 && args[0] == "list")
    {
        using var cancel = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
        using var connection = new RemoteClient(HubSamples.Profile(generation: true), HubSamples.Cache());
        var client = new HubGeneration(connection);
        var discovery=client.DiscoverAsync(cancel.Token,Console.WriteLine).GetAwaiter().GetResult();
        foreach (var s in discovery.Services) Console.WriteLine($"Service {s.Name} | {s.Id:D} | {s.Connection} | available={s.Available}");
        foreach (var g in discovery.Choices)
            Console.WriteLine($"{g.Id} | {g.Model} | {g.Kind} | {g.Format} | {g.Connection} | available={g.Available} | mock={g.Mock}");
        return 0;
    }
    bool generate = args.Length is 6 or 7 && args[0] == "generate";
    bool resume = args.Length is 3 or 4 && args[0] == "resume";
    if ((!generate && !resume) || (args.Length == (generate ? 7 : 4) && args[^1] != "--xr"))
    {
        Console.Error.WriteLine("TextTo3D list\nTextTo3D generate SERVICE_UUID MODEL NAME PROMPT ASSETS [--xr]\nTextTo3D resume JOB_UUID ASSETS [--xr]");
        return 2;
    }
    Guid id = Guid.Parse(args[1]); bool xr = args.Length == (generate ? 7 : 4);
    string assets = args[generate ? 5 : 2];
    // A conservative shared budget for all generated types, not the full Viewer's device policy.
    var quality = SampleHost.Quality(xr, 50_000);
    return SampleHost.Run("Text to 3D", assets, xr, quality, async (ct, report) =>
    {
        var profile = HubSamples.Profile(generation: true);
        using var remote = new RemoteClient(profile, HubSamples.Cache());
        report(await remote.TestConnectionAsync(ct));
        var jobs = new HubGeneration(remote);
        HubGeneration.Choice? choice = null;
        Guid jobId = id;
        if (generate)
        {
            choice = await jobs.ResolveAsync(id,args[2],ct,report);
            report(choice.Mock ? "Submitting mock generation..." : "Submitting generation...");
            string name=HubGeneration.MakeName(args[3],Environment.GetEnvironmentVariable("GS_HUB_APPEND_TIMESTAMP")!="0");
            report("Object name: "+name);
            jobId = await jobs.Submit(choice, name, args[4], ct);
        }
        // Save this ID if the application is closed or polling is interrupted.
        report($"Job ID: {jobId:D}");
        var result = await jobs.Wait(jobId, report, ct);
        if (choice is not null && (result.Kind != choice.Kind || result.Format != choice.Format))
            throw new InvalidDataException("Result does not match selected generator.");
        // No manual transfer: authenticated catalogue + verified bytes -> StereoKit.
        return await HubSamples.Download(remote, result.Kind, result.Id, quality, ct, report, result.Format);
    });
}
catch (OperationCanceledException) { return 130; }
catch (Exception e) { Console.Error.WriteLine($"TextTo3D failed: {HubGeneration.DescribeFailure(e)}"); return 1; }
