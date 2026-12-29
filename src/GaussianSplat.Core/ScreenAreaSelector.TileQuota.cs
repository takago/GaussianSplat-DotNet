namespace GaussianSplat.Core;

// Shared live tile quotas, also called by developer capture comparisons.
public static partial class ScreenAreaSelector
{
    private readonly record struct TileCandidate(int Id, int Tile, double Score);
    private static double CenterWeight(double x,double y,double peak=4) {
        // x/y are normalized to [0,1]. Smooth, bounded, no gaze tracking.
        double dx=2*x-1,dy=2*y-1;
        return 1+(peak-1)*Math.Exp(-2*(dx*dx+dy*dy));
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
