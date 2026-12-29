using System.Numerics;
using GaussianSplat.Core;

internal static class LiveTileSmoke
{
    private static void CenterFirstChecks() {
        static void Check(bool ok,string msg){if(!ok)throw new Exception("FAIL: dev12 "+msg);}
        // Central candidates deliberately weaker than peripheral candidates.
        var data=Enumerable.Range(0,240).Select(i=>Gaussian.Create(
            new Vector3(i<120?0:1.05f,0,2),new Vector3(i<120?.015f:.06f),Quaternion.Identity,Vector4.One)).ToArray();
        var source=DynamicGaussianSource.FromModel(new GaussianModel(data));
        var c=new ReferenceCamera("center",640,480,500,500,Vector3.Zero,Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ);
        var view=new SelectionCamera(c,.2,200,.1f);
        foreach(var (mode,percent,experiment) in new[]{
            (SceneSelectionMode.CenterTileCoverageFineWeight2,0,SceneCoverageMode.LiveWeight2),
            (SceneSelectionMode.Weight4,0,SceneCoverageMode.LiveWeight4),(SceneSelectionMode.Weight8,0,SceneCoverageMode.LiveWeight8),
            (SceneSelectionMode.CenterFirst50,50,SceneCoverageMode.LiveCenterFirst50),
            (SceneSelectionMode.CenterFirst75,75,SceneCoverageMode.LiveCenterFirst75),
            (SceneSelectionMode.CenterFirst90,90,SceneCoverageMode.LiveCenterFirst90),
            (SceneSelectionMode.ProgressiveRoundedRect,0,SceneCoverageMode.LiveRoundedRect),
            (SceneSelectionMode.AdaptiveRoundedRect,0,SceneCoverageMode.LiveAdaptiveRoundedRect)}) {
            var q=DynamicQuality.ViewerDefaults(100) with {SceneSelection=mode,Margin=0,Retention=0};
            var r=source.Select(view,q);
            Check(r.SourceIds.Length==100&&r.SourceIds.SequenceEqual(r.SourceIds.Distinct().Order()),"budget/unique sorted");
            if(percent>0)Check(r.SourceIds.Count(i=>i<120)>=percent,"central quota");
            else if(mode==SceneSelectionMode.ProgressiveRoundedRect)Check(r.SourceIds.Count(i=>i<120)>=100,"rounded rect central preference");
            Check(r.SourceIds.SequenceEqual(source.SelectSceneExperiment(view,q,experiment).SourceIds),"static/live parity");
            Check(r.SourceIds.SequenceEqual(source.Select(view,q with {DedicatedSelectionHeap=false}).SourceIds),"heap parity");
            Check(source.Select(view,q with {Budget=300}).SourceIds.SequenceEqual(Enumerable.Range(0,240)),"full saturation");
            var few=DynamicGaussianSource.FromModel(new GaussianModel(data.Skip(110).ToArray()));
            var under=few.Select(view,q);
            Check(under.SourceIds.Length==100&&under.SourceIds.Count(i=>i<10)>=Math.Min(10,percent),"central shortfall recycled");
        }
        Console.WriteLine("PASS: dev12/dev13 center quotas, rounded-rect selection, shortfall, full saturation, heap/static parity");
    }
    private static void AdaptiveCoverageChecks() {
        static void Check(bool ok,string message){if(!ok)throw new Exception("FAIL: dev14 "+message);}
        var camera=new ReferenceCamera("adaptive",640,480,500,500,Vector3.Zero,Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ);
        var view=new SelectionCamera(camera,.2,200,.1f);
        // Many overlapping, opaque splats over the whole screen. Weight2 already
        // covers the center, so there must be no contraction or extra ranking.
        var data=(from y in Enumerable.Range(0,6) from x in Enumerable.Range(0,8)
            from repeat in Enumerable.Range(0,12)
            select Gaussian.Create(new Vector3((x-3.5f)*.32f,(y-2.5f)*.32f,2),new Vector3(.20f),Quaternion.Identity,Vector4.One)).ToArray();
        var source=DynamicGaussianSource.FromModel(new GaussianModel(data));
        var q=DynamicQuality.ViewerDefaults(480) with {SceneSelection=SceneSelectionMode.AdaptiveRoundedRect,Margin=0,Retention=0};
        var r=source.Select(view,q);var baseline=source.Select(view,q with {SceneSelection=SceneSelectionMode.CenterTileCoverageFineWeight2});
        Check(r.AdaptiveCoverage is {Decision:"Weight2",Evaluations:1},"adequate central coverage returns Weight2 immediately");
        Check(r.SourceIds.SequenceEqual(baseline.SourceIds),"adequate coverage preserves exact IDs");
        // Low-opacity tiny splats occupy only a tiny region. No policy can fill
        // the missing center, and contraction must not be mistaken for improvement.
        var sparse=DynamicGaussianSource.FromModel(new GaussianModel(data.Select(g=>Gaussian.Create(g.Center,new Vector3(.0001f),Quaternion.Identity,new Vector4(1,1,1,.02f))).ToArray()));
        r=sparse.Select(view,q);baseline=sparse.Select(view,q with {SceneSelection=SceneSelectionMode.CenterTileCoverageFineWeight2});
        Check(r.AdaptiveCoverage is {Decision:"Weight2",Evaluations:>=2},"no meaningful gain retains Weight2");
        Check(r.SourceIds.SequenceEqual(baseline.SourceIds),"no-gain exact IDs");
        Check(sparse.SelectSceneExperiment(view,q,SceneCoverageMode.LiveAdaptiveRoundedRect).SourceIds.SequenceEqual(r.SourceIds),"static/live adaptive parity");
        Check(sparse.Select(view,q with {DedicatedSelectionHeap=false}).SourceIds.SequenceEqual(r.SourceIds),"adaptive heap parity");
        Check(source.Select(view,q with {Budget=1000}).SourceIds.Length==data.Length,"adaptive full saturation bypass");
        Console.WriteLine("PASS: dev14 adaptive coverage adequate/no-gain fallbacks, IDs and heap/static parity");
    }
    public static void Run() {
        static void Check(bool ok,string name){if(!ok)throw new Exception("FAIL: dev11 "+name);}
        var data=Enumerable.Range(0,60).Select(i=>Gaussian.Create(new Vector3(i<20?0:i<40?1.95f:-1.95f,0,2),new Vector3(.02f),Quaternion.Identity,Vector4.One)).ToArray();
        var source=DynamicGaussianSource.FromModel(new GaussianModel(data));
        var c=new ReferenceCamera("live",640,480,500,500,Vector3.Zero,Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ);
        var view=new SelectionCamera(c,.2,200,.1f);
        var right=view with {Camera=c with {Forward=Vector3.Normalize(new Vector3(.5f,0,1))}};
        var future=view with {Camera=c with {Position=new Vector3(1.95f,0,0)}};
        foreach(var mode in Enum.GetValues<SceneSelectionMode>().Where(m=>m!=SceneSelectionMode.ScreenArea))foreach(bool dedicated in new[]{false,true})foreach(bool jacobian in new[]{false,true}) {
            var q=DynamicQuality.ViewerDefaults(10) with {SceneSelection=mode,DedicatedSelectionHeap=dedicated,JacobianSelection=jacobian};
            var prior=source.Select(view,q).SourceIds;
            var expected=source.Select(view,q,prior);
            var reduced=source.Select(view,q with {Budget=9},prior);
            var directional=source.SelectDirectionalPrefetch(view,right,q,prior);
            var dual=source.SelectPrefetch(view,future,q,prior);
            foreach(var r in new[]{directional,dual}) {
                Check(r.SourceIds.Length==10&&r.PrefetchCount==1&&r.SourceIds.SequenceEqual(r.SourceIds.Distinct().Order()),"budget, unique sorted IDs");
                Check(r.SourceIds.Where(i=>i<20).SequenceEqual(reduced.SourceIds),"current tile budget excludes future reserve");
                Check(r.SourceIds.Count(i=>i>=20&&i<40)==1,"correct reserve direction");
            }
            Check(source.SelectDirectionalPrefetch(view,right,q with {PrefetchEnabled=false},prior).SourceIds.SequenceEqual(expected.SourceIds),"disabled parity");
            Check(source.SelectPrefetch(view,view,q,prior).SourceIds.SequenceEqual(expected.SourceIds),"zero reserve parity");
            var profiled=source.SelectDirectionalPrefetch(view,right,q,prior,profile:new SelectionProfile());
            Check(profiled.SourceIds.SequenceEqual(directional.SourceIds),"profile parity");
            var empty=view with {Camera=c with {Position=new Vector3(-30,0,0)}};
            Check(source.SelectPrefetch(empty,future,q,prior).SourceIds.Length==0,"no future-only frame");
            var full=source.SelectDirectionalPrefetch(view,right,q with {Budget=50},prior);
            Check(full.PrefetchCount==5&&full.SourceIds.Length==25&&Enumerable.Range(0,20).All(i=>full.SourceIds.Contains(i)),"underfilled current preserved");
            try{source.Select(view,q,prior,new CancellationToken(true));throw new Exception("Missing cancellation");}catch(OperationCanceledException){}
            Parallel.For(0,8,_=>Check(source.Select(view,q,prior).SourceIds.SequenceEqual(expected.SourceIds),"parallel pooled lease isolation"));
        }
        CenterFirstChecks();
        AdaptiveCoverageChecks();
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");
        try {
            var q=DynamicQuality.ViewerDefaults() with {SceneSelection=SceneSelectionMode.CenterTileCoverageFineWeight2,AdaptiveObjectSelection=true};
            q.Save(path);Check(DynamicQuality.Load(path)==q,"settings round trip");
            File.WriteAllText(path,"{}");var old=DynamicQuality.Load(path);Check(old.SceneSelection==SceneSelectionMode.ScreenArea&&!old.AdaptiveObjectSelection,"legacy defaults");
        }finally{File.Delete(path);}
        Console.WriteLine("PASS: dev11 live tile reserve, profile, cancellation, concurrent leases and compatibility");
    }
}
