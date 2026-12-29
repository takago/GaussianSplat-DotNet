namespace GaussianSplat.Core;

/// <summary>Static developer-only Scene comparisons. No effect on live selection or saved settings.</summary>
public enum SceneCoverageMode { Dynamic, CostZero, CostHigh, CenterWeighted, TileCoverage, CenterTileCoverage, CenterTileCoverageFine, CenterWeighted2, CenterWeighted3, CenterTileCoverageFineFast, CenterTileCoverageFine25, CenterTileCoverageFine50, CenterTileCoverageFineWeight2, DynamicAdaptive, TileFineAdaptive, TileWeight2Adaptive, TileWeight2Tangential, TileWeight2Structure, TileWeight2Soft125, TileWeight2Soft150, TileWeight2Soft175, TileWeight2Relaxed150, CenterTileCoverageFineWeight2Reference, LiveWeight2, LiveWeight4, LiveWeight8, LiveCenterFirst50, LiveCenterFirst75, LiveCenterFirst90, LiveRoundedRect, LiveAdaptiveRoundedRect }

public static partial class ScreenAreaSelector
{
    private readonly record struct TileCandidate(int Id, int Tile, double Score);
    private static double CenterWeight(double x,double y,double peak=4) {
        // x/y are normalized to [0,1]. Smooth, bounded, no gaze tracking.
        double dx=2*x-1,dy=2*y-1;
        return 1+(peak-1)*Math.Exp(-2*(dx*dx+dy*dy));
    }

    internal static ViewSelectionResult SelectSceneExperiment(ReadOnlySpan<Gaussian> splats, SelectionCamera view,
        DynamicQuality quality, SceneCoverageMode mode, CancellationToken token=default) {
        quality.Validate();token.ThrowIfCancellationRequested();
        if(!Enum.IsDefined(mode))throw new ArgumentOutOfRangeException(nameof(mode));
        mode=SceneSizeCorrection.BaseMode(mode);
        if(mode is SceneCoverageMode.Dynamic or SceneCoverageMode.CostZero or SceneCoverageMode.CostHigh) {
            double penalty=mode==SceneCoverageMode.CostZero?0:mode==SceneCoverageMode.CostHigh?4:quality.CostPenalty;
            return SelectWithClip(splats,view.Camera,quality.Budget,quality.Radius,.2,token,null,null,0,0,penalty,view.Near,view.Far,
                fast:quality.FastSelection,dedicatedHeap:quality.DedicatedSelectionHeap,jacobian:quality.JacobianSelection);
        }
        SceneSelectionMode? liveMode=mode switch {
            SceneCoverageMode.LiveWeight2=>SceneSelectionMode.CenterTileCoverageFineWeight2,
            SceneCoverageMode.LiveWeight4=>SceneSelectionMode.Weight4,SceneCoverageMode.LiveWeight8=>SceneSelectionMode.Weight8,
            SceneCoverageMode.LiveCenterFirst50=>SceneSelectionMode.CenterFirst50,SceneCoverageMode.LiveCenterFirst75=>SceneSelectionMode.CenterFirst75,
            SceneCoverageMode.LiveCenterFirst90=>SceneSelectionMode.CenterFirst90,SceneCoverageMode.LiveRoundedRect=>SceneSelectionMode.ProgressiveRoundedRect,
            SceneCoverageMode.LiveAdaptiveRoundedRect=>SceneSelectionMode.AdaptiveRoundedRect,_=>null
        };
        if(liveMode.HasValue)
            return SelectWithClip(splats,view.Camera,quality.Budget,quality.Radius,.2,token,null,null,0,0,quality.CostPenalty,view.Near,view.Far,
                fast:quality.FastSelection,dedicatedHeap:quality.DedicatedSelectionHeap,jacobian:quality.JacobianSelection,sceneMode:liveMode.Value);
        var c=view.Camera;
        if(c.Width<1||c.Height<1||!float.IsFinite(c.Fx)||!float.IsFinite(c.Fy)||c.Fx<=0||c.Fy<=0||!double.IsFinite(view.Near)||!double.IsFinite(view.Far)||view.Near<=0||view.Far<=view.Near)
            throw new ArgumentException("Invalid scene experiment camera.");
        int capacity=Math.Min(quality.Budget,splats.Length);
        bool tiled=mode is not (SceneCoverageMode.CenterWeighted or SceneCoverageMode.CenterWeighted2 or SceneCoverageMode.CenterWeighted3);
        bool weighted=mode!=SceneCoverageMode.TileCoverage;
        bool fastQuota=mode is SceneCoverageMode.CenterTileCoverageFineFast or SceneCoverageMode.CenterTileCoverageFine25 or SceneCoverageMode.CenterTileCoverageFine50 or SceneCoverageMode.CenterTileCoverageFineWeight2;
        double peak=mode is SceneCoverageMode.CenterWeighted2 or SceneCoverageMode.CenterTileCoverageFineWeight2 or SceneCoverageMode.CenterTileCoverageFineWeight2Reference?2:mode==SceneCoverageMode.CenterWeighted3?3:4;
        int reservePercent=mode==SceneCoverageMode.CenterTileCoverageFine25?25:mode==SceneCoverageMode.CenterTileCoverageFine50?50:75;
        bool fine=fastQuota||mode is SceneCoverageMode.CenterTileCoverageFine or SceneCoverageMode.CenterTileCoverageFineWeight2Reference;
        int nx=fine?32:16,ny=fine?20:10;
        // Bounded by source count. No per-candidate allocation. Only used by developer captures.
        var candidates=tiled?new List<TileCandidate>():null;
        var heap=tiled?null:new SelectionTopK(capacity,quality.DedicatedSelectionHeap);
        var counts=fastQuota?new int[nx*ny]:null;
        int eligible=0;
        double limit=.2*Math.Min(c.Width,c.Height),cap=limit*limit,extent=quality.Radius*limit+1e-6;
        double costArea=.0005*c.Width*c.Height;
        var bounds=FastBounds.Create(c,cap,0,extent,default);
        for(int i=0;i<splats.Length;i++) {
            if((i&4095)==0)token.ThrowIfCancellationRequested();
            ref readonly var g=ref splats[i];
            double footprint;
            double score=bounds==null?Score(g,c,quality.Radius,cap,0,extent,out footprint,view.Near,view.Far):
                ScoreFast(g,c,quality.Radius,cap,0,extent,bounds,out footprint,view.Near,view.Far,quality.JacobianSelection);
            if(!(score>0)||!double.IsFinite(score))continue;
            eligible++;
            score/=1+quality.CostPenalty*footprint/costArea;
            var (u,v)=TileCenter(g,c);
            if(!tiled){heap!.Offer(i,score*CenterWeight(u,v,peak));continue;}
            int tile=TileIndex(u,v,nx,ny);
            candidates!.Add(new(i,tile,score));
            if(counts!=null)counts[tile]++;
        }
        if(tiled) {
            token.ThrowIfCancellationRequested();
            if(candidates!.Count<=capacity) {
                // Scan order is source-ID order; no ranking required at saturation.
                var all=new int[candidates.Count];
                for(int i=0;i<all.Length;i++) {if((i&4095)==0)token.ThrowIfCancellationRequested();all[i]=candidates[i].Id;}
                token.ThrowIfCancellationRequested();return new(all,eligible);
            }
            if(fastQuota)return new(SelectQuotaFast(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(candidates),counts!,splats.Length,capacity,nx,ny,peak,reservePercent,quality.DedicatedSelectionHeap,token),eligible);
            // Sort once by tile and descending existing Screen Area score, ties by source ID.
            // This is a center-tile quota proxy, NOT exact ellipse overlap or occlusion.
            candidates!.Sort(static (a,b)=>{int c=a.Tile.CompareTo(b.Tile);if(c!=0)return c;c=b.Score.CompareTo(a.Score);return c!=0?c:a.Id.CompareTo(b.Id);});
            token.ThrowIfCancellationRequested();
            int tiles=nx*ny;var starts=new int[tiles];var ends=new int[tiles];var next=new int[tiles];var weights=new double[tiles];
            for(int i=0;i<candidates.Count;) {
                int t=candidates[i].Tile,j=i+1;while(j<candidates.Count&&candidates[j].Tile==t)j++;
                starts[t]=next[t]=i;ends[t]=j;
                // Candidate count is only a demand proxy; sqrt tempers density differences.
                // A nonempty tile always has nonzero demand; no allocation to empty tiles.
                weights[t]=Math.Sqrt(j-i)*(weighted?CenterWeight((t%nx+.5)/nx,(t/nx+.5)/ny,peak):1);
                i=j;
            }
            int target=Math.Min(capacity,candidates.Count),reserved=(int)((long)target*3/4);
            var queue=new PriorityQueue<int,(double NegativePriority,int Tile)>();
            for(int t=0;t<tiles;t++)if(ends[t]>starts[t])queue.Enqueue(t,(-weights[t],t));
            var ids=new int[target];int at=0;
            while(at<reserved&&queue.TryDequeue(out int chosenTile,out _)) {
                if((at&4095)==0)token.ThrowIfCancellationRequested();
                ids[at++]=candidates[next[chosenTile]++].Id;
                if(next[chosenTile]<ends[chosenTile])queue.Enqueue(chosenTile,(-weights[chosenTile]/(next[chosenTile]-starts[chosenTile]+1),chosenTile));
            }
            // Fill the remaining budget with the best unselected global candidates.
            // Both pools are disjoint, including when a tile runs out of candidates.
            var fill=new SelectionTopK(target-at,quality.DedicatedSelectionHeap);
            for(int t=0;t<tiles;t++)for(int i=next[t];i<ends[t];i++) {
                if((i&4095)==0)token.ThrowIfCancellationRequested();
                var a=candidates[i];fill.Offer(a.Id,a.Score);
            }
            int exported=fill.CopyIds(ids,at);
            if(exported!=target)throw new InvalidOperationException("Scene quota export count mismatch.");
            Array.Sort(ids);token.ThrowIfCancellationRequested();return new(ids,eligible);
        }
        var result=new int[heap!.Count];heap.CopyIds(result,0);Array.Sort(result);token.ThrowIfCancellationRequested();return new(result,eligible);
    }

    private static bool InRoundedRect(double u,double v,double hx,double hy,double radius) {
        double x=Math.Abs(2*u-1),y=Math.Abs(2*v-1);
        hx=Math.Clamp(hx,0,1);hy=Math.Clamp(hy,0,1);radius=Math.Clamp(radius,0,Math.Min(hx,hy));
        if(x>hx||y>hy)return false;
        double ix=Math.Max(0,x-(hx-radius)),iy=Math.Max(0,y-(hy-radius));
        return ix*ix+iy*iy<=radius*radius+1e-12;
    }

    private static int[] RoundedRectLevels(int nx,int ny,int shellCount) {
        var levels=new int[nx*ny];
        for(int ty=0;ty<ny;ty++)for(int tx=0;tx<nx;tx++) {
            double u=(tx+.5)/nx,v=(ty+.5)/ny;int level=shellCount-1;
            for(int shell=0;shell<shellCount;shell++) {
                double t=(shell+1)/(double)shellCount;
                double hx=.18+.82*t,hy=.18+.82*t,r=.08+.18*t;
                if(InRoundedRect(u,v,hx,hy,Math.Min(r,Math.Min(hx,hy)))) { level=shell; break; }
            }
            levels[ty*nx+tx]=level;
        }
        return levels;
    }

    private static int[] AllocateRoundedRect(ReadOnlySpan<TileCandidate> candidates,int[] counts,int sourceCount,int target,int nx,int ny,double peak,bool dedicated,CancellationToken token,int extraShells=0) {
        int tiles=counts.Length;var quota=new int[tiles];var weights=new double[tiles];
        for(int t=0;t<tiles;t++)if(counts[t]>0)weights[t]=Math.Sqrt(counts[t])*CenterWeight((t%nx+.5)/nx,(t/ nx+.5)/ny,peak);
        const int shellCount=12;var levels=RoundedRectLevels(nx,ny,shellCount);
        var levelCounts=new int[shellCount];for(int t=0;t<tiles;t++)if(counts[t]>0)levelCounts[levels[t]]+=counts[t];
        int cumulative=0,maxShell=shellCount-1;for(int shell=0;shell<shellCount;shell++){cumulative+=levelCounts[shell];if(cumulative>=target){maxShell=shell;break;}}
        maxShell=Math.Min(shellCount-1,maxShell+extraShells);
        var queue=new PriorityQueue<int,(double NegativePriority,int Tile)>();
        for(int t=0;t<tiles;t++)if(levels[t]<=maxShell&&counts[t]>0)queue.Enqueue(t,(-weights[t],t));
        int allocated=0;
        while(allocated<target&&queue.TryDequeue(out int tile,out _)) {
            if((allocated&4095)==0)token.ThrowIfCancellationRequested();
            allocated++;
            if(++quota[tile]<counts[tile])queue.Enqueue(tile,(-weights[tile]/(quota[tile]+1),tile));
        }
        if(allocated!=target)throw new InvalidOperationException("Insufficient rounded-rect candidates.");
        var heaps=new SelectionTopK?[tiles];
        for(int t=0;t<tiles;t++)if(quota[t]>0)heaps[t]=new SelectionTopK(quota[t],dedicated);
        for(int i=0;i<candidates.Length;i++) { if((i&4095)==0)token.ThrowIfCancellationRequested(); var a=candidates[i];heaps[a.Tile]?.Offer(a.Id,a.Score); }
        var ids=new int[target];int at=0;foreach(var heap in heaps)if(heap!=null)at=heap.CopyIds(ids,at);
        if(at!=target)throw new InvalidOperationException("Rounded-rect export count mismatch.");
        Array.Sort(ids);token.ThrowIfCancellationRequested();return ids;
    }

    // Quota depends ONLY on candidate counts, not scores. Reproduce the dev5
    // priority queue exactly, then keep bounded top-K in each tile. No full sort,
    // no second projection. A second linear scan fills the disjoint global pool.
    private static int[] SelectQuotaFast(ReadOnlySpan<TileCandidate> candidates,int[] counts,int sourceCount,int target,
        int nx,int ny,double peak,int reservePercent,bool dedicated,CancellationToken token,int centerPercent=0) {
        int tiles=counts.Length;var quota=new int[tiles];var weights=new double[tiles];
        for(int t=0;t<tiles;t++)if(counts[t]>0)
            weights[t]=Math.Sqrt(counts[t])*CenterWeight((t%nx+.5)/nx,(t/nx+.5)/ny,peak);
        // Central half of each axis (= 25% of image area). Assign center quotas first,
        // capped by eligible candidates. Unused quota returns to the ordinary pool.
        // This guarantees candidate CENTER counts, not actual pixel coverage.
        int Allocate(int limit,bool centerOnly) {
            var queue=new PriorityQueue<int,(double NegativePriority,int Tile)>();
            for(int t=0;t<tiles;t++) {
                if(quota[t]>=counts[t])continue;
                double u=(t%nx+.5)/nx,v=(t/nx+.5)/ny;
                if(centerOnly&&(u<.25||u>=.75||v<.25||v>=.75))continue;
                queue.Enqueue(t,(-weights[t]/(quota[t]+1),t));
            }
            int allocated=0;
            while(allocated<limit&&queue.TryDequeue(out int tile,out _)) {
                if((allocated&4095)==0)token.ThrowIfCancellationRequested();
                allocated++;
                if(++quota[tile]<counts[tile])queue.Enqueue(tile,(-weights[tile]/(quota[tile]+1),tile));
            }
            return allocated;
        }
        int centerReserved=centerPercent>0?Allocate((int)((long)target*centerPercent/100),true):0;
        // Preserve the original Weight2 allocation exactly when centerPercent=0.
        // For CenterFirst, allocate 75% of the remaining budget across all tiles;
        // the final global fill uses existing unweighted Screen Area scores.
        int ordinary=(int)((long)(target-centerReserved)*reservePercent/100);
        int reserved=centerReserved+Allocate(ordinary,false);
        if(reserved!=centerReserved+ordinary)throw new InvalidOperationException("Insufficient tile candidates.");
        var heaps=new SelectionTopK?[tiles];
        for(int t=0;t<tiles;t++)if(quota[t]>0)heaps[t]=new SelectionTopK(quota[t],dedicated);
        for(int i=0;i<candidates.Length;i++) {
            if((i&4095)==0)token.ThrowIfCancellationRequested();
            var a=candidates[i];heaps[a.Tile]?.Offer(a.Id,a.Score);
        }
        var ids=new int[target];int at=0;
        foreach(var heap in heaps)if(heap!=null)at=heap.CopyIds(ids,at);
        if(at!=reserved)throw new InvalidOperationException("Scene reserved quota mismatch.");
        // Source IDs are dense, stable and unique. One byte per source, bounded
        // by the source record limit; no HashSet per candidate or tile sort.
        var chosen=new bool[sourceCount];
        for(int i=0;i<at;i++)chosen[ids[i]]=true;
        var fill=new SelectionTopK(target-at,dedicated);
        for(int i=0;i<candidates.Length;i++) {
            if((i&4095)==0)token.ThrowIfCancellationRequested();
            var a=candidates[i];if(!chosen[a.Id])fill.Offer(a.Id,a.Score);
        }
        if(fill.CopyIds(ids,at)!=target)throw new InvalidOperationException("Scene quota export count mismatch.");
        Array.Sort(ids);token.ThrowIfCancellationRequested();return ids;
    }

}
