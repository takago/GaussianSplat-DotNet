using System.Numerics;

namespace GaussianArt.Core;

public sealed class GaussianBudget(int maximum)
{
    public int Maximum { get; } = maximum is > 0 and <= 100_000 ? maximum : throw new ArgumentOutOfRangeException(nameof(maximum));
    public int Count { get; private set; }
    internal void Reserve(int count)
    {
        if (count < 0 || count > Maximum - Count)
            throw new InvalidOperationException($"Gaussian budget {Maximum} exceeded; increase --max or use a larger --spacing.");
        Count += count;
    }
}

// Phase 1: bounded, deterministic polyline stroke conversion. Future SVG paths
// can be flattened into the same API. XZ is the design plane, +Y is its normal.
public sealed class StrokeBuilder(GaussianBudget budget, float spacing, bool glow)
{
    private readonly List<ArtGaussian> splats = [];
    private readonly float step = float.IsFinite(spacing) && spacing is >= .002f and <= .05f
        ? spacing : throw new ArgumentOutOfRangeException(nameof(spacing));
    public ArtGaussian[] Build() => splats.ToArray();

    public void Stroke(IReadOnlyList<Vector3> points, bool closed, float width, Vector3 color, float opacity = .88f)
    {
        if (points.Count < 2 || points.Count > 8192 || !float.IsFinite(width) || width is < .001f or > .1f ||
            !float.IsFinite(opacity) || opacity is < 0 or > 1 || !Finite(color) ||
            color.X < 0 || color.Y < 0 || color.Z < 0 || color.X > 1 || color.Y > 1 || color.Z > 1)
            throw new ArgumentException("Invalid stroke parameters.");
        var clean = new List<Vector3>(points.Count + 1);
        foreach (var p in points)
        {
            if (!Finite(p) || p.LengthSquared() > 100) throw new ArgumentException("Invalid stroke point.");
            if (clean.Count == 0 || Vector3.DistanceSquared(clean[^1], p) > 1e-12f) clean.Add(p);
        }
        if (closed && clean.Count > 1 && Vector3.DistanceSquared(clean[0], clean[^1]) <= 1e-12f) clean.RemoveAt(clean.Count - 1);
        if (clean.Count < (closed ? 3 : 2)) return;
        if (closed) clean.Add(clean[0]);
        var cumulative = new double[clean.Count];
        for (int i = 1; i < clean.Count; i++) cumulative[i] = cumulative[i - 1] + Vector3.Distance(clean[i - 1], clean[i]);
        double length = cumulative[^1];
        int segments = Math.Max(closed ? 3 : 1, checked((int)Math.Ceiling(length / Math.Min(step, width * 1.15f))));
        int samples = checked(segments + (closed ? 0 : 1));
        budget.Reserve(checked(samples * (glow ? 2 : 1)));
        float actualStep = (float)(length / segments);
        int edge = 1;
        for (int i = 0; i < samples; i++)
        {
            double at = length * i / segments;
            while (edge < clean.Count - 1 && cumulative[edge] < at) edge++;
            float u = (float)((at - cumulative[edge - 1]) / (cumulative[edge] - cumulative[edge - 1]));
            var center = Vector3.Lerp(clean[edge - 1], clean[edge], u);
            var tangent = Vector3.Normalize(clean[edge] - clean[edge - 1]);
            // Choose a stable frame even for near-vertical 3D strokes.
            var reference = MathF.Abs(Vector3.Dot(tangent, Vector3.UnitY)) > .98f ? Vector3.UnitZ : Vector3.UnitY;
            var normal = Vector3.Normalize(reference - tangent * Vector3.Dot(tangent, reference));
            var binormal = Vector3.Cross(tangent, normal);
            var rotation = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(
                tangent.X, tangent.Y, tangent.Z, 0, normal.X, normal.Y, normal.Z, 0,
                binormal.X, binormal.Y, binormal.Z, 0, 0, 0, 0, 1)));
            float across = width / 2.355f;
            float along = MathF.Max(actualStep * .70f, across * .8f);
            if (glow)
                splats.Add(new(center, new(along * 1.15f, across * 1.8f, across * 2.7f), rotation,
                    new Vector4(color, opacity * .13f)));
            var core = Vector3.Lerp(color, Vector3.One, .22f);
            splats.Add(new(center, new(along, across * .65f, across), rotation, new Vector4(core, opacity)));
        }
    }

    public void Circle(float radius, float width, Vector3 color, float opacity = .88f, int segments = 256)
    {
        if (!float.IsFinite(radius) || radius is <= 0 or > 3 || segments is < 8 or > 4096) throw new ArgumentOutOfRangeException(nameof(radius));
        var points = new Vector3[segments];
        for (int i = 0; i < segments; i++) points[i] = Polar(radius, MathF.Tau * i / segments);
        Stroke(points, true, width, color, opacity);
    }

    public static Vector3 Polar(float radius, float radians) => new(radius * MathF.Cos(radians), 0, radius * MathF.Sin(radians));
    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
