using System.Diagnostics;
using System.Numerics;
using GaussianSplat.Core;

static void Check(bool pass, string message) { if (!pass) throw new Exception(message); }
static void Close(float a, float b, string message)
{
    // Mixed tolerance for near-zero covariance, positions, and scale-dependent variance.
    if (!float.IsFinite(a) || !float.IsFinite(b) || MathF.Abs(a - b) > 2e-6f + 3e-5f * MathF.Max(MathF.Abs(a), MathF.Abs(b)))
        throw new Exception($"{message}: got {a:R}, expected {b:R}");
}
static float[] Values(Gaussian g)
{
    var x = g.AxisX; var y = g.AxisY; var z = g.AxisZ;
    return [g.Center.X,g.Center.Y,g.Center.Z,
        x.X*x.X+y.X*y.X+z.X*z.X,x.X*x.Y+y.X*y.Y+z.X*z.Y,x.X*x.Z+y.X*y.Z+z.X*z.Z,
        x.Y*x.Y+y.Y*y.Y+z.Y*z.Y,x.Y*x.Z+y.Y*y.Z+z.Y*z.Z,x.Z*x.Z+y.Z*y.Z+z.Z*z.Z,
        g.Rgba.X,g.Rgba.Y,g.Rgba.Z,g.Rgba.W];
}
static void Compare(string spz, string expected)
{
    using var s = File.OpenRead(spz);
    var info = SpzLoader.Inspect(s);
    Check(s.Position == 0,"Inspect moved stream");
    var watch = Stopwatch.StartNew();
    var model = GaussianLoader.ReadSpz(s, SpzLoader.MaxRecords, requireFull:true);
    watch.Stop();
    Check(s.Position == s.Length,"Read did not consume file");
    using var r = new BinaryReader(File.OpenRead(expected));
    int n = r.ReadInt32(), kept = r.ReadInt32();
    Check(info.SourceCount == n && model.SourceCount == n && model.Splats.Length == kept,"Source/retained count mismatch");
    for (int i = 0; i < kept; ++i)
    {
        var values = Values(model.Splats[i]);
        for (int j = 0; j < values.Length; ++j) Close(values[j],r.ReadSingle(),$"{Path.GetFileName(spz)} record {i} field {j}");
    }
    Check(r.BaseStream.Position == r.BaseStream.Length,"Trailing oracle bytes");
    Console.WriteLine($"PASS {Path.GetFileName(spz)} N={n} kept={kept} SH={info.ShDegree} aa={info.Antialiased} file_bytes={s.Length} decode_ms={watch.Elapsed.TotalMilliseconds:F2} process_peak_bytes={Process.GetCurrentProcess().PeakWorkingSet64}");
}
static void Reject(Action action, string name)
{
    try { action(); }
    catch (Exception e) when (e is InvalidDataException or NotSupportedException or EndOfStreamException)
    { Console.WriteLine($"PASS reject {name}: {e.Message}"); return; }
    throw new Exception($"Accepted invalid SPZ: {name}");
}
if (args.Length == 3 && args[0] == "--compare") { Compare(args[1],args[2]); return; }
if (args.Length != 1) throw new ArgumentException("Usage: SpzSmoke FIXTURE_DIR or --compare FILE.spz expected.bin");
string dir = args[0];
for (int degree=0;degree<=4;degree++) Compare(Path.Combine(dir,$"sh{degree}.spz"),Path.Combine(dir,"expected.bin"));
foreach (string path in Directory.GetFiles(dir,"bad-*.spz").Order())
    Reject(() => { using var s = File.OpenRead(path); _ = SpzLoader.Read(s); },Path.GetFileName(path));
string valid = Path.Combine(dir,"sh0.spz");
using (var s=File.OpenRead(valid))
{
    var rdf = SpzLoader.Read(s, 10); s.Position=0;
    var rub = SpzLoader.Read(s, 10, coordinates:SpzCoordinates.Rub);
    for (int i=0;i<rdf.Splats.Length;i++)
    {
        var a=Values(rdf.Splats[i]);var b=Values(rub.Splats[i]);
        for(int j=0;j<a.Length;j++) Close(a[j], b[j]*(j is 1 or 2 or 4 or 5 ? -1 : 1),"RUB/RDF");
    }
    foreach (var sampling in Enum.GetValues<GaussianSampling>())
    {
        s.Position=0;var subset=SpzLoader.Read(s,2,sampling);
        Check(subset.SourceCount==5 && subset.Splats.Length is >0 and <=2,"Sampling failed");
        s.Position=0;var again=SpzLoader.Read(s,2,sampling);
        Check(subset.Splats.SequenceEqual(again.Splats),"Sampling not deterministic");
    }
    s.Position=0;Reject(()=>SpzLoader.Read(s,2,requireFull:true),"requireFull");
    s.Position=0;using var cts=new CancellationTokenSource();cts.Cancel();
    try { _=SpzLoader.Read(s,cancellationToken:cts.Token); throw new Exception("Cancellation ignored"); }
    catch(OperationCanceledException) { Console.WriteLine("PASS cancellation"); }
}
using (var s=new MemoryStream())
{
    s.Write(new byte[17]);s.Write(File.ReadAllBytes(valid));s.Position=17;
    Check(SpzLoader.Inspect(s).SourceCount==5 && s.Position==17,"Relative stream inspect");
    Check(SpzLoader.Read(s).Splats.Length==4,"Relative stream read");
}
Console.WriteLine("PASS SPZ smoke suite");
