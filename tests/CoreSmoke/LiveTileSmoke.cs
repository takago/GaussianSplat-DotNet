using System.Numerics;
using GaussianSplat.Core;

internal static class LiveTileSmoke
{
    public static void Run() {
        static void Check(bool ok,string name){if(!ok)throw new Exception("FAIL: dev11 "+name);}
        var data=Enumerable.Range(0,60).Select(i=>Gaussian.Create(new Vector3(i<20?0:i<40?1.95f:-1.95f,0,2),new Vector3(.02f),Quaternion.Identity,Vector4.One)).ToArray();
        var source=DynamicGaussianSource.FromModel(new GaussianModel(data));
        var c=new ReferenceCamera("live",640,480,500,500,Vector3.Zero,Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ);
        var view=new SelectionCamera(c,.2,200,.1f);
        var right=view with {Camera=c with {Forward=Vector3.Normalize(new Vector3(.5f,0,1))}};
        var future=view with {Camera=c with {Position=new Vector3(1.95f,0,0)}};
        foreach(bool dedicated in new[]{false,true})foreach(bool jacobian in new[]{false,true}) {
            var q=DynamicQuality.ViewerDefaults(10) with {SceneSelection=SceneSelectionMode.CenterTileCoverageFineWeight2,DedicatedSelectionHeap=dedicated,JacobianSelection=jacobian};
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
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");
        try {
            var q=DynamicQuality.ViewerDefaults() with {SceneSelection=SceneSelectionMode.CenterTileCoverageFineWeight2,AdaptiveObjectSelection=true};
            q.Save(path);Check(DynamicQuality.Load(path)==q,"settings round trip");
            File.WriteAllText(path,"{}");var old=DynamicQuality.Load(path);Check(old.SceneSelection==SceneSelectionMode.ScreenArea&&!old.AdaptiveObjectSelection,"legacy defaults");
        }finally{File.Delete(path);}
        Console.WriteLine("PASS: dev11 live tile reserve, profile, cancellation, concurrent leases and compatibility");
    }
}
