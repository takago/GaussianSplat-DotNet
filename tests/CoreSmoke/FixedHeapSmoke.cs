using System.Numerics;
using System.Text;
using GaussianSplat.Core;

internal static class FixedHeapSmoke
{
    public static void Run()
    {
        static void Check(bool ok,string name) { if(!ok) throw new Exception("FAIL: "+name); Console.WriteLine("PASS: "+name); }
        // dev7: equal scores, full/underfull queues, cancellation and settings.
        {
            var cam=new ReferenceCamera("heap",640,480,500,500,Vector3.Zero,Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ);
            var v=new SelectionCamera(cam,.2,200,.1f);
            var g=Gaussian.Create(new Vector3(0,0,2),new Vector3(.01f),Quaternion.Identity,Vector4.One);
            var src=DynamicGaussianSource.FromModel(new GaussianModel(Enumerable.Repeat(g,257).ToArray()));
            foreach(int k in new[]{1,2,3,4,5,16,17,64,65,257,300}) {
                var q=new DynamicQuality(Budget:k,Retention:0,CostPenalty:0){FastSelection=true,DedicatedSelectionHeap=true};
                var got=src.Select(v,q);
                Check(got.SourceIds.SequenceEqual(Enumerable.Range(0,Math.Min(k,257))),"fixed heap equal-score ID order");
                var control=src.Select(v,q with {DedicatedSelectionHeap=false});
                Check(control.SourceIds.SequenceEqual(got.SourceIds)&&got.EligibleCount==control.EligibleCount,"fixed heap capacity parity");
            }
            using var stop=new CancellationTokenSource();stop.Cancel();bool canceled=false;
            try{src.Select(v,new DynamicQuality(){DedicatedSelectionHeap=true},token:stop.Token);}catch(OperationCanceledException){canceled=true;}
            Check(canceled,"fixed heap cancellation");
            var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".json");
            try{var q=new DynamicQuality(){FastSelection=true,DedicatedSelectionHeap=true};q.Save(path);Check(DynamicQuality.Load(path)==q,"fixed heap settings roundtrip");File.WriteAllText(path,"{}");Check(!DynamicQuality.Load(path).DedicatedSelectionHeap,"old settings use standard heap");}finally{File.Delete(path);}
        }
        // Paired selection-only benchmark; projection kernel fixed to Fast, same prior IDs
        // and camera per pair. Alternate order, warm up both paths; no timing assertions.
        if(Environment.GetEnvironmentVariable("GSPLAT_DEV7_MODEL") is {Length:>0} bench7Path) {
            var src=DynamicGaussianSource.Load(bench7Path,size:2);
            var standard=new DynamicQuality(Budget:50000){FastSelection=true,PrefetchEnabled=true};
            var fixedHeap=standard with {DedicatedSelectionHeap=true};
            var cams=Enumerable.Range(0,12).Select(i=>{
                float a=i*MathF.PI/6;var pos=new Vector3(2.4f*MathF.Sin(a),.25f,2.4f*MathF.Cos(a));
                return src.CameraFor(Matrix4x4.Identity,new SelectionView(Matrix4x4.CreateLookAt(pos,Vector3.Zero,Vector3.UnitY),90,2160,1188));
            }).ToArray();
            foreach(bool directional in new[]{false,true}) {
                var prior=src.Select(cams[0],standard).SourceIds;
                ViewSelectionResult Run(int i,DynamicQuality q,int[] before,out double ms) {
                    long start=System.Diagnostics.Stopwatch.GetTimestamp();
                    var r=directional?src.SelectDirectionalPrefetch(cams[i],cams[(i+1)%cams.Length],q,before):src.Select(cams[i],q,before);
                    ms=System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;return r;
                }
                Run(0,standard,prior,out _);Run(0,fixedHeap,prior,out _);
                double aTotal=0,bTotal=0;int pairs=0;
                for(int round=0;round<2;round++)for(int i=0;i<cams.Length;i++) {
                    ViewSelectionResult a,b;double t0,t1;
                    if((round+i)%2==0){a=Run(i,standard,prior,out t0);b=Run(i,fixedHeap,prior,out t1);}
                    else{b=Run(i,fixedHeap,prior,out t1);a=Run(i,standard,prior,out t0);}
                    Check(a.SourceIds.SequenceEqual(b.SourceIds)&&a.EligibleCount==b.EligibleCount&&a.PrefetchCount==b.PrefetchCount&&a.PrefetchCandidates==b.PrefetchCandidates&&a.DirectionalEvaluated==b.DirectionalEvaluated&&a.DirectionalExtraProjected==b.DirectionalExtraProjected,"paired heap model parity");
                    Console.WriteLine(FormattableString.Invariant($"HeapBench mode={(directional?"directional":"off")} round={round} pair={i} eligible={a.EligibleCount} prefetched={a.PrefetchCount} standard_ms={t0:F3} fixed_ms={t1:F3} speedup={t0/Math.Max(t1,1e-9):F3}"));
                    aTotal+=t0;bTotal+=t1;pairs++;prior=a.SourceIds;
                }
                Console.WriteLine(FormattableString.Invariant($"HeapBench summary mode={(directional?"directional":"off")} pairs={pairs} standard_mean_ms={aTotal/pairs:F3} fixed_mean_ms={bTotal/pairs:F3} speedup={aTotal/Math.Max(bTotal,1e-9):F3}"));
            }
        }
    }
}
