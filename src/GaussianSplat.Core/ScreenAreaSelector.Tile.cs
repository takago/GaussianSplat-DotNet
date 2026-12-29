using System.Buffers;

namespace GaussianSplat.Core;

public static partial class ScreenAreaSelector
{
    private static (double U,double V) TileCenter(in Gaussian g,ReferenceCamera c) {
        double x=(double)g.Center.X-c.Position.X,y=(double)g.Center.Y-c.Position.Y,z=(double)g.Center.Z-c.Position.Z;
        double depth=x*c.Forward.X+y*c.Forward.Y+z*c.Forward.Z;
        return (Math.Clamp(.5+(x*c.Right.X+y*c.Right.Y+z*c.Right.Z)/depth*c.Fx/c.Width,0,1),
            Math.Clamp(.5+(x*c.Down.X+y*c.Down.Y+z*c.Down.Z)/depth*c.Fy/c.Height,0,1));
    }
    private static int TileIndex(double u,double v,int nx,int ny)=>Math.Min(ny-1,(int)(v*ny))*nx+Math.Min(nx-1,(int)(u*nx));

    // Per-request exclusive lease. Only eligible current-view candidates are stored.
    // No per-source permanent buffer, and cancellation/exception returns every lease.
    private sealed class LiveTileCandidates : IDisposable
    {
        private readonly int limit;
        private readonly int[] counts=new int[32*20];
        private TileCandidate[] data;
        private int used;
        public LiveTileCandidates(int limit) {
            this.limit=limit;
            data=ArrayPool<TileCandidate>.Shared.Rent(Math.Min(limit,4096));
        }
        public void Add(int id,int tile,double score) {
            if(used==data.Length) {
                var next=ArrayPool<TileCandidate>.Shared.Rent(Math.Min(limit,checked(data.Length*2)));
                Array.Copy(data,next,used);ArrayPool<TileCandidate>.Shared.Return(data);data=next;
            }
            data[used++]=new(id,tile,score);counts[tile]++;
        }
        public AdaptiveCoverageReport? Coverage {get;private set;}
        public int[] Select(int target,bool dedicated,CancellationToken token,SceneSelectionMode mode,
            ReadOnlySpan<Gaussian> splats,ReferenceCamera camera,double radius) {
            if(target==0)return [];
            if(target==used) {
                var all=new int[used];
                for(int i=0;i<used;i++){if((i&4095)==0)token.ThrowIfCancellationRequested();all[i]=data[i].Id;}
                return all;
            }
            double peak=mode switch {SceneSelectionMode.Weight4=>4,SceneSelectionMode.Weight8=>8,_=>2};
            if(mode==SceneSelectionMode.AdaptiveRoundedRect) {
                var result=SelectAdaptiveRoundedRect(data.AsSpan(0,used),counts,limit,target,dedicated,token,splats,camera,radius,out var report);
                Coverage=report;return result;
            }
            if(mode==SceneSelectionMode.ProgressiveRoundedRect)return AllocateRoundedRect(data.AsSpan(0,used),counts,limit,target,32,20,peak,dedicated,token);
            int centerPercent=mode switch {SceneSelectionMode.CenterFirst50=>50,SceneSelectionMode.CenterFirst75=>75,SceneSelectionMode.CenterFirst90=>90,_=>0};
            return SelectQuotaFast(data.AsSpan(0,used),counts,limit,target,32,20,peak,75,dedicated,token,centerPercent);
        }
        public void Dispose()=>ArrayPool<TileCandidate>.Shared.Return(data);
    }
}
