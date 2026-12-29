// AdaptiveRoundedRect and prediction, with a matching capture-camera sidecar.
if (args.Length < 3 || args.Length > 4 || (args.Length == 4 && args[3] != "--xr"))
{
    Console.Error.WriteLine("Scene MODEL.spz|MODEL.ply|MODEL.splat CAMERAS.json ASSETS [--xr]"); return 2;
}
bool xr = args.Contains("--xr");
var quality = SampleHost.Quality(xr, 100_000);
return SampleHost.Run("Gaussian Scene", args[2], xr, quality,
    (ct, report) => Task.FromResult(SampleHost.Load(args[0], true, quality, ct, args[1])));
