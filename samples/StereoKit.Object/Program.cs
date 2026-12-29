// Fixed, adaptive Object selection; use one/two-hand pinch to move/rotate/scale.
if (args.Length < 2 || args.Length > 3 || (args.Length == 3 && args[2] != "--xr"))
{
    Console.Error.WriteLine("Object MODEL.spz|MODEL.ply|MODEL.splat ASSETS [--xr]"); return 2;
}
bool xr = args.Contains("--xr");
var quality = SampleHost.Quality(xr);
return SampleHost.Run("Gaussian Object", args[1], xr, quality,
    (ct, report) => Task.FromResult(SampleHost.Load(args[0], false, quality, ct)));
