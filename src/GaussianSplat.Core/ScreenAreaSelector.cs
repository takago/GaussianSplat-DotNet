using System.Numerics;
using System.Diagnostics;

namespace GaussianSplat.Core;

public sealed record ViewSelectionResult(int[] SourceIds, int EligibleCount) {
    public int PrefetchCount {get;init;}
    public int PrefetchCandidates {get;init;}
    public int PrefetchEvaluated {get;init;}
    public int DirectionalEvaluated {get;init;}
    public int DirectionalExtraProjected {get;init;}
}

/// <summary>Optional per-request CPU timings; sampled score/heap ticks are not total phase times.</summary>
public sealed class SelectionProfile {
    public const int SampleStride=256;
    public int Visited {get;internal set;}
    public int Eligible {get;internal set;}
    public int HeapInserted {get;internal set;}
    public int HeapReplaced {get;internal set;}
    public int ScoreSamples {get;internal set;}
    public int HeapSamples {get;internal set;}
    public long ScoreTicks {get;internal set;}
    public long HeapTicks {get;internal set;}
    public double SetupMilliseconds {get;internal set;}
    public double ScanMilliseconds {get;internal set;}
    public double ExportMilliseconds {get;internal set;}
    public double ScoreSampleNanoseconds=>ScoreSamples==0?0:ScoreTicks*1e9/Stopwatch.Frequency/ScoreSamples;
    public double HeapSampleNanoseconds=>HeapSamples==0?0:HeapTicks*1e9/Stopwatch.Frequency/HeapSamples;
}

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
        int[]? previousIds, double retention, double margin, double costPenalty, double near, double far, SelectionProfile? profile=null,
        SelectionCamera? future=null, double reserveFraction=0, DirectionalMargin direction=default, bool fast=false, bool dedicatedHeap=false, bool jacobian=false)
    {
        long setupStart=profile!=null?Stopwatch.GetTimestamp():0;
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
        var heap = new SelectionTopK(Math.Min(count, splats.Length),dedicatedHeap);
        int capacity = Math.Min(count, splats.Length), eligible = 0;
        double limit = maxSigmaFraction * Math.Min(camera.Width, camera.Height);
        double maxExtent = radius * limit + 1e-6;
        int reserveLimit=future.HasValue||direction.Active?Math.Min(capacity,(int)Math.Floor(count*reserveFraction+1e-6)):0;
        bool directional=direction.Active&&reserveLimit>0;
        if(directional&&(future.HasValue||index!=null))throw new ArgumentException("Directional margin requires a single full scan.");
        var reserve=reserveLimit>0?new SelectionTopK(reserveLimit,dedicatedHeap):null;
        int futureEvaluated=0,futureEligible=0,directionalEvaluated=0,directionalExtraProjected=0;
        double sigmaCap=limit*limit;
        double costArea=.0005*camera.Width*camera.Height;
        // Future scoring is only for candidates rejected by the current ranking.
        // No second scan, no duplicate IDs, no change to current candidate scores.
        var futureCamera=future.GetValueOrDefault();
        var fc=futureCamera.Camera;
        if(reserve!=null&&!directional&&(fc==null||fc.Width<1||fc.Height<1||!float.IsFinite(fc.Fx)||!float.IsFinite(fc.Fy)||fc.Fx<=0||fc.Fy<=0||
            !double.IsFinite(futureCamera.Near)||!double.IsFinite(futureCamera.Far)||futureCamera.Near<=0||futureCamera.Far<=futureCamera.Near))
            throw new ArgumentException("Invalid forecast camera.",nameof(future));
        double futureLimit=reserve!=null&&!directional?maxSigmaFraction*Math.Min(fc.Width,fc.Height):0;
        double futureExtent=radius*futureLimit+1e-6;
        var bounds=(fast||jacobian)?FastBounds.Create(camera,sigmaCap,margin,maxExtent,directional?direction:default):null;
        var futureBounds=(fast||jacobian)&&reserve!=null&&!directional?FastBounds.Create(fc,futureLimit*futureLimit,0,futureExtent,default):null;
        void Consider(int i, in Gaussian g)
        {
            bool sampled=profile!=null&&(profile.Visited++%SelectionProfile.SampleStride)==0;
            long started=sampled?Stopwatch.GetTimestamp():0;
            double footprint,extraScore=0;
            double score;
            if(directional) {
                bool expandedTested,extraProjected;
                score=bounds==null?ScoreDirectional(g,camera,radius,sigmaCap,margin,maxExtent,direction,out footprint,out extraScore,
                    out expandedTested,out extraProjected,near,far):ScoreDirectionalFast(g,camera,radius,sigmaCap,margin,maxExtent,direction,bounds,
                    out footprint,out extraScore,out expandedTested,out extraProjected,near,far,jacobian);
                if(expandedTested)directionalEvaluated++;
                if(extraProjected)directionalExtraProjected++;
            } else score=bounds==null?Score(g,camera,radius,sigmaCap,margin,maxExtent,out footprint,near,far):
                ScoreFast(g,camera,radius,sigmaCap,margin,maxExtent,bounds,out footprint,near,far,jacobian);
            if(sampled){profile!.ScoreTicks+=Stopwatch.GetTimestamp()-started;profile.ScoreSamples++;}
            if (!(score > 0) || !double.IsFinite(score)) {
                if(reserve!=null) {
                    double fs,ff,area;
                    if(directional) {fs=extraScore;ff=footprint;area=costArea;}
                    else {
                        futureEvaluated++;
                        fs=futureBounds==null?Score(g,fc,radius,futureLimit*futureLimit,0,futureExtent,out ff,futureCamera.Near,futureCamera.Far):
                            ScoreFast(g,fc,radius,futureLimit*futureLimit,0,futureExtent,futureBounds,out ff,futureCamera.Near,futureCamera.Far,jacobian);
                        area=.0005*fc.Width*fc.Height;
                    }
                    if(fs>0&&double.IsFinite(fs)) {
                        futureEligible++;
                        if(costPenalty>0)fs/=1+costPenalty*ff/area;
                        if(previous!=null&&(previous[i>>5]&(1u<<(i&31)))!=0)fs*=1+retention;
                        reserve.Offer(i,fs);
                    }
                }
                return;
            }
            if(sampled)started=Stopwatch.GetTimestamp();
            eligible++;
            // Optional diminishing return for large projected quads. Not a measured GPU cost.
            if (costPenalty > 0) score /= 1 + costPenalty * footprint / costArea;
            if (previous != null && (previous[i >> 5] & (1u << (i & 31))) != 0) score *= 1 + retention;
            int action=heap.Offer(i,score);
            if(profile!=null){if(action==1)profile.HeapInserted++;else if(action==2)profile.HeapReplaced++;}
            if(sampled){profile!.HeapTicks+=Stopwatch.GetTimestamp()-started;profile.HeapSamples++;}
        }
        long scanStart=0;
        if(profile!=null){scanStart=Stopwatch.GetTimestamp();profile.SetupMilliseconds=Stopwatch.GetElapsedTime(setupStart,scanStart).TotalMilliseconds;}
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
        long exportStart=0;
        if(profile!=null){exportStart=Stopwatch.GetTimestamp();profile.ScanMilliseconds=Stopwatch.GetElapsedTime(scanStart,exportStart).TotalMilliseconds;profile.Eligible=eligible;}
        // Never replace an empty current result with a future-only frame:
        // preserve the existing renderer's hold-previous behavior.
        if(heap.Count==0)reserve?.Clear();
        int reserved=reserve?.Count??0;
        while(heap.Count+reserved>capacity)heap.RemoveWorst();
        var ids = new int[heap.Count+reserved];
        // Export is sorted by original record ID, so the heap need not be drained
        // in score order (which would cost another O(K log K)).
        int at=heap.CopyIds(ids,0);
        reserve?.CopyIds(ids,at);
        Array.Sort(ids); // preserve original record order, not score order
        if(profile!=null)profile.ExportMilliseconds=Stopwatch.GetElapsedTime(exportStart).TotalMilliseconds;
        return new(ids, eligible) {PrefetchCount=reserved,PrefetchCandidates=futureEligible,PrefetchEvaluated=futureEvaluated,
            DirectionalEvaluated=directionalEvaluated,DirectionalExtraProjected=directionalExtraProjected};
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
