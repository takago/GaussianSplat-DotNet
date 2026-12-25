using System.Numerics;
using System.Text.Json;
using GaussianSplat.Core;

namespace GaussianArt.Core;

// Restricted, self-contained glTF 2.0 writer matching the repository's GLB
// fixtures: uncompressed KHR_gaussian_splatting, SH0, POINTS and node TRS.
public static class GlbWriter
{
    private const string Ext = "KHR_gaussian_splatting";
    private const float Sh0 = .2820947917738781f;

    public static void Write(ArtScene scene, string path)
    {
        if (!Path.GetExtension(path).Equals(".glb", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Output must have a .glb extension.");
        if (scene.Nodes.Length is < 1 or > 128 || scene.GaussianCount is < 1 or > 100_000)
            throw new InvalidDataException("Invalid scene size.");
        using var bin = new MemoryStream();
        using var data = new BinaryWriter(bin);
        var views = new List<object>(); var accessors = new List<object>();
        var meshes = new List<object>(); var nodes = new List<Dictionary<string, object>>();
        var roots = new List<int>();

        int Accessor(int count, int components, Func<int, Vector4> get, int? target = null, bool bounds = false)
        {
            if (count <= 0) throw new InvalidDataException("Empty accessor.");
            int offset = checked((int)bin.Position);
            var min = Enumerable.Repeat(float.PositiveInfinity, components).ToArray();
            var max = Enumerable.Repeat(float.NegativeInfinity, components).ToArray();
            for (int i = 0; i < count; i++)
            {
                var v = get(i);
                for (int j = 0; j < components; j++)
                {
                    float x = j switch { 0 => v.X, 1 => v.Y, 2 => v.Z, _ => v.W };
                    if (!float.IsFinite(x)) throw new InvalidDataException("Non-finite accessor.");
                    data.Write(x);
                    if (bounds) { min[j] = Math.Min(min[j], x); max[j] = Math.Max(max[j], x); }
                }
            }
            var view = new Dictionary<string, object> { ["buffer"] = 0, ["byteOffset"] = offset, ["byteLength"] = checked((int)bin.Position - offset) };
            if (target.HasValue) view["target"] = target.Value;
            int viewId = views.Count; views.Add(view);
            var acc = new Dictionary<string, object> { ["bufferView"] = viewId, ["componentType"] = 5126, ["count"] = count,
                ["type"] = components switch { 1 => "SCALAR", 3 => "VEC3", 4 => "VEC4", _ => throw new ArgumentOutOfRangeException(nameof(components)) } };
            if (bounds) { acc["min"] = min; acc["max"] = max; }
            int id = accessors.Count; accessors.Add(acc); return id;
        }
        static float[] V3(Vector3 v) => [v.X, v.Y, v.Z];
        static float[] Q4(Quaternion q) => [q.X, q.Y, q.Z, q.W];
        static bool Unit(Quaternion q) => float.IsFinite(q.LengthSquared()) && MathF.Abs(q.LengthSquared() - 1) < 1e-4f;
        static bool ValidScale(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z) && v.X > 0 && v.Y > 0 && v.Z > 0;
        static bool ValidColor(Vector4 c) => float.IsFinite(c.X) && float.IsFinite(c.Y) && float.IsFinite(c.Z) && float.IsFinite(c.W) && c == Vector4.Clamp(c, Vector4.Zero, Vector4.One);
        for (int i = 0; i < scene.Nodes.Length; i++)
        {
            var n = scene.Nodes[i];
            if (n.Parent < -1 || n.Parent >= i || !Unit(n.Rotation) || !ValidScale(n.Scale)) throw new InvalidDataException("Invalid node transform or hierarchy.");
            var node = new Dictionary<string, object> { ["name"] = n.Name, ["translation"] = V3(n.Translation), ["rotation"] = Q4(n.Rotation), ["scale"] = V3(n.Scale) };
            var gs = n.Gaussians;
            if (gs.Length > 0)
            {
                foreach (var g in gs) if (!Unit(g.Rotation) || !ValidScale(g.Sigma) || !ValidColor(g.Color)) throw new InvalidDataException("Invalid Gaussian.");
                var attrs = new Dictionary<string, int> {
                    ["POSITION"] = Accessor(gs.Length, 3, j => new(gs[j].Center, 0), 34962, true),
                    [Ext + ":ROTATION"] = Accessor(gs.Length, 4, j => { var q = gs[j].Rotation; return new(q.X, q.Y, q.Z, q.W); }, 34962),
                    [Ext + ":SCALE"] = Accessor(gs.Length, 3, j => new(gs[j].Sigma, 0), 34962),
                    [Ext + ":OPACITY"] = Accessor(gs.Length, 1, j => new(gs[j].Color.W, 0, 0, 0), 34962),
                    [Ext + ":SH_DEGREE_0_COEF_0"] = Accessor(gs.Length, 3, j => (gs[j].Color - new Vector4(.5f)) / Sh0, 34962),
                    ["COLOR_0"] = Accessor(gs.Length, 4, j => gs[j].Color, 34962)
                };
                var primitive = new { attributes = attrs, mode = 0, extensions = new Dictionary<string, object> {
                    [Ext] = new { kernel = "ellipse", colorSpace = "lin_rec709_display", projection = "perspective", sortingMethod = "cameraDistance" } } };
                node["mesh"] = meshes.Count; meshes.Add(new { name = n.Name, primitives = new[] { primitive } });
            }
            nodes.Add(node);
            if (n.Parent < 0) roots.Add(i);
            else
            {
                if (!nodes[n.Parent].TryGetValue("children", out var children)) nodes[n.Parent]["children"] = children = new List<int>();
                ((List<int>)children).Add(i);
            }
        }
        var samplers = new List<object>(); var channels = new List<object>();
        var used = new HashSet<(int, string)>();
        foreach (var t in scene.Clip.Tracks)
        {
            if (t.Node < 0 || t.Node >= nodes.Count || !used.Add((t.Node, t.Path)) || t.Path is not ("translation" or "rotation" or "scale") ||
                t.Interpolation != "LINEAR" || t.Times.Length is < 2 or > 4096 || t.Values.Length != t.Times.Length)
                throw new InvalidDataException("Invalid animation track.");
            for (int i = 0; i < t.Times.Length; i++)
            {
                if (t.Times[i] < 0 || (i > 0 && t.Times[i] <= t.Times[i - 1])) throw new InvalidDataException("Non-increasing animation time.");
                var v = t.Values[i];
                if (t.Path == "rotation" && !Unit(new(v.X, v.Y, v.Z, v.W))) throw new InvalidDataException("Invalid rotation key.");
                if (t.Path == "scale" && !ValidScale(new(v.X, v.Y, v.Z))) throw new InvalidDataException("Invalid scale key.");
            }
            int input = Accessor(t.Times.Length, 1, i => new(t.Times[i], 0, 0, 0), bounds: true);
            int output = Accessor(t.Values.Length, t.Path == "rotation" ? 4 : 3, i => t.Values[i]);
            channels.Add(new { sampler = samplers.Count, target = new { node = t.Node, path = t.Path } });
            samplers.Add(new { input, output, interpolation = t.Interpolation });
        }
        var root = new Dictionary<string, object> {
            ["asset"] = new { version = "2.0", generator = "GaussianArt Phase 1" }, ["extensionsUsed"] = new[] { Ext },
            ["scene"] = 0, ["scenes"] = new[] { new { nodes = roots } }, ["nodes"] = nodes,
            ["meshes"] = meshes, ["accessors"] = accessors, ["bufferViews"] = views,
            ["buffers"] = new[] { new { byteLength = checked((int)bin.Length) } }
        };
        if (channels.Count > 0) root["animations"] = new[] { new { name = scene.Clip.Name, samplers, channels } };
        var json = JsonSerializer.SerializeToUtf8Bytes(root);
        int jp = (4 - json.Length % 4) % 4, bp = (4 - (int)bin.Length % 4) % 4;
        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        string temporary = full + "." + Guid.NewGuid().ToString("N") + ".tmp.glb";
        try
        {
            using (var writer = new BinaryWriter(File.Open(temporary, FileMode.CreateNew)))
            {
                writer.Write(0x46546c67u); writer.Write(2u); writer.Write(checked((uint)(28 + json.Length + jp + bin.Length + bp)));
                writer.Write(json.Length + jp); writer.Write(0x4e4f534au); writer.Write(json);
                for (int i = 0; i < jp; i++) writer.Write((byte)0x20);
                writer.Write(checked((int)bin.Length + bp)); writer.Write(0x004e4942u);
                bin.Position = 0; bin.CopyTo(writer.BaseStream);
                for (int i = 0; i < bp; i++) writer.Write((byte)0);
            }
            var checkedScene = GltfScene.Load(temporary, scene.GaussianCount);
            if (checkedScene.Model.Splats.Length != scene.GaussianCount || checkedScene.Clips.Length != (channels.Count > 0 ? 1 : 0))
                throw new InvalidDataException("GLB round-trip mismatch before replacement.");
            File.Move(temporary, full, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
