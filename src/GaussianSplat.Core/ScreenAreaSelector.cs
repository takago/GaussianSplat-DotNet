using System.Numerics;
using System.Diagnostics;

namespace GaussianSplat.Core;

/// <summary>Static, single-view Screen Area selection in original model coordinates.
/// IDs index the input span. No occlusion, normalization, GPU calls or mutable shared state.</summary>
public static partial class ScreenAreaSelector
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
        SelectionCamera? future=null, double reserveFraction=0, DirectionalMargin direction=default, bool fast=false, bool dedicatedHeap=false, bool jacobian=false, SceneSelectionMode sceneMode=SceneSelectionMode.ScreenArea)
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
        bool tiled=sceneMode!=SceneSelectionMode.ScreenArea;
        using var tileCandidates=tiled?new LiveTileCandidates(splats.Length):null;
        var heap = new SelectionTopK(tiled?0:Math.Min(count, splats.Length),dedicatedHeap);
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
            int action=0;
            if(tileCandidates!=null) {
                var (u,v)=TileCenter(g,camera);
                tileCandidates.Add(i,TileIndex(u,v,32,20),score);
            } else action=heap.Offer(i,score);
            if(profile!=null){if(action==1)profile.HeapInserted++;else if(action==2)profile.HeapReplaced++;}
            if(sampled&&!tiled){profile!.HeapTicks+=Stopwatch.GetTimestamp()-started;profile.HeapSamples++;}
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
        if(eligible==0)reserve?.Clear();
        int reserved=reserve?.Count??0;
        while(heap.Count+reserved>capacity)heap.RemoveWorst();
        int[]? tiledIds=tileCandidates?.Select(Math.Min(eligible,capacity-reserved),dedicatedHeap,cancellationToken,sceneMode,splats,camera,radius);
        var ids = new int[(tiledIds?.Length??heap.Count)+reserved];
        // Export is sorted by original record ID, so the heap need not be drained
        // in score order (which would cost another O(K log K)).
        int at;
        if(tiledIds!=null){tiledIds.CopyTo(ids,0);at=tiledIds.Length;}else at=heap.CopyIds(ids,0);
        reserve?.CopyIds(ids,at);
        Array.Sort(ids); // preserve original record order, not score order
        if(tiled)cancellationToken.ThrowIfCancellationRequested();
        if(profile!=null)profile.ExportMilliseconds=Stopwatch.GetElapsedTime(exportStart).TotalMilliseconds;
        return new(ids, eligible) {PrefetchCount=reserved,PrefetchCandidates=futureEligible,PrefetchEvaluated=futureEvaluated,
            DirectionalEvaluated=directionalEvaluated,DirectionalExtraProjected=directionalExtraProjected,AdaptiveCoverage=tileCandidates?.Coverage};
    }

    /// <summary>Sum of full projected quad areas, before clipping/alpha tests; not GPU time.
    /// Uses the selection camera, not the actual stereo eye projections.</summary>
    public static double EstimateQuadPixels(ReadOnlySpan<Gaussian> splats, ReferenceCamera camera,
        ReadOnlySpan<int> ids, double radius, double maxSigmaFraction = .2, double margin = 0)
    {
        double cap = maxSigmaFraction * Math.Min(camera.Width, camera.Height), total = 0;
        foreach (int id in ids) { Score(splats[id], camera, radius, cap * cap, margin, radius * cap + 1e-6, out double area); total += area; }
        return total;
    }
}
