using System.Numerics;

namespace GaussianSplat.Core;

/// <summary>View-independent load-time selection shared by desktop and Unity.
/// Uses the same 128-cell LocalCoverageFine ranking and bounded alpha-area correction
/// as ViewerModelData.LoadObject. Does not require the dynamic Scene subsystem.</summary>
public static class FixedObjectLoader
{
    public const int MaxSourceRecords = SpzLoader.MaxRecords;
    public const int MaxRenderRecords = 1_048_576;

    // Source convention is RDF, as in the desktop loaders. A full load is required
    // before normalization and ranking: pre-sampling changes the spatial coverage.
    public static GaussianModel Load(string path, int budget, float size = 1,
        bool full = false, CancellationToken token = default)
    {
        if (budget < 1 || budget > MaxRenderRecords || !float.IsFinite(size) || size <= 0)
            throw new ArgumentOutOfRangeException(nameof(budget));
        token.ThrowIfCancellationRequested();
        using var stream = File.OpenRead(path);
        var source = Path.GetExtension(path).ToLowerInvariant() switch {
            ".spz" => GaussianLoader.ReadSpz(stream, MaxSourceRecords, GaussianSampling.Uniform, token, true),
            ".ply" => GaussianLoader.ReadPly(stream, MaxSourceRecords, GaussianSampling.Uniform, token, true),
            ".splat" => GaussianLoader.ReadSplat(stream, MaxSourceRecords, GaussianSampling.Uniform, token, true),
            _ => throw new NotSupportedException("Expected SPZ v4, original 3DGS PLY or SPLAT.")
        };
        return Prepare(source, budget, size, full, token);
    }

    public static GaussianModel Prepare(GaussianModel source, int budget, float size = 1,
        bool full = false, CancellationToken token = default)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (budget < 1 || budget > MaxRenderRecords || source.Splats.Length > MaxSourceRecords)
            throw new ArgumentOutOfRangeException(nameof(budget));
        token.ThrowIfCancellationRequested();
        int count = source.Splats.Length;
        if (full && count > MaxRenderRecords)
            throw new InvalidOperationException($"Full needs {count:N0} valid Gaussians; limit is {MaxRenderRecords:N0}. Choose a budget.");
        var norm = ModelNormalization.Compute(source, size);
        int[] ids = SpatialObjectSelector.Select(source.Splats, full ? count : budget,
            ObjectSelectionMode.LocalCoverageFine, true, token);
        var selected = new Gaussian[ids.Length];
        for (int i = 0; i < ids.Length; i++) {
            if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
            var g = source.Splats[ids[i]];
            selected[i] = new(norm.Point(g.Center), norm.Axis(g.AxisX), norm.Axis(g.AxisY), norm.Axis(g.AxisZ), g.Rgba);
        }
        if (ids.Length < count)
            ObjectSizeCorrection.Apply(source.Splats, ids, selected, ObjectSelectionMode.LocalCoverageFineAdaptive, token);
        token.ThrowIfCancellationRequested();
        return new GaussianModel(selected, source.SourceCount);
    }

    // Use the existing single-node GLB rendering backend for static data too.
    // The source RDF -> glTF RUB transform is a proper rotation (X, -Y, -Z).
    // The Unity shader then applies the same Z reflection used for animated GLB.
    public static GltfScene ToScene(GaussianModel model, bool sourceRdf = true)
    {
        var basis = sourceRdf ? Matrix4x4.CreateScale(1, -1, -1) : Matrix4x4.Identity;
        return new GltfScene(model, new int[model.Splats.Length],
            new[] { new GltfNode("Static Object", -1, Vector3.Zero, Quaternion.Identity, Vector3.One, basis) },
            Array.Empty<GltfClip>(), "srgb_rec709_display", 0);
    }
}
