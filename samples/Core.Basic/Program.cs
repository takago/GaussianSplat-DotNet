using GaussianSplat.Core;
using System.Numerics;

// CPU only: no StereoKit, graphics device, or shader required.
if (args.Length is < 1 or > 2 || (args.Length == 2 && args[0] == "--demo"))
{
    Console.Error.WriteLine("Basic MODEL.spz|MODEL.ply|MODEL.splat [max-records] | --demo");
    return 2;
}
try
{
    int limit = args.Length == 2 ? int.Parse(args[1]) : 100_000;
    if (limit is < 1 or > DynamicGaussianSource.MaxRecords)
        throw new ArgumentOutOfRangeException(nameof(limit));
    var model = args[0] == "--demo" ? GaussianModel.Demo() :
        GaussianModel.Load(args[0], limit, GaussianSampling.Uniform);
    Console.WriteLine($"Source: {model.SourceCount:N0}; loaded: {model.Splats.Length:N0}");
    Vector3 lo = model.Splats[0].Center, hi = lo;
    double opacity = 0;
    foreach (var g in model.Splats)
    {
        lo = Vector3.Min(lo, g.Center); hi = Vector3.Max(hi, g.Center);
        opacity += g.Rgba.W;
    }
    Console.WriteLine($"Center bounds: {lo} .. {hi}; mean alpha: {opacity / model.Splats.Length:F4}");
    var first = model.Splats[0];
    Console.WriteLine($"First center: {first.Center}; RGBA: {first.Rgba}");
    // Covariance A*A^T: the three stored axes are columns of A.
    var (a, b, c) = (first.AxisX, first.AxisY, first.AxisZ);
    double xx = (double)a.X*a.X + (double)b.X*b.X + (double)c.X*c.X;
    double xy = (double)a.X*a.Y + (double)b.X*b.Y + (double)c.X*c.Y;
    double xz = (double)a.X*a.Z + (double)b.X*b.Z + (double)c.X*c.Z;
    double yy = (double)a.Y*a.Y + (double)b.Y*b.Y + (double)c.Y*c.Y;
    double yz = (double)a.Y*a.Z + (double)b.Y*b.Z + (double)c.Y*c.Z;
    double zz = (double)a.Z*a.Z + (double)b.Z*b.Z + (double)c.Z*c.Z;
    Console.WriteLine($"Covariance: [{xx:G6}, {xy:G6}, {xz:G6}; {xy:G6}, {yy:G6}, {yz:G6}; {xz:G6}, {yz:G6}, {zz:G6}]");
    // Make a new array: do not mutate the input or a model owned by a renderer.
    var gray = new GaussianModel(model.Splats.Select(g =>
    {
        float v = .2126f*g.Rgba.X + .7152f*g.Rgba.Y + .0722f*g.Rgba.Z;
        return g with { Rgba = new Vector4(v, v, v, g.Rgba.W) };
    }).ToArray(), model.SourceCount);
    Console.WriteLine($"Grayscale (in memory): {gray.Splats.Length:N0}; first RGBA: {gray.Splats[0].Rgba}");
    if (gray.Splats.Length != model.Splats.Length ||
        gray.Splats[0].Rgba.W != first.Rgba.W || model.Splats[0] != first)
        throw new InvalidDataException("Unexpected processing result.");
    Console.WriteLine("PASS: CPU sample");
    return 0;
}
catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
