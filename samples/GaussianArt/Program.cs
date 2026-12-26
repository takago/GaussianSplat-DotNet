using System.Globalization;
using GaussianArt.Core;
using GaussianSplat.Core;

static void Help() => Console.WriteLine("GaussianArt generate OUTPUT.glb [--sample sample1|sample2] [--spacing 0.012] [--max 20000] [--no-glow]\n" +
    "Phase 1: deterministic procedural art, standard GLB, no LLM or graphics runtime required.");
if (args.Length == 0 || args[0] is "--help" or "-h") { Help(); return 0; }
try
{
    if (args.Length < 2 || args[0] != "generate") throw new ArgumentException("Expected generate OUTPUT.glb.");
    string output = args[1]; string sample = "sample1"; float spacing = MagicCircle.DefaultSpacing; int max = MagicCircle.DefaultMaximum; bool glow = true;
    for (int i = 2; i < args.Length; i++)
    {
        string Value() => ++i < args.Length ? args[i] : throw new ArgumentException("Missing option value.");
        switch (args[i])
        {
            case "--sample": sample = Value(); break;
            case "--spacing": spacing = float.Parse(Value(), CultureInfo.InvariantCulture); break;
            case "--max": max = int.Parse(Value(), CultureInfo.InvariantCulture); break;
            case "--no-glow": glow = false; break;
            default: throw new ArgumentException($"Unknown option: {args[i]}");
        }
    }
    var art = ArtSamples.Create(sample, spacing, max, glow);
    sample = ArtSamples.Normalize(sample);
    GlbWriter.Write(art, output);
    var loaded = GltfScene.Load(output, max);
    if (loaded.Model.Splats.Length != art.GaussianCount || loaded.Clips.Length != 1) throw new InvalidDataException("GLB round-trip mismatch.");
    Console.WriteLine($"GaussianArt: {ArtSamples.Description(sample)}");
    Console.WriteLine(FormattableString.Invariant($"GaussianArt: {sample}, {loaded.Model.Splats.Length:N0} Gaussians, {loaded.Nodes.Length} nodes, {loaded.Clips[0].Duration:F1} s, {new FileInfo(output).Length:N0} bytes"));
    Console.WriteLine(Path.GetFullPath(output));
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"GaussianArt: {ex.Message}"); return 1;
}
