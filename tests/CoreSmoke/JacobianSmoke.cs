using System.Numerics;
using System.Text;
using GaussianSplat.Core;

internal static class JacobianSmoke
{
    public static void Run()
    {
        static void Check(bool ok,string name) { if(!ok) throw new Exception("FAIL: "+name); Console.WriteLine("PASS: "+name); }
        // dev8: compare the new double-precision Jacobian rows against the dev7 Fast kernel.
        static bool SameSelection8(ViewSelectionResult a,ViewSelectionResult b)=>
            a.SourceIds.SequenceEqual(b.SourceIds)&&a.EligibleCount==b.EligibleCount&&a.PrefetchCount==b.PrefetchCount&&
            a.PrefetchCandidates==b.PrefetchCandidates&&a.PrefetchEvaluated==b.PrefetchEvaluated&&
            a.DirectionalEvaluated==b.DirectionalEvaluated&&a.DirectionalExtraProjected==b.DirectionalExtraProjected;
        {
            var rng=new Random(81708);
            float R(float lo,float hi)=>lo+(hi-lo)*(float)rng.NextDouble();
            var gs=Enumerable.Range(0,12000).Select(i=>Gaussian.Create(new Vector3(R(-8,8),R(-6,6),R(.01f,12)),
                new Vector3(R(.001f,.8f),R(.001f,.8f),R(.001f,.8f)),Quaternion.CreateFromYawPitchRoll(R(-3,3),R(-3,3),R(-3,3)),
                new Vector4(1,1,1,R(0,1)))).ToArray();
            var src=DynamicGaussianSource.FromModel(new GaussianModel(gs));
            SelectionCamera Cam(float yaw,float pitch,Vector3 position) {
                var q=Quaternion.CreateFromYawPitchRoll(yaw,pitch,.17f);
                return new(new ReferenceCamera("jacobian",640,480,510,465,position,
                    Vector3.Transform(Vector3.UnitX,q),Vector3.Transform(Vector3.UnitY,q),Vector3.Transform(Vector3.UnitZ,q)),.2,200,.1f);
            }
            var current=Cam(.23f,-.13f,new Vector3(.3f,-.2f,0));var future=Cam(.51f,-.21f,new Vector3(.4f,-.2f,0));
            foreach(bool fixedHeap in new[]{false,true})foreach(int budget in new[]{1,127,5000})
            foreach(float margin in new[]{0f,.15f,.5f})foreach(float radius in new[]{1f,2f,3f}) {
                var q=new DynamicQuality(Budget:budget,Radius:radius,Margin:margin,Retention:.15f,CostPenalty:1)
                    {FastSelection=true,DedicatedSelectionHeap=fixedHeap,PrefetchEnabled=true};
                var j=q with {JacobianSelection=true};var prior=src.Select(current,q).SourceIds;
                Check(SameSelection8(src.Select(current,q),src.Select(current,j)),"Jacobian initial selection parity");
                Check(SameSelection8(src.Select(current,q,prior),src.Select(current,j,prior)),"Jacobian stable selection parity");
                Check(SameSelection8(src.SelectProfiled(current,q,new SelectionProfile(),prior),src.SelectProfiled(current,j,new SelectionProfile(),prior)),"Jacobian profiled parity");
                Check(SameSelection8(src.SelectPrefetch(current,future,q,prior),src.SelectPrefetch(current,future,j,prior)),"Jacobian dual camera parity");
                Check(SameSelection8(src.SelectDirectionalPrefetch(current,future,q,prior),src.SelectDirectionalPrefetch(current,future,j,prior)),"Jacobian directional parity");
            }
            // Identical records must still be tied by source ID, even with rotated camera.
            var tie=Gaussian.Create(new Vector3(0,0,2),new Vector3(.01f),Quaternion.Identity,Vector4.One);
            var ties=DynamicGaussianSource.FromModel(new GaussianModel(Enumerable.Repeat(tie,257).ToArray()));
            foreach(bool fixedHeap in new[]{false,true}) {
                var q=new DynamicQuality(Budget:17,Retention:0,CostPenalty:0){JacobianSelection=true,DedicatedSelectionHeap=fixedHeap};
                Check(ties.Select(current,q).SourceIds.SequenceEqual(Enumerable.Range(0,17)),"Jacobian tie ID order");
                Check(SameSelection8(ties.Select(current,q),ties.Select(current,q with {FastSelection=true,JacobianSelection=false})),"Jacobian ties match Fast with old Fast flag unset");
            }
            // Exact clip limits, sigma cap and opacity thresholds with axis-aligned camera.
            var boundary= new SelectionCamera(new ReferenceCamera("boundary",640,480,500,500,Vector3.Zero,Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ),.2,200,.1f);
            var edge=new List<Gaussian>();
            foreach(float x in new[]{0f,1.28f,1.664f,-2.432f,3f})foreach(float z in new[]{.199999f,.2f,.200001f,2f,200f,200.001f})
            foreach(float sigma in new[]{.001f,.192f,.383999f,.384f,.384001f})foreach(float alpha in new[]{0f,1f/255,1f})
                edge.Add(Gaussian.Create(new Vector3(x,0,z),new Vector3(sigma),Quaternion.Identity,new Vector4(1,1,1,alpha)));
            var edges=DynamicGaussianSource.FromModel(new GaussianModel(edge.ToArray()));
            var eq=new DynamicQuality(Budget:edge.Count,CostPenalty:0){FastSelection=true};
            Check(SameSelection8(edges.Select(boundary,eq),edges.Select(boundary,eq with {JacobianSelection=true})),"Jacobian clip/guard/alpha parity");
            using var stop=new CancellationTokenSource();stop.Cancel();bool canceled=false;
            try{src.Select(current,new DynamicQuality(){JacobianSelection=true},token:stop.Token);}catch(OperationCanceledException){canceled=true;}
            Check(canceled,"Jacobian cancellation");
            var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".json");
            try {
                var q=new DynamicQuality(){FastSelection=true,JacobianSelection=true,DedicatedSelectionHeap=true};q.Save(path);
                Check(DynamicQuality.Load(path)==q&&DynamicQuality.Load(path).SelectionKernelName=="jacobian","Jacobian settings roundtrip");
                File.WriteAllText(path,"{\"FastSelection\":true}");Check(DynamicQuality.Load(path).SelectionKernelName=="fast","dev7 JSON retains Fast");
                File.WriteAllText(path,"{}");Check(DynamicQuality.Load(path).SelectionKernelName=="legacy","old JSON retains Legacy");
            }finally{File.Delete(path);}
        }
        // Paired selection-only A/B: same model, camera and prior IDs. Fixed heap in both arms.
        // Report mismatch counts before failing the optional real-model adoption gate.
        if(Environment.GetEnvironmentVariable("GSPLAT_DEV8_MODEL") is {Length:>0} bench8Path) {
            var src=DynamicGaussianSource.Load(bench8Path,size:2);
            var fast=new DynamicQuality(Budget:50000){FastSelection=true,DedicatedSelectionHeap=true,PrefetchEnabled=true};
            var jacobian=fast with {JacobianSelection=true};
            var cams=Enumerable.Range(0,12).Select(i=>{
                float a=i*MathF.PI/6;var pos=new Vector3(2.4f*MathF.Sin(a),.25f,2.4f*MathF.Cos(a));
                return src.CameraFor(Matrix4x4.Identity,new SelectionView(Matrix4x4.CreateLookAt(pos,Vector3.Zero,Vector3.UnitY),90,2160,1188));
            }).ToArray();
            int mismatches=0;
            foreach(string mode in new[]{"off","directional","dual"}) {
                var prior=src.Select(cams[0],fast).SourceIds;
                ViewSelectionResult Run(int i,DynamicQuality q,int[] before,out double ms) {
                    long start=System.Diagnostics.Stopwatch.GetTimestamp();
                    var r=mode=="directional"?src.SelectDirectionalPrefetch(cams[i],cams[(i+1)%cams.Length],q,before):
                        mode=="dual"?src.SelectPrefetch(cams[i],cams[(i+1)%cams.Length],q,before):src.Select(cams[i],q,before);
                    ms=System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;return r;
                }
                for(int i=0;i<2;i++){Run(i,fast,prior,out _);Run(i,jacobian,prior,out _);}
                double aTotal=0,bTotal=0;int pairs=0,modeMismatches=0;
                for(int round=0;round<2;round++)for(int i=0;i<cams.Length;i++) {
                    ViewSelectionResult a,b;double t0,t1;
                    if((round+i)%2==0){a=Run(i,fast,prior,out t0);b=Run(i,jacobian,prior,out t1);}
                    else{b=Run(i,jacobian,prior,out t1);a=Run(i,fast,prior,out t0);}
                    bool same=SameSelection8(a,b);if(!same){mismatches++;modeMismatches++;}
                    int onlyFast=same?0:a.SourceIds.Except(b.SourceIds).Count(),onlyJacobian=same?0:b.SourceIds.Except(a.SourceIds).Count();
                    Console.WriteLine(FormattableString.Invariant($"JacobianBench mode={mode} round={round} pair={i} parity={same} only_fast={onlyFast} only_jacobian={onlyJacobian} eligible_fast={a.EligibleCount} eligible_jacobian={b.EligibleCount} prefetched_fast={a.PrefetchCount} prefetched_jacobian={b.PrefetchCount} fast_ms={t0:F3} jacobian_ms={t1:F3} speedup={t0/Math.Max(t1,1e-9):F3}"));
                    aTotal+=t0;bTotal+=t1;pairs++;prior=a.SourceIds;
                }
                Console.WriteLine(FormattableString.Invariant($"JacobianBench summary mode={mode} pairs={pairs} mismatches={modeMismatches} fast_mean_ms={aTotal/pairs:F3} jacobian_mean_ms={bTotal/pairs:F3} speedup={aTotal/Math.Max(bTotal,1e-9):F3}"));
            }
            Check(mismatches==0,"paired Jacobian model exact selection parity");
        }
    }
}
