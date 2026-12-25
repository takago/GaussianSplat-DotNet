using System.Numerics;
using System.Text.Json;
using GaussianArt.Core;
using GaussianSplat.Core;

static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
static bool Close(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < 2e-5f;
static void Compare(GaussianModel a, GaussianModel b)
{
    Check(a.Splats.Length == b.Splats.Length, "snapshot count");
    for (int i = 0; i < a.Splats.Length; i++)
    {
        var x = a.Splats[i]; var y = b.Splats[i];
        Check(Close(x.Center, y.Center) && Close(x.AxisX, y.AxisX) && Close(x.AxisY, y.AxisY) && Close(x.AxisZ, y.AxisZ)
            && Vector4.Distance(x.Rgba, y.Rgba) < 2e-5f, $"round trip Gaussian {i}");
    }
}
var stroke = new StrokeBuilder(new GaussianBudget(100), .01f, false);
stroke.Stroke([Vector3.Zero, Vector3.Zero, new Vector3(.1f, 0, 0)], false, .01f, Vector3.One);
var line = stroke.Build();
Check(line.Length >= 10 && Close(line[0].Center, Vector3.Zero) && Close(line[^1].Center, new(.1f,0,0)), "line endpoints");
Check(line.All(g => Vector3.Dot(Vector3.Transform(Vector3.UnitX, g.Rotation), Vector3.UnitX) > .999f && g.Sigma.X > g.Sigma.Z), "tangent anisotropy");
var ring = new StrokeBuilder(new GaussianBudget(1000), .01f, false);
ring.Circle(.2f, .01f, Vector3.One);
var r = ring.Build(); Check(Vector3.Distance(r[0].Center, r[^1].Center) > .001f, "closed seam not duplicated");
var vertical = new StrokeBuilder(new GaussianBudget(100), .01f, false);
vertical.Stroke([Vector3.Zero, new Vector3(0, .1f, 0)], false, .01f, Vector3.One);
Check(vertical.Build().All(g => Vector3.Dot(Vector3.Transform(Vector3.UnitX, g.Rotation), Vector3.UnitY) > .999f), "vertical stroke frame");
var art = MagicCircle.Create(); var flat = MagicCircle.Create(glow: false);
Check(art.Nodes.Length == 4 && art.Nodes.Skip(1).All(n => n.Parent == 0 && n.Gaussians.Length > 0), "layer hierarchy");
Check(art.GaussianCount is >= 5000 and <= MagicCircle.DefaultMaximum && art.GaussianCount == flat.GaussianCount * 2, "bounded glow count");
bool rejected = false; try { _ = MagicCircle.Create(maximum: 100); } catch (InvalidOperationException) { rejected = true; }
Check(rejected, "budget rejection");
var dir = Path.Combine(Path.GetTempPath(), "gaussianart-test-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(dir);
try
{
    string path = Path.Combine(dir, "art.glb"), again = Path.Combine(dir, "again.glb");
    GlbWriter.Write(art, path); GlbWriter.Write(MagicCircle.Create(), again);
    Check(File.ReadAllBytes(path).SequenceEqual(File.ReadAllBytes(again)), "deterministic GLB bytes");
    using (var reader = new BinaryReader(File.OpenRead(path)))
    {
        Check(reader.ReadUInt32() == 0x46546c67 && reader.ReadUInt32() == 2 && reader.ReadUInt32() == reader.BaseStream.Length, "GLB header");
        int len = reader.ReadInt32(); Check(len % 4 == 0 && reader.ReadUInt32() == 0x4e4f534a, "JSON chunk");
        using var json = JsonDocument.Parse(reader.ReadBytes(len)); var root = json.RootElement;
        Check(root.GetProperty("extensionsUsed")[0].GetString() == "KHR_gaussian_splatting", "standard extension");
        int blen = reader.ReadInt32(); Check(blen % 4 == 0 && reader.ReadUInt32() == 0x004e4942 && reader.BaseStream.Position + blen == reader.BaseStream.Length, "BIN chunk");
        foreach (var view in root.GetProperty("bufferViews").EnumerateArray())
        {
            int offset = view.GetProperty("byteOffset").GetInt32(), size = view.GetProperty("byteLength").GetInt32();
            Check(offset >= 0 && offset % 4 == 0 && size > 0 && offset + size <= blen, "buffer view bounds");
        }
    }
    var imported = GltfScene.Load(path, MagicCircle.DefaultMaximum);
    var direct = art.ToGltfScene();
    Check(imported.NodeIds.SequenceEqual(direct.NodeIds) && imported.Clips.Length == 1 && imported.Clips[0].Duration == 12 && imported.Clips[0].Tracks.Length == 6, "scene and tracks");
    var p = imported.CreatePlayer(); var q = direct.CreatePlayer();
    foreach (double time in new[] { 0, .35, 1.5, 3, 5.75, 11.9, 12.0 })
    { p.Evaluate(0, time, false); q.Evaluate(0, time, false); Compare(p.Snapshot(), q.Snapshot()); }
    p.Evaluate(0, 0, false); var start = p.Snapshot(); p.Evaluate(0, 12, false); Compare(start, p.Snapshot());
    p.Evaluate(0, 1.5, false);
    var x = Vector3.TransformNormal(Vector3.UnitX, p.Palette[1]); var y = Vector3.TransformNormal(Vector3.UnitX, p.Palette[2]);
    Check(x.Z < -.5f && y.Z > .9f, "opposite rotation directions");
    p.Evaluate(0, 1, false); Check(p.Palette[3].Translation.Y > .4f && Vector3.TransformNormal(Vector3.UnitX, p.Palette[3]).Length() > 1.1f, "bob and pulse");
    p.Evaluate(0, 12, true); Compare(start, p.Snapshot());
    Console.WriteLine($"GaussianArtSmoke PASS: {art.GaussianCount} Gaussians, {art.Nodes.Length} nodes, {new FileInfo(path).Length} bytes");
}
finally { Directory.Delete(dir, recursive: true); }
