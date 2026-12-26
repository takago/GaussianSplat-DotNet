using System.Numerics;

namespace GaussianSplat.Core;

public static partial class ScreenAreaSelector
{
    // One immutable object per camera, not per Gaussian. The deliberately widened
    // bounds are a rejection-only test. All survivors use the original arithmetic.
    private sealed class FastBounds {
        public readonly double Left,Right,Top,Bottom,Mx,My,HalfWidth,HalfHeight,CapLow,CapHigh,DetSlack;
        private FastBounds(ReferenceCamera c,double cap,double margin,double extent,DirectionalMargin d) {
            HalfWidth=c.Width*.5;HalfHeight=c.Height*.5;Mx=c.Width*margin;My=c.Height*margin;
            // Slack is in pixel units, much larger than rounding near the finite clip rectangle.
            double sx=1e-8*(1.0+c.Width+Mx+extent+Math.Max(d.Left,d.Right));
            double sy=1e-8*(1.0+c.Height+My+extent+Math.Max(d.Top,d.Bottom));
            Left=(-Mx-d.Left-extent-HalfWidth-sx)/c.Fx;
            Right=(c.Width+Mx+d.Right+extent-HalfWidth+sx)/c.Fx;
            Top=(-My-d.Top-extent-HalfHeight-sy)/c.Fy;
            Bottom=(c.Height+My+d.Bottom+extent-HalfHeight+sy)/c.Fy;
            double slack=cap*1e-12;
            CapLow=cap-slack;CapHigh=cap+slack;DetSlack=cap*cap*1e-12;
        }
        public static FastBounds? Create(ReferenceCamera c,double cap,double margin,double extent,DirectionalMargin d) {
            // Nonstandard tiny/invalid caps or margins stay on the reference kernel.
            if(!double.IsFinite(cap)||cap<1e-100||cap>1e100||!double.IsFinite(extent)||
                !double.IsFinite(d.Left)||!double.IsFinite(d.Right)||!double.IsFinite(d.Top)||!double.IsFinite(d.Bottom)||
                d.Left<0||d.Right<0||d.Top<0||d.Bottom<0)return null;
            var b=new FastBounds(c,cap,margin,extent,d);
            return double.IsFinite(b.Left)&&double.IsFinite(b.Right)&&double.IsFinite(b.Top)&&double.IsFinite(b.Bottom)?b:null;
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool SigmaAllowed(double xx,double yy,double xy,double cap,FastBounds b) {
        // For finite symmetric 2x2 covariance, cap*I-Sigma is PSD iff its
        // two diagonal entries and determinant are nonnegative.
        // Gershgorin is a cheap sufficient acceptance bound for common small splats.
        if(xx>b.CapHigh||yy>b.CapHigh)return false;
        if(xx<b.CapLow&&yy<b.CapLow) {
            if(Math.Max(xx,yy)+Math.Abs(xy)<b.CapLow)return true;
            double det=(cap-xx)*(cap-yy)-xy*xy;
            if(det>b.DetSlack)return true;
            if(det< -b.DetSlack)return false;
        }
        // Boundary, nonfinite or uncertain arithmetic: original exact evaluation.
        double diff=xx-yy;
        double largest=.5*(xx+yy+Math.Sqrt(diff*diff+4*xy*xy));
        return double.IsFinite(largest)&&largest<=cap;
    }

    // J = diag(fx/depth, fy/depth) * [right - rx*forward; down - ry*forward].
    // rx/ry are already divided by depth, and fx/fy are focal/depth here.
    // Evaluate J*A directly: covariance = (J*A)*(J*A)^T, A = [AxisX AxisY AxisZ].
    // Do not store a second covariance array or round the rows to Vector3 floats.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void ProjectJacobian(in Gaussian g,ReferenceCamera c,double rx,double ry,double fx,double fy,
        out double xx,out double yy,out double xy) {
        var f=c.Forward;var r=c.Right;var d=c.Down;
        double j00=(r.X-rx*f.X)*fx,j01=(r.Y-rx*f.Y)*fx,j02=(r.Z-rx*f.Z)*fx;
        double j10=(d.X-ry*f.X)*fy,j11=(d.Y-ry*f.Y)*fy,j12=(d.Z-ry*f.Z)*fy;
        var a=g.AxisX;var b=g.AxisY;var z=g.AxisZ;
        double u0=j00*a.X+j01*a.Y+j02*a.Z, v0=j10*a.X+j11*a.Y+j12*a.Z;
        double u1=j00*b.X+j01*b.Y+j02*b.Z, v1=j10*b.X+j11*b.Y+j12*b.Z;
        double u2=j00*z.X+j01*z.Y+j02*z.Z, v2=j10*z.X+j11*z.Y+j12*z.Z;
        xx=u0*u0+u1*u1+u2*u2;
        yy=v0*v0+v1*v1+v2*v2;
        xy=u0*v0+u1*v1+u2*v2;
    }

    private static double ScoreFast(in Gaussian g, ReferenceCamera c, double radius, double cap, double margin, double maxExtent,
        FastBounds bounds,out double footprint,double near,double far,bool jacobian)
    {
        footprint = 0;
        if (!(g.Rgba.W >= 1f / 255)) return 0;
        // Subtract in double precision rather than rounding the relative position to float.
        double x = (double)g.Center.X - c.Position.X, y = (double)g.Center.Y - c.Position.Y,
               z = (double)g.Center.Z - c.Position.Z;
        double depth = x * c.Forward.X + y * c.Forward.Y + z * c.Forward.Z;
        if (!(depth >= near && depth <= far)) return 0;
        double rx = x * c.Right.X + y * c.Right.Y + z * c.Right.Z;
        if(rx<depth*bounds.Left||rx>depth*bounds.Right)return 0;
        double ry = x * c.Down.X + y * c.Down.Y + z * c.Down.Z;
        if(ry<depth*bounds.Top||ry>depth*bounds.Bottom)return 0;
        // Keep division order and precision for all surviving candidates.
        rx/=depth;ry/=depth;
        double fx = c.Fx / depth, fy = c.Fy / depth;
        // All accepted ellipses have axis extents <= radius * sqrt(cap).
        // Conservative center rejection avoids projecting three axes for distant offscreen splats.
        double cx = c.Fx * rx + bounds.HalfWidth, cy = c.Fy * ry + bounds.HalfHeight;
        double mx = bounds.Mx, my = bounds.My;
        if (cx + maxExtent < -mx || cx - maxExtent > c.Width + mx ||
            cy + maxExtent < -my || cy - maxExtent > c.Height + my) return 0;
        double xx = 0, yy = 0, xy = 0;
        if(jacobian) ProjectJacobian(g,c,rx,ry,fx,fy,out xx,out yy,out xy);
        else {
            void Axis(Vector3 axis)
            {
                double az = Dot(axis, c.Forward);
                double u = (Dot(axis, c.Right) - rx * az) * fx;
                double v = (Dot(axis, c.Down) - ry * az) * fy;
                xx += u * u; yy += v * v; xy += u * v;
            }
            Axis(g.AxisX); Axis(g.AxisY); Axis(g.AxisZ);
        }
        if(!SigmaAllowed(xx,yy,xy,cap,bounds))return 0;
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
    private static double ScoreDirectionalFast(in Gaussian g, ReferenceCamera c, double radius, double cap, double margin, double maxExtent,
        DirectionalMargin direction,FastBounds bounds,out double footprint,out double extraScore,out bool expandedTested,out bool extraProjected,double near,double far,bool jacobian)
    {
        footprint = extraScore = 0;expandedTested=extraProjected=false;
        if (!(g.Rgba.W >= 1f / 255)) return 0;
        // Subtract in double precision rather than rounding the relative position to float.
        double x = (double)g.Center.X - c.Position.X, y = (double)g.Center.Y - c.Position.Y,
               z = (double)g.Center.Z - c.Position.Z;
        double depth = x * c.Forward.X + y * c.Forward.Y + z * c.Forward.Z;
        if (!(depth >= near && depth <= far)) return 0;
        double rx = x * c.Right.X + y * c.Right.Y + z * c.Right.Z;
        if(rx<depth*bounds.Left||rx>depth*bounds.Right)return 0;
        double ry = x * c.Down.X + y * c.Down.Y + z * c.Down.Z;
        if(ry<depth*bounds.Top||ry>depth*bounds.Bottom)return 0;
        // Keep division order and precision for all surviving candidates.
        rx/=depth;ry/=depth;
        double fx = c.Fx / depth, fy = c.Fy / depth;
        // All accepted ellipses have axis extents <= radius * sqrt(cap).
        // Conservative center rejection avoids projecting three axes for distant offscreen splats.
        double cx = c.Fx * rx + bounds.HalfWidth, cy = c.Fy * ry + bounds.HalfHeight;
        double mx = bounds.Mx, my = bounds.My;
        bool outside=cx+maxExtent < -mx || cx-maxExtent > c.Width+mx ||
            cy+maxExtent < -my || cy-maxExtent > c.Height+my;
        if(outside&&(cx+maxExtent < -mx-direction.Left || cx-maxExtent > c.Width+mx+direction.Right ||
            cy+maxExtent < -my-direction.Top || cy-maxExtent > c.Height+my+direction.Bottom))return 0;
        // Count covariances that baseline center rejection would have skipped.
        extraProjected=outside;
        double xx = 0, yy = 0, xy = 0;
        if(jacobian) ProjectJacobian(g,c,rx,ry,fx,fy,out xx,out yy,out xy);
        else {
            void Axis(Vector3 axis)
            {
                double az = Dot(axis, c.Forward);
                double u = (Dot(axis, c.Right) - rx * az) * fx;
                double v = (Dot(axis, c.Down) - ry * az) * fy;
                xx += u * u; yy += v * v; xy += u * v;
            }
            Axis(g.AxisX); Axis(g.AxisY); Axis(g.AxisZ);
        }
        if(!SigmaAllowed(xx,yy,xy,cap,bounds))return 0;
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
