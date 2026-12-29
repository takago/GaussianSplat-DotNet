using System.Numerics;

namespace GaussianSplat.Core;

/// <summary>Experimental fixed Object selection. No change to Gaussian attributes or Scene selection.
/// The grid measures center distribution, not exact ellipsoid overlap or screen visibility.</summary>
internal static class SpatialObjectSelector
{
    private readonly record struct Candidate(int Cell,int Id,double Score);

    public static int[] Select(Gaussian[] splats,int budget,ObjectSelectionMode mode,bool dedicated,CancellationToken token)
    {
        int grid=mode switch {
            ObjectSelectionMode.SpatialSurfaceArea or ObjectSelectionMode.LocalCoverage=>64,
            ObjectSelectionMode.LocalCoverageFine=>128,
            ObjectSelectionMode.LocalCoverageUltraFine=>256,
            _=>throw new ArgumentOutOfRangeException(nameof(mode))
        };
        if(budget<1||splats.Length==0)throw new ArgumentOutOfRangeException(nameof(budget));
        token.ThrowIfCancellationRequested();
        if(splats.Length<=budget)return ViewerRenderPolicy.FixedIds(splats.Length,budget);
        Vector3 lo=splats[0].Center,hi=lo;
        for(int i=0;i<splats.Length;i++) {
            if((i&4095)==0)token.ThrowIfCancellationRequested();
            lo=Vector3.Min(lo,splats[i].Center);hi=Vector3.Max(hi,splats[i].Center);
        }
        // Cubic cells based on the longest center extent; use double for extreme input ranges.
        double span=Math.Max((double)hi.X-lo.X,Math.Max((double)hi.Y-lo.Y,(double)hi.Z-lo.Z));
        double inv=span>0?grid/span:0;
        int CellAxis(float x,float min)=>Math.Clamp((int)(((double)x-min)*inv),0,grid-1);
        var candidates=new Candidate[splats.Length];
        for(int i=0;i<splats.Length;i++) {
            if((i&4095)==0)token.ThrowIfCancellationRequested();
            ref readonly var g=ref splats[i];
            int x=CellAxis(g.Center.X,lo.X),y=CellAxis(g.Center.Y,lo.Y),z=CellAxis(g.Center.Z,lo.Z);
            candidates[i]=new((x*grid+y)*grid+z,i,GaussianSelection.SurfaceArea(g));
        }
        // A single compact array; no per-cell lists or dictionary. Source ID breaks ties.
        // Array.Sort itself cannot be cancelled safely; check immediately before and after.
        token.ThrowIfCancellationRequested();
        Array.Sort(candidates,static (a,b)=>{
            int c=a.Cell.CompareTo(b.Cell);if(c!=0)return c;
            c=b.Score.CompareTo(a.Score);return c!=0?c:a.Id.CompareTo(b.Id);
        });
        token.ThrowIfCancellationRequested();
        var ids=new int[budget];
        if(mode!=ObjectSelectionMode.SpatialSurfaceArea) {
            // Diminishing returns proxy: the kth candidate in each cell has score/k.
            // This penalizes concentration but is not a true screen-space coverage computation.
            var heap=new SelectionTopK(budget,dedicated);int previous=-1,rank=0;
            for(int i=0;i<candidates.Length;i++) {
                if((i&4095)==0)token.ThrowIfCancellationRequested();
                var c=candidates[i];if(c.Cell!=previous){previous=c.Cell;rank=0;}
                heap.Offer(c.Id,c.Score/++rank);
            }
            if(heap.CopyIds(ids,0)!=budget)throw new InvalidOperationException("Incomplete local selection.");
        } else {
            // Reserve half for spatial coverage: best in every occupied cell when possible,
            // otherwise retain the best representatives. Spend any unused reserve on local
            // diminishing-return scores, then fill the other half with ordinary SurfaceArea.
            int reserve=(budget+1)/2;var selected=new bool[splats.Length];
            var representatives=new SelectionTopK(reserve,dedicated);int previous=-1;
            for(int i=0;i<candidates.Length;i++) {
                if((i&4095)==0)token.ThrowIfCancellationRequested();
                var c=candidates[i];if(c.Cell==previous)continue;previous=c.Cell;
                representatives.Offer(c.Id,c.Score);
            }
            int used=representatives.CopyIds(ids,0);
            for(int i=0;i<used;i++)selected[ids[i]]=true;
            if(used<reserve) {
                var local=new SelectionTopK(reserve-used,dedicated);previous=-1;int rank=0;
                for(int i=0;i<candidates.Length;i++) {
                    if((i&4095)==0)token.ThrowIfCancellationRequested();
                    var c=candidates[i];if(c.Cell!=previous){previous=c.Cell;rank=0;}
                    rank++;if(!selected[c.Id])local.Offer(c.Id,c.Score/rank);
                }
                int end=local.CopyIds(ids,used);
                for(int i=used;i<end;i++)selected[ids[i]]=true;
                used=end;
            }
            var global=new SelectionTopK(budget-used,dedicated);
            for(int i=0;i<candidates.Length;i++) {
                if((i&4095)==0)token.ThrowIfCancellationRequested();
                var c=candidates[i];if(!selected[c.Id])global.Offer(c.Id,c.Score);
            }
            if(global.CopyIds(ids,used)!=budget)throw new InvalidOperationException("Incomplete spatial selection.");
        }
        Array.Sort(ids);token.ThrowIfCancellationRequested();return ids;
    }
}
