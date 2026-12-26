using System.Numerics;
using System.Text;
using GaussianSplat.Core;

internal static class PrefetchSmoke
{
    public static void Run()
    {
        static void Check(bool ok,string name) { if(!ok) throw new Exception("FAIL: "+name); Console.WriteLine("PASS: "+name); }
        // v0.1.7-dev4: current ranking protection, bounded reserve, opt-out and parity.
        {
            var gs=Enumerable.Range(0,40).Select(i=>Gaussian.Create(new Vector3(i<20?0:3,0,2),new Vector3(.02f),Quaternion.Identity,Vector4.One)).ToArray();
            var src=DynamicGaussianSource.FromModel(new GaussianModel(gs));
            var c=new ReferenceCamera("current",640,480,500,500,Vector3.Zero,Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ);
            var current=new SelectionCamera(c,.2,200,.1f);
            var future=current with {Camera=c with {Position=new Vector3(3,0,0)}};
            var q=new DynamicQuality(Budget:10,Margin:.15f,Retention:0,CostPenalty:0) {PrefetchEnabled=true};
            var prior=src.Select(current,q).SourceIds;
            var expected=src.Select(current,q,prior);
            var r=src.SelectPrefetch(current,future,q,prior);
            Check(r.SourceIds.Length==10&&r.PrefetchCount==1&&r.PrefetchCandidates==20&&r.PrefetchEvaluated==20,"prefetch bounded single reserve");
            Check(expected.SourceIds.Take(9).All(id=>r.SourceIds.Contains(id))&&r.SourceIds.Distinct().Count()==10&&r.SourceIds.SequenceEqual(r.SourceIds.OrderBy(id=>id)),"prefetch preserves current top 90 percent and sorted unique IDs");
            var no=src.SelectPrefetch(current,future,q with {PrefetchEnabled=false},prior);
            Check(no.SourceIds.SequenceEqual(expected.SourceIds)&&no.PrefetchEvaluated==0,"prefetch disabled exact baseline");
            Check(src.SelectPrefetch(current,current,q,prior).SourceIds.SequenceEqual(expected.SourceIds),"identical camera exact baseline");
            Check(src.SelectPrefetch(current,future,q).SourceIds.SequenceEqual(src.Select(current,q).SourceIds),"first selection baseline");
            var profiled=src.SelectPrefetch(current,future,q,prior,profile:new SelectionProfile());
            Check(profiled.SourceIds.SequenceEqual(r.SourceIds)&&profiled.PrefetchCount==r.PrefetchCount,"prefetch profile parity");
            var empty=current with {Camera=c with {Position=new Vector3(-30,0,0)}};
            Check(src.SelectPrefetch(empty,future,q,prior).SourceIds.Length==0,"future-only result cannot replace empty current result");
            using var cancelled=new CancellationTokenSource();cancelled.Cancel();bool caught=false;
            try{src.SelectPrefetch(current,future,q,prior,cancelled.Token);}catch(OperationCanceledException){caught=true;}
            Check(caught,"prefetch cancellation");
            var small=q with {Budget=9};Check(src.SelectPrefetch(current,future,small,prior).PrefetchCount==0,"small budget reserve rounds down");
            var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".json");
            try { q.Save(path);Check(DynamicQuality.Load(path)==q,"prefetch settings round trip");File.WriteAllText(path,"{}");Check(!DynamicQuality.Load(path).PrefetchEnabled,"legacy JSON opt-out"); }
            finally {File.Delete(path);}
        }

        // v0.1.7-dev5: asymmetric one-projection reserve; old dual-camera path unchanged.
        {
            var gs=Enumerable.Range(0,60).Select(i=>Gaussian.Create(new Vector3(i<20?0:i<40?1.95f:-1.95f,0,2),new Vector3(.02f),Quaternion.Identity,Vector4.One)).ToArray();
            var src=DynamicGaussianSource.FromModel(new GaussianModel(gs));
            var c=new ReferenceCamera("directional",640,480,500,500,Vector3.Zero,Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ);
            var current=new SelectionCamera(c,.2,200,.1f);
            var right=current with {Camera=c with {Forward=Vector3.Normalize(new Vector3(.5f,0,1))}};
            var left=current with {Camera=c with {Forward=Vector3.Normalize(new Vector3(-.5f,0,1))}};
            var down=c with {Forward=Vector3.Normalize(new Vector3(0,.5f,1))};
            var up=c with {Forward=Vector3.Normalize(new Vector3(0,-.5f,1))};
            var dm=DirectionalMargin.FromCameras(c,right.Camera);
            Check(dm.Right==.35*c.Width&&dm.Left==0&&dm.Top==0&&dm.Bottom==0,"directional right/cap");
            Check(DirectionalMargin.FromCameras(c,left.Camera).Left>0&&DirectionalMargin.FromCameras(c,down).Bottom>0&&DirectionalMargin.FromCameras(c,up).Top>0,"directional axis signs");
            Check(!DirectionalMargin.FromCameras(c,c with {Position=Vector3.One}).Active,"directional translation alone ignored");
            foreach(var cost in new[]{0f,1f})foreach(var retention in new[]{0f,.15f}) {
                var q=new DynamicQuality(Budget:10,Margin:.15f,Retention:retention,CostPenalty:cost){PrefetchEnabled=true};
                var prior=src.Select(current,q).SourceIds;
                var expected=src.Select(current,q,prior);
                var r=src.SelectDirectionalPrefetch(current,right,q,prior);
                var l=src.SelectDirectionalPrefetch(current,left,q,prior);
                Check(r.SourceIds.Length==10&&r.PrefetchCount==1&&r.PrefetchCandidates==20&&r.PrefetchEvaluated==0&&r.DirectionalEvaluated>=20,"single projection bounded right reserve");
                Check(r.SourceIds.Count(id=>id>=20&&id<40)==1&&l.SourceIds.Count(id=>id>=40)==1,"directional only predicted side");
                Check(expected.SourceIds.Take(9).All(id=>r.SourceIds.Contains(id))&&r.SourceIds.Distinct().Count()==10&&r.SourceIds.SequenceEqual(r.SourceIds.OrderBy(id=>id)),"directional preserves top 90 percent, unique sorted IDs");
                var off=src.SelectDirectionalPrefetch(current,right,q with {PrefetchEnabled=false},prior);
                Check(off.SourceIds.SequenceEqual(expected.SourceIds)&&off.DirectionalEvaluated==0,"directional OFF parity");
                Check(src.SelectDirectionalPrefetch(current,current,q,prior).SourceIds.SequenceEqual(expected.SourceIds),"directional stationary exact parity");
                Check(src.SelectDirectionalPrefetch(current,right,q).SourceIds.SequenceEqual(src.Select(current,q).SourceIds),"directional first frame baseline");
                var profiled=src.SelectDirectionalPrefetch(current,right,q,prior,profile:new SelectionProfile());
                Check(profiled.SourceIds.SequenceEqual(r.SourceIds)&&profiled.PrefetchCount==r.PrefetchCount,"directional profiling parity");
                var small=q with {Budget=9};Check(src.SelectDirectionalPrefetch(current,right,small,prior).SourceIds.SequenceEqual(src.Select(current,small,prior).SourceIds),"directional zero reserve parity");
                var filled=q with {Budget=50};var fill=src.SelectDirectionalPrefetch(current,right,filled,prior);
                Check(fill.PrefetchCount==5&&fill.SourceIds.Length==25&&Enumerable.Range(0,20).All(id=>fill.SourceIds.Contains(id)),"directional underfilled current retains all");
                var empty=current with {Camera=c with {Position=new Vector3(-30,0,0)}};
                Check(src.SelectDirectionalPrefetch(empty,right,q,prior).SourceIds.Length==0,"directional empty baseline cannot be replaced");
                using var cancel=new CancellationTokenSource();cancel.Cancel();bool caught=false;
                try{src.SelectDirectionalPrefetch(current,right,q,prior,cancel.Token);}catch(OperationCanceledException){caught=true;}
                Check(caught,"directional cancellation");
            }
            // Vary sizes, opacities and positions. A small nonzero forecast with no extra
            // visible candidates must preserve the entire original ID ranking, not just ties.
            var varied=Enumerable.Range(0,1024).Select(i=>Gaussian.Create(new Vector3((i%32-16)*.01f,(i/32-16)*.01f,2+(i%11)*.02f),new Vector3(.01f+(i%7)*.002f),Quaternion.Identity,new Vector4(1,1,1,.1f+(i%9)*.1f))).ToArray();
            var variedSource=DynamicGaussianSource.FromModel(new GaussianModel(varied));
            var vq=new DynamicQuality(Budget:100,Retention:.15f){PrefetchEnabled=true};var vp=variedSource.Select(current,vq).SourceIds;
            var v0=variedSource.Select(current,vq,vp);var v1=variedSource.SelectDirectionalPrefetch(current,right,vq,vp);
            Check(v0.EligibleCount==v1.EligibleCount&&v0.SourceIds.SequenceEqual(v1.SourceIds)&&v1.PrefetchCount==0,"directional no extra candidates exact non-tie ranking parity");
            var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".json");
            try {var q=new DynamicQuality(){PrefetchEnabled=true,DirectionalPrefetch=false};q.Save(path);Check(DynamicQuality.Load(path)==q,"dual camera setting round trip");File.WriteAllText(path,"{}");var legacy=DynamicQuality.Load(path);Check(!legacy.PrefetchEnabled&&legacy.DirectionalPrefetch,"legacy settings default OFF, directional when enabled");}
            finally{File.Delete(path);}
        }
    }
}
