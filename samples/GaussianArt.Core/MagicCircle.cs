using System.Numerics;
using GaussianSplat.Core;

namespace GaussianArt.Core;

public static class MagicCircle
{
    public const float Duration = 12;
    public const float DefaultSpacing = .012f;
    public const int DefaultMaximum = 20_000;

    public static ArtScene Create(float spacing = DefaultSpacing, int maximum = DefaultMaximum, bool glow = true)
    {
        var budget = new GaussianBudget(maximum);
        var nodes = new List<ArtNode> { new("Root", -1, Vector3.Zero, Quaternion.Identity, Vector3.One, []) };
        var tracks = new List<GltfTrack>();
        var cyan = new Vector3(.05f, .65f, 1f);
        var violet = new Vector3(.42f, .20f, 1f);
        var gold = new Vector3(1f, .61f, .13f);
        StrokeBuilder Layer() => new(budget, spacing, glow);
        int Add(string name, StrokeBuilder builder, float y)
        {
            int id = nodes.Count;
            nodes.Add(new(name, 0, new(0, y, 0), Quaternion.Identity, Vector3.One, builder.Build()));
            return id;
        }

        var outer = Layer();
        outer.Circle(1f, .014f, cyan);
        outer.Circle(.94f, .010f, cyan, .65f);
        outer.Circle(.78f, .012f, cyan);
        for (int i = 0; i < 24; i++)
        {
            float a = i * MathF.Tau / 24;
            Vector3 P(float r, float offset = 0) => StrokeBuilder.Polar(r, a + offset);
            // Original geometric glyphs, not a font or a loaded template.
            outer.Stroke([P(.80f), P(.87f, -.025f), P(.925f), P(.87f, .025f)], true, .010f, cyan);
            if (i % 2 == 0) outer.Stroke([P(.815f, -.045f), P(.815f, .045f)], false, .009f, gold);
        }
        var hex = Enumerable.Range(0, 6).Select(i => StrokeBuilder.Polar(.76f, i * MathF.Tau / 6)).ToArray();
        outer.Stroke([hex[0], hex[2], hex[4]], true, .010f, cyan, .68f);
        outer.Stroke([hex[1], hex[3], hex[5]], true, .010f, cyan, .68f);
        int outerId = Add("Outer sigils", outer, 0);
        tracks.Add(Spin(outerId, 1));

        var middle = Layer();
        middle.Circle(.64f, .014f, violet);
        middle.Circle(.59f, .009f, violet, .7f);
        for (int i = 0; i < 8; i++)
        {
            float a = i * MathF.Tau / 8;
            // Smooth petal generated analytically, then arc-length resampled.
            var points = Enumerable.Range(0, 65).Select(j => {
                float t = j * MathF.Tau / 64;
                return StrokeBuilder.Polar(.39f + .17f * MathF.Cos(t), a + .16f * MathF.Sin(t));
            }).ToArray();
            middle.Stroke(points, true, .013f, violet);
            middle.Stroke([StrokeBuilder.Polar(.30f, a), StrokeBuilder.Polar(.57f, a)], false, .008f, gold, .60f);
        }
        int middleId = Add("Counter-rotating petals", middle, .19f);
        tracks.Add(Spin(middleId, -2));
        tracks.Add(Oscillate(middleId, "translation", 2, t => new(0, .19f + .035f * MathF.Sin(t), 0, 0)));

        var center = Layer();
        center.Circle(.25f, .013f, gold);
        center.Circle(.19f, .010f, gold, .72f);
        center.Circle(.075f, .012f, gold);
        var star = Enumerable.Range(0, 8).Select(i => StrokeBuilder.Polar(i % 2 == 0 ? .23f : .085f, i * MathF.Tau / 8)).ToArray();
        center.Stroke(star, true, .015f, gold);
        // A genuinely 3D ornament: two vertical great-circle strokes.
        foreach (float angle in new[] { 0f, MathF.PI / 2 })
        {
            var points = Enumerable.Range(0, 128).Select(i => {
                float t = i * MathF.Tau / 128;
                return new Vector3(.12f * MathF.Cos(t) * MathF.Cos(angle), .12f * MathF.Sin(t), .12f * MathF.Cos(t) * MathF.Sin(angle));
            }).ToArray();
            center.Stroke(points, true, .009f, cyan, .70f);
        }
        int centerId = Add("Astral core", center, .38f);
        tracks.Add(Spin(centerId, 2));
        tracks.Add(Oscillate(centerId, "translation", 3, t => new(0, .38f + .045f * MathF.Sin(t), 0, 0)));
        tracks.Add(Oscillate(centerId, "scale", 3, t => { float s = 1 + .13f * MathF.Sin(t); return new(s, s, s, 0); }));
        return new(nodes.ToArray(), new("Astral resonance", tracks.ToArray()));
    }

    private static GltfTrack Spin(int node, int turns)
    {
        int segments = Math.Abs(turns) * 8; // <=45 degree steps prevent shortest-arc reversal.
        var times = new float[segments + 1]; var values = new Vector4[times.Length];
        for (int i = 0; i <= segments; i++)
        {
            times[i] = Duration * i / segments;
            var q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Tau * turns * i / segments);
            values[i] = new(q.X, q.Y, q.Z, q.W);
        }
        return new(node, "rotation", "LINEAR", times, values);
    }

    private static GltfTrack Oscillate(int node, string path, int cycles, Func<float, Vector4> sample)
    {
        int segments = 16 * cycles;
        var times = new float[segments + 1]; var values = new Vector4[times.Length];
        for (int i = 0; i <= segments; i++)
        {
            times[i] = Duration * i / segments;
            values[i] = sample(i == segments ? 0 : MathF.Tau * cycles * i / segments);
        }
        return new(node, path, "LINEAR", times, values);
    }
}
