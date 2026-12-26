using System.Globalization;
using System.Text;
using System.Text.Json;

namespace GaussianSplat.Core;

/// <summary>Bounded, metadata-only source counts for the picker, never load validation.
/// Counts precede opacity filtering, trimming and selection.</summary>
public static class ViewerModelCount
{
    private const int MaxPlyHeader = 256 * 1024;
    private const int MaxGlbJson = 8 * 1024 * 1024;
    public static int? TryRead(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".splat" => stream.Length > 0 && stream.Length % 32 == 0 && stream.Length / 32 <= int.MaxValue
                    ? (int)(stream.Length / 32) : null,
                ".spz" => SpzLoader.Inspect(stream).SourceCount,
                ".ply" => ReadPly(stream),
                ".glb" => ReadGlb(stream),
                _ => null
            };
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException
            or ArgumentException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException or JsonException or FormatException or OverflowException)
        { return null; }
    }

    private static int? ReadPly(Stream stream)
    {
        // Read only a bounded header, not ASCII vertex lines or binary records.
        int remaining = MaxPlyHeader;
        string Line()
        {
            var bytes = new List<byte>();
            while (remaining-- > 0)
            {
                int c = stream.ReadByte();
                if (c < 0) throw new EndOfStreamException();
                if (c == 10) return Encoding.ASCII.GetString(bytes.ToArray()).Trim();
                bytes.Add((byte)c);
            }
            throw new InvalidDataException("PLY metadata header too large.");
        }
        if (Line() != "ply") return null;
        int? count = null;
        bool format = false;
        while (true)
        {
            var t = Line().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (t.Length == 0) continue;
            if (t[0] == "end_header") return format && t.Length == 1 ? count : null;
            if (t[0] == "format")
            {
                if (format || t.Length != 3 || t[2] != "1.0" || t[1] is not ("ascii" or "binary_little_endian")) return null;
                format = true;
            }
            if (t[0] == "element" && t.Length >= 2 && t[1] == "vertex")
            {
                if (count.HasValue || t.Length != 3 || !int.TryParse(t[2], NumberStyles.None, CultureInfo.InvariantCulture, out int n) || n <= 0) return null;
                count = n;
            }
        }
    }

    private static int? ReadGlb(Stream stream)
    {
        using var reader = new BinaryReader(stream, Encoding.UTF8, true);
        if (stream.Length > 512L * 1024 * 1024 || stream.Length < 20 || reader.ReadUInt32() != 0x46546c67
            || reader.ReadUInt32() != 2 || reader.ReadUInt32() != stream.Length) return null;
        int bytes = reader.ReadInt32();
        if (bytes <= 0 || bytes > MaxGlbJson || bytes % 4 != 0 || reader.ReadUInt32() != 0x4e4f534a || bytes > stream.Length - stream.Position) return null;
        using var doc = JsonDocument.Parse(reader.ReadBytes(bytes));
        var root = doc.RootElement;
        if (root.GetProperty("asset").GetProperty("version").GetString() != "2.0") return null;
        var nodes = root.GetProperty("nodes");
        var scenes = root.GetProperty("scenes");
        var meshes = root.GetProperty("meshes");
        var accessors = root.GetProperty("accessors");
        if (nodes.GetArrayLength() is < 1 or > 4096) return null;
        int scene = root.TryGetProperty("scene", out var s) ? s.GetInt32() : 0;
        var visited = new HashSet<int>();
        var meshCounts = new Dictionary<int, long>();
        long MeshCount(int index)
        {
            if (meshCounts.TryGetValue(index, out long cached)) return cached;
            long sum = 0;
            foreach (var primitive in meshes[index].GetProperty("primitives").EnumerateArray())
            {
                if (!primitive.TryGetProperty("extensions", out var extensions) || !extensions.TryGetProperty("KHR_gaussian_splatting", out _)) continue;
                int accessor = primitive.GetProperty("attributes").GetProperty("POSITION").GetInt32();
                var a = accessors[accessor];
                int n = a.GetProperty("count").GetInt32();
                if (n <= 0 || a.GetProperty("type").GetString() != "VEC3") throw new InvalidDataException("Invalid Gaussian accessor.");
                sum += n;
                if (sum > int.MaxValue) throw new InvalidDataException("Gaussian count overflow.");
            }
            meshCounts[index] = sum;
            return sum;
        }
        long total = 0;
        void Visit(int index, int depth)
        {
            if (depth > 256 || (uint)index >= (uint)nodes.GetArrayLength() || !visited.Add(index)) throw new InvalidDataException("Invalid GLB hierarchy.");
            var node = nodes[index];
            if (node.TryGetProperty("mesh", out var mesh)) total += MeshCount(mesh.GetInt32());
            if (total > int.MaxValue) throw new InvalidDataException("Gaussian count overflow.");
            if (node.TryGetProperty("children", out var children))
                foreach (var child in children.EnumerateArray()) Visit(child.GetInt32(), depth + 1);
        }
        if (scenes[scene].TryGetProperty("nodes", out var roots))
            foreach (var node in roots.EnumerateArray()) Visit(node.GetInt32(), 0);
        return total > 0 ? (int)total : null;
    }
}
