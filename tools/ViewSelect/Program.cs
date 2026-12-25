using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using GaussianSplat.Core;

const string usage = "ViewSelect MODEL.splat --cameras cameras.json --output subset.splat [--camera-index 0] [--count 50000] [--radius 3] [--max-sigma-fraction 0.2] [--include-ids true] [--cost-penalty 0]";
if (args.Length == 0 || args is ["--help"] or ["-h"]) { Console.WriteLine(usage); return args.Length == 0 ? 2 : 0; }
try
{
    var options = new Dictionary<string, string>(StringComparer.Ordinal);
    string[] allowed = ["--cameras", "--output", "--camera-index", "--count", "--radius", "--max-sigma-fraction", "--include-ids", "--cost-penalty"];
    for (int i = 1; i < args.Length; i += 2)
    {
        if (!allowed.Contains(args[i]) || i + 1 >= args.Length || !options.TryAdd(args[i], args[i + 1]))
            throw new ArgumentException($"Unknown, missing or duplicate option: {args[i]}");
    }
    string Required(string key) => options.TryGetValue(key, out var value) ? value : throw new ArgumentException($"Required: {key}");
    int Int(string key, string fallback) => int.Parse(options.GetValueOrDefault(key, fallback), CultureInfo.InvariantCulture);
    double Double(string key, string fallback) => double.Parse(options.GetValueOrDefault(key, fallback), CultureInfo.InvariantCulture);
    string input = Path.GetFullPath(args[0]), cameraPath = Path.GetFullPath(Required("--cameras")), output = Path.GetFullPath(Required("--output"));
    if (!string.Equals(Path.GetExtension(output), ".splat", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Output must end in .splat.");
    if (File.Exists(output) || Directory.Exists(output)) throw new IOException("Output already exists; choose a new path.");
    int cameraIndex = Int("--camera-index", "0"), count = Int("--count", "50000");
    double radius = Double("--radius", "3"), fraction = Double("--max-sigma-fraction", "0.2");
    double costPenalty = Double("--cost-penalty", "0");
    bool includeIds = bool.Parse(options.GetValueOrDefault("--include-ids", "false"));
    var cameras = ReferenceCamera.Load(cameraPath);
    if (cameraIndex < 0 || cameraIndex >= cameras.Length) throw new ArgumentOutOfRangeException(nameof(cameraIndex));
    if (count < 1 || count > SplatSelectionSource.MaxRecords) throw new ArgumentOutOfRangeException(nameof(count));
    var timer = Stopwatch.StartNew();
    var source = SplatSelectionSource.Load(input);
    double loadMs = timer.Elapsed.TotalMilliseconds;
    timer.Restart();
    var result = ScreenAreaSelector.Select(source.Splats, cameras[cameraIndex], count, radius, fraction, costPenalty:costPenalty);
    double selectMs = timer.Elapsed.TotalMilliseconds;
    if (result.SourceIds.Length == 0) throw new InvalidDataException("No eligible visible splats.");
    double quadPixels = ScreenAreaSelector.EstimateQuadPixels(source.Splats, cameras[cameraIndex], result.SourceIds, radius, fraction);
    timer.Restart();
    Directory.CreateDirectory(Path.GetDirectoryName(output)!);
    string temporary = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
    try
    {
        using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write)) source.WriteSubset(stream, result.SourceIds);
        File.Move(temporary, output, overwrite: false);
    }
    finally { if (File.Exists(temporary)) File.Delete(temporary); }
    double exportMs = timer.Elapsed.TotalMilliseconds;
    // Hash little-endian source IDs, independent of the SPLAT bytes and platform.
    var idBytes = new byte[result.SourceIds.Length * sizeof(int)];
    for (int i = 0; i < result.SourceIds.Length; i++)
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(idBytes.AsSpan(i * sizeof(int)), result.SourceIds[i]);
    Console.WriteLine(JsonSerializer.Serialize(new {
        algorithm = costPenalty == 0 ? "screen-area-csharp-v1" : "screen-area-cost-experimental", cost_penalty = costPenalty, estimated_quad_pixels = quadPixels, camera_index = cameraIndex, radius, fraction,
        source_count = source.Count, requested_count = count, eligible_count = result.EligibleCount,
        selected_count = result.SourceIds.Length, load_ms = loadMs, select_ms = selectMs, export_ms = exportMs,
        id_sha256 = Convert.ToHexStringLower(SHA256.HashData(idBytes)), output,
        managed_bytes = GC.GetTotalMemory(false), source_ids = includeIds ? result.SourceIds : null
    }));
    return 0;
}
catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or FormatException or OverflowException or JsonException or KeyNotFoundException or InvalidOperationException)
{
    Console.Error.WriteLine($"ERROR: {e.Message}\n{usage}");
    return 1;
}
