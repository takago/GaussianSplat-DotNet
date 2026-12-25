using System.Numerics;

namespace GaussianSplat.Core;

public sealed record ViewSelectionResult(int[] SourceIds, int EligibleCount);

/// <summary>Static, single-view Screen Area selection in original model coordinates.
/// IDs index the input span. No occlusion, normalization, GPU calls or mutable shared state.</summary>
public static class ScreenAreaSelector
{
    public static ViewSelectionResult Select(ReadOnlySpan<Gaussian> splats, ReferenceCamera camera,
        int count, double radius = 3, double maxSigmaFraction = .2,
        CancellationToken cancellationToken = default, ScreenAreaIndex? index = null,
        int[]? previousIds = null, double retention = 0, double margin = 0, double costPenalty = 0) =>
        SelectWithClip(splats,camera,count,radius,maxSigmaFraction,cancellationToken,index,previousIds,retention,margin,costPenalty,.2,200);

    // Dynamic models without captured intrinsics need clip distances expressed in source units.
    // Keep the existing public API and default behavior for offline and v0.1.4 callers.
    internal static ViewSelectionResult SelectWithClip(ReadOnlySpan<Gaussian> splats, ReferenceCamera camera,
        int count, double radius, double maxSigmaFraction, CancellationToken cancellationToken, ScreenAreaIndex? index,
        int[]? previousIds, double retention, double margin, double costPenalty, double near, double far)
    {
        if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));
        if (!double.IsFinite(radius) || radius < 1 || radius > 3)
            throw new ArgumentOutOfRangeException(nameof(radius));
        if (!double.IsFinite(maxSigmaFraction) || maxSigmaFraction <= 0 || maxSigmaFraction > 1)
            throw new ArgumentOutOfRangeException(nameof(maxSigmaFraction));
        if (camera.Width < 1 || camera.Height < 1 || !float.IsFinite(camera.Fx) ||
            !float.IsFinite(camera.Fy) || camera.Fx <= 0 || camera.Fy <= 0)
            throw new ArgumentException("Invalid camera intrinsics.", nameof(camera));
        if (!double.IsFinite(retention) || retention < 0 || retention > 1 ||
            !double.IsFinite(margin) || margin < 0 || margin > .5) throw new ArgumentOutOfRangeException(nameof(retention));
        if (!double.IsFinite(costPenalty) || costPenalty < 0 || costPenalty > 4)
            throw new ArgumentOutOfRangeException(nameof(costPenalty));
        if (!double.IsFinite(near) || !double.IsFinite(far) || near <= 0 || far <= near)
            throw new ArgumentException("Invalid selection clip range.");
        if (index != null && (near != .2 || far != 200))
            throw new ArgumentException("Spatial index requires the legacy clip range.");
        if (index != null && index.Count != splats.Length) throw new ArgumentException("Index/source mismatch.");
        // A dense bitset avoids hashing every eligible Gaussian on the ARM worker.
        // Unsorted, duplicate or out-of-range previous IDs retain HashSet semantics.
        int sourceCount = splats.Length;
        uint[]? previous = retention > 0 && previousIds != null ? new uint[(sourceCount + 31) / 32] : null;
        if (previous != null)
            foreach (int id in previousIds!)
                if ((uint)id < (uint)sourceCount) previous[id >> 5] |= 1u << (id & 31);
        // ReferenceCamera.Load validates and normalizes the OpenCV rotation columns.
        // Min-heap: the worst retained candidate is the lowest score, then largest ID.
        var heap = new PriorityQueue<int, (double Score, int NegativeId)>(Math.Min(count, splats.Length));
        int capacity = Math.Min(count, splats.Length), eligible = 0;
        double limit = maxSigmaFraction * Math.Min(camera.Width, camera.Height);
        double maxExtent = radius * limit + 1e-6;
        void Consider(int i, in Gaussian g)
        {
            double score = Score(g, camera, radius, limit * limit, margin, maxExtent, out double footprint, near, far);
            if (!(score > 0) || !double.IsFinite(score)) return;
            eligible++;
            // Optional diminishing return for large projected quads. Not a measured GPU cost.
            if (costPenalty > 0) score /= 1 + costPenalty * footprint / (.0005 * camera.Width * camera.Height);
            if (previous != null && (previous[i >> 5] & (1u << (i & 31))) != 0) score *= 1 + retention;
            var priority = (score, -i);
            if (heap.Count < capacity) heap.Enqueue(i, priority);
            else if (heap.TryPeek(out _, out var worst) && priority.CompareTo(worst) > 0)
                heap.DequeueEnqueue(i, priority);
        }
        if (index == null)
        {
            for (int i = 0; i < splats.Length; i++)
            {
                if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                Consider(i, splats[i]);
            }
        }
        else
        {
            int visited = 0;
            foreach (var cell in index.VisibleCells(camera, radius * limit, margin))
            foreach (int i in cell)
            {
                if ((visited++ & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                Consider(i, splats[i]);
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
        var ids = new int[heap.Count];
        // Export is sorted by original record ID, so the heap need not be drained
        // in score order (which would cost another O(K log K)).
        int at = 0;
        foreach (var item in heap.UnorderedItems) ids[at++] = item.Element;
        Array.Sort(ids); // preserve original record order, not score order
        return new(ids, eligible);
    }

    private static double Dot(Vector3 a, Vector3 b) =>
        (double)a.X * b.X + (double)a.Y * b.Y + (double)a.Z * b.Z;

    /// <summary>Sum of full projected quad areas, before clipping/alpha tests; not GPU time.
    /// Uses the selection camera, not the actual stereo eye projections.</summary>
    public static double EstimateQuadPixels(ReadOnlySpan<Gaussian> splats, ReferenceCamera camera,
        ReadOnlySpan<int> ids, double radius, double maxSigmaFraction = .2, double margin = 0)
    {
        double cap = maxSigmaFraction * Math.Min(camera.Width, camera.Height), total = 0;
        foreach (int id in ids) { Score(splats[id], camera, radius, cap * cap, margin, radius * cap + 1e-6, out double area); total += area; }
        return total;
    }

    private static double Score(in Gaussian g, ReferenceCamera c, double radius, double cap, double margin, double maxExtent, out double footprint, double near = .2, double far = 200)
    {
        footprint = 0;
        if (!(g.Rgba.W >= 1f / 255)) return 0;
        // Subtract in double precision rather than rounding the relative position to float.
        double x = (double)g.Center.X - c.Position.X, y = (double)g.Center.Y - c.Position.Y,
               z = (double)g.Center.Z - c.Position.Z;
        double depth = x * c.Forward.X + y * c.Forward.Y + z * c.Forward.Z;
        if (!(depth >= near && depth <= far)) return 0;
        double rx = (x * c.Right.X + y * c.Right.Y + z * c.Right.Z) / depth;
        double ry = (x * c.Down.X + y * c.Down.Y + z * c.Down.Z) / depth;
        double fx = c.Fx / depth, fy = c.Fy / depth;
        // All accepted ellipses have axis extents <= radius * sqrt(cap).
        // Conservative center rejection avoids projecting three axes for distant offscreen splats.
        double cx = c.Fx * rx + c.Width * .5, cy = c.Fy * ry + c.Height * .5;
        double mx = c.Width * margin, my = c.Height * margin;
        if (cx + maxExtent < -mx || cx - maxExtent > c.Width + mx ||
            cy + maxExtent < -my || cy - maxExtent > c.Height + my) return 0;
        double xx = 0, yy = 0, xy = 0;
        void Axis(Vector3 axis)
        {
            double az = Dot(axis, c.Forward);
            double u = (Dot(axis, c.Right) - rx * az) * fx;
            double v = (Dot(axis, c.Down) - ry * az) * fy;
            xx += u * u; yy += v * v; xy += u * v;
        }
        Axis(g.AxisX); Axis(g.AxisY); Axis(g.AxisZ);
        double diff = xx - yy;
        double largest = .5 * (xx + yy + Math.Sqrt(diff * diff + 4 * xy * xy));
        if (!double.IsFinite(largest) || largest > cap) return 0;
        double ex = radius * Math.Sqrt(xx), ey = radius * Math.Sqrt(yy);
        double ix = Math.Max(0, Math.Min(c.Width + mx, cx + ex) - Math.Max(-mx, cx - ex));
        double iy = Math.Max(0, Math.Min(c.Height + my, cy + ey) - Math.Max(-my, cy - ey));
        double overlap = ix / Math.Max(2 * ex, 1e-20) * (iy / Math.Max(2 * ey, 1e-20));
        double determinantRoot = Math.Sqrt(Math.Max(0, xx * yy - xy * xy));
        if (overlap > 0) footprint = 4 * radius * radius * determinantRoot;
        return g.Rgba.W * determinantRoot * overlap;
    }
}
