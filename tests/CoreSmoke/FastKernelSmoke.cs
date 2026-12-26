using System.Numerics;
using System.Text;
using GaussianSplat.Core;

internal static class FastKernelSmoke
{
    public static void Run()
    {
        static void Check(bool ok,string name) { if(!ok) throw new Exception("FAIL: "+name); Console.WriteLine("PASS: "+name); }
        // v0.1.7-dev6: same source, camera, prior IDs, reserve and score ordering for both kernels.
        {
            var rng=new Random(80617);
            float R(float low,float high)=>low+(high-low)*(float)rng.NextDouble();
            var gs=Enumerable.Range(0,16000).Select(i=>Gaussian.Create(new Vector3(R(-8,8),R(-6,6),R(.01f,12)),
                new Vector3(R(.001f,.8f),R(.001f,.8f),R(.001f,.8f)),Quaternion.CreateFromYawPitchRoll(R(-3,3),R(-3,3),R(-3,3)),
                new Vector4(1,1,1,R(0,1)))).ToList();
            // Ties, near/far, cap and conservative center boundary fixtures.
            foreach(float x in new[]{0f,1.28f,1.664f,2.432f,-2.432f,3f})
            foreach(float z in new[]{.199999f,.2f,.200001f,2f,199.999f,200f,200.001f})
            foreach(float sigma in new[]{.001f,.192f,.383999f,.384f,.384001f})
                gs.Add(Gaussian.Create(new Vector3(x,0,z),new Vector3(sigma),Quaternion.Identity,Vector4.One));
            gs.AddRange(Enumerable.Repeat(Gaussian.Create(new Vector3(0,0,2),new Vector3(.01f),Quaternion.Identity,Vector4.One),100));
            var src=DynamicGaussianSource.FromModel(new GaussianModel(gs.ToArray()));
            var c=new ReferenceCamera("fast parity",640,480,500,500,Vector3.Zero,Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ);
            var current=new SelectionCamera(c,.2,200,.1f);
            var future=current with {Camera=c with {Forward=Vector3.Normalize(new Vector3(.4f,-.1f,1)),Position=new Vector3(.1f,0,0)}};
            void Same(ViewSelectionResult a,ViewSelectionResult b,string what) {
                Check(a.SourceIds.SequenceEqual(b.SourceIds)&&a.EligibleCount==b.EligibleCount&&a.PrefetchCount==b.PrefetchCount&&
                    a.PrefetchCandidates==b.PrefetchCandidates&&a.PrefetchEvaluated==b.PrefetchEvaluated&&a.DirectionalEvaluated==b.DirectionalEvaluated&&
                    a.DirectionalExtraProjected==b.DirectionalExtraProjected,"fast parity: "+what);
            }
            foreach(int budget in new[]{1,127,5000})foreach(float margin in new[]{0f,.15f,.5f})foreach(float radius in new[]{1f,2f,3f}) {
                var q=new DynamicQuality(Budget:budget,Radius:radius,Margin:margin,Retention:.15f,CostPenalty:1){PrefetchEnabled=true};
                var f=q with {FastSelection=true};var prior=src.Select(current,q).SourceIds;
                Same(src.Select(current,q,prior),src.Select(current,f,prior),"baseline");
                Same(src.SelectProfiled(current,q,new SelectionProfile(),prior),src.SelectProfiled(current,f,new SelectionProfile(),prior),"profiled");
                Same(src.SelectPrefetch(current,future,q,prior),src.SelectPrefetch(current,future,f,prior),"dual");
                Same(src.SelectDirectionalPrefetch(current,future,q,prior),src.SelectDirectionalPrefetch(current,future,f,prior),"directional");
                foreach(var control in new[]{q,f}) {
                    var fixedHeap=control with {DedicatedSelectionHeap=true};
                    Same(src.Select(current,control,prior),src.Select(current,fixedHeap,prior),"heap baseline");
                    var hp0=new SelectionProfile();var hp1=new SelectionProfile();
                    Same(src.SelectProfiled(current,control,hp0,prior),src.SelectProfiled(current,fixedHeap,hp1,prior),"heap profiled");
                    Check(hp0.HeapInserted==hp1.HeapInserted&&hp0.HeapReplaced==hp1.HeapReplaced,"heap operation counts");
                    Same(src.SelectPrefetch(current,future,control,prior),src.SelectPrefetch(current,future,fixedHeap,prior),"heap dual");
                    Same(src.SelectDirectionalPrefetch(current,future,control,prior),src.SelectDirectionalPrefetch(current,future,fixedHeap,prior),"heap directional");
                }
            }
            using var cancel=new CancellationTokenSource();cancel.Cancel();bool caught=false;
            try{src.Select(current,new DynamicQuality(){FastSelection=true},token:cancel.Token);}catch(OperationCanceledException){caught=true;}
            Check(caught,"fast cancellation");
            var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".json");
            try{var q=new DynamicQuality(){FastSelection=true};q.Save(path);Check(DynamicQuality.Load(path)==q,"fast settings roundtrip");File.WriteAllText(path,"{}");Check(!DynamicQuality.Load(path).FastSelection,"legacy JSON uses legacy kernel");}finally{File.Delete(path);}
        }
        // Optional paired CPU benchmark: same cameras and prior IDs, alternating execution order.
        // Excludes loading, model construction, GPU upload, XR and diagnostic profiling.
        if(Environment.GetEnvironmentVariable("GSPLAT_DEV6_MODEL") is {Length:>0} bench6Path) {
            var src=DynamicGaussianSource.Load(bench6Path,size:2);
            var q=new DynamicQuality(Budget:50000){PrefetchEnabled=true};var f=q with {FastSelection=true};
            var cams=Enumerable.Range(0,12).Select(i=>{
                float a=i*MathF.PI/6;var pos=new Vector3(2.4f*MathF.Sin(a),.25f,2.4f*MathF.Cos(a));
                return src.CameraFor(Matrix4x4.Identity,new SelectionView(Matrix4x4.CreateLookAt(pos,Vector3.Zero,Vector3.UnitY),90,2160,1188));
            }).ToArray();
            var prior=src.Select(cams[0],q).SourceIds;
            // Warm up both code paths before timing.
            src.SelectDirectionalPrefetch(cams[0],cams[1],q,prior);src.SelectDirectionalPrefetch(cams[0],cams[1],f,prior);
            double legacy=0,fast=0;int pairs=0;
            for(int i=0;i<cams.Length;i++) {
                var c=cams[i];var p=cams[(i+1)%cams.Length];
                var before=prior;
                ViewSelectionResult Run(DynamicQuality quality,out double ms) {
                    long start=System.Diagnostics.Stopwatch.GetTimestamp();var r=src.SelectDirectionalPrefetch(c,p,quality,before);
                    ms=System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;return r;
                }
                ViewSelectionResult a,b;double t0,t1;
                if(i%2==0){a=Run(q,out t0);b=Run(f,out t1);}else{b=Run(f,out t1);a=Run(q,out t0);}
                Check(a.SourceIds.SequenceEqual(b.SourceIds)&&a.EligibleCount==b.EligibleCount&&a.PrefetchCount==b.PrefetchCount&&a.PrefetchCandidates==b.PrefetchCandidates,"paired model benchmark parity");
                Console.WriteLine(FormattableString.Invariant($"KernelBench pair={i} eligible={a.EligibleCount} prefetched={a.PrefetchCount} legacy_ms={t0:F3} fast_ms={t1:F3}"));
                legacy+=t0;fast+=t1;pairs++;prior=a.SourceIds;
            }
            Console.WriteLine(FormattableString.Invariant($"KernelBench summary pairs={pairs} legacy_mean_ms={legacy/pairs:F3} fast_mean_ms={fast/pairs:F3} speedup={legacy/fast:F3}"));
        }
    }
}
