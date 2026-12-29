// GLB node animation, clip 0, looped; see SampleHost for Evaluate/SetPose.
if (args.Length < 2 || args.Length > 3 || (args.Length == 3 && args[2] != "--xr") ||
    !Path.GetExtension(args[0]).Equals(".glb", StringComparison.OrdinalIgnoreCase))
{
    Console.Error.WriteLine("Animation MODEL.glb ASSETS [--xr]"); return 2;
}
bool xr = args.Contains("--xr");
var quality = SampleHost.Quality(xr);
return SampleHost.Run("Gaussian Animation", args[1], xr, quality, (ct, report) =>
{
    var model = SampleHost.Load(args[0], false, quality, ct);
    if (model.Data.Scene?.Clips.Length is not > 0) throw new InvalidDataException("GLB has no animation clips.");
    return Task.FromResult(model);
});
