namespace GaussianArt.Core;

public static class ArtSamples
{
    public static string Normalize(string? sample) => (sample ?? "sample1").Trim().ToLowerInvariant() switch
    {
        "sample1" or "magic-circle" or "astral" or "astral-resonance" => "sample1",
        "sample2" or "namuamidabutsu" or "nembutsu" or "nembutsu-ring" => "sample2",
        var other => other
    };

    public static ArtScene Create(string? sample, float spacing = MagicCircle.DefaultSpacing, int maximum = MagicCircle.DefaultMaximum, bool glow = true)
        => Normalize(sample) switch
        {
            "sample1" => MagicCircle.Create(spacing, maximum, glow),
            "sample2" => NembutsuMagicCircle.Create(spacing, maximum, glow),
            var other => throw new ArgumentException($"Unknown sample: {other}. Use sample1 or sample2.")
        };

    public static string OutputName(string? sample) => Normalize(sample) switch
    {
        "sample2" => "magic-circle-namuamidabutsu.glb",
        _ => "magic-circle.glb"
    };

    public static string Description(string? sample) => Normalize(sample) switch
    {
        "sample2" => "Sample 2: \"南無阿弥陀仏\" arranged around a glowing circular ring.",
        _ => "Sample 1: Astral Resonance, the original three-layer procedural magic circle."
    };
}
