using System.Numerics;

namespace GaussianSplat.Core;

public static partial class ScreenAreaSelector
{
    private static double Dot(Vector3 a, Vector3 b) =>
        (double)a.X * b.X + (double)a.Y * b.Y + (double)a.Z * b.Z;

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

    // Single projection. Preserve original scores, even for candidates in the symmetric margin.
    // Only an originally rejected candidate can enter the bounded directional reserve.
    private static double ScoreDirectional(in Gaussian g, ReferenceCamera c, double radius, double cap, double margin, double maxExtent,
        DirectionalMargin direction,out double footprint,out double extraScore,out bool expandedTested,out bool extraProjected,double near,double far)
    {
        footprint = extraScore = 0;expandedTested=extraProjected=false;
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
        bool outside=cx+maxExtent < -mx || cx-maxExtent > c.Width+mx ||
            cy+maxExtent < -my || cy-maxExtent > c.Height+my;
        if(outside&&(cx+maxExtent < -mx-direction.Left || cx-maxExtent > c.Width+mx+direction.Right ||
            cy+maxExtent < -my-direction.Top || cy-maxExtent > c.Height+my+direction.Bottom))return 0;
        // Count covariances that baseline center rejection would have skipped.
        extraProjected=outside;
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
        double determinantRoot = Math.Sqrt(Math.Max(0, xx * yy - xy * xy));
        // Identical arithmetic and tie ranking for current candidates.
        if(!outside) {
            double ix = Math.Max(0, Math.Min(c.Width + mx, cx + ex) - Math.Max(-mx, cx - ex));
            double iy = Math.Max(0, Math.Min(c.Height + my, cy + ey) - Math.Max(-my, cy - ey));
            double overlap = ix / Math.Max(2 * ex, 1e-20) * (iy / Math.Max(2 * ey, 1e-20));
            double score=g.Rgba.W * determinantRoot * overlap;
            if(score>0&&double.IsFinite(score)) {footprint=4*radius*radius*determinantRoot;return score;}
        }
        expandedTested=true;
        double sx=Math.Max(0,Math.Min(c.Width+mx+direction.Right,cx+ex)-Math.Max(-mx-direction.Left,cx-ex));
        double sy=Math.Max(0,Math.Min(c.Height+my+direction.Bottom,cy+ey)-Math.Max(-my-direction.Top,cy-ey));
        double extended=sx/Math.Max(2*ex,1e-20)*(sy/Math.Max(2*ey,1e-20));
        extraScore=g.Rgba.W*determinantRoot*extended;
        if(extended>0)footprint=4*radius*radius*determinantRoot;
        return 0;
    }
}
