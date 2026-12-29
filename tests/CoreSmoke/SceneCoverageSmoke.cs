using System.Numerics;
using GaussianSplat.Core;

internal static class SceneCoverageSmoke
{
    public static void Run() {
        static void Check(bool ok,string label) {if(!ok)throw new Exception("FAIL: Scene coverage "+label);}
        var camera=new ReferenceCamera("scene",1280,800,640,640,Vector3.Zero,Vector3.UnitX,-Vector3.UnitY,-Vector3.UnitZ);
        var view=new SelectionCamera(camera,.05,200,.05f);
        // Large splats concentrated at the edge; smaller ones in the center.
        var data=Enumerable.Range(0,200).Select(i=>Gaussian.Create(new Vector3(i < 160 ? 1.4f : 0,i%4*.01f,-2),new Vector3(i < 160 ? .03f : .01f),Quaternion.Identity,Vector4.One)).ToArray();
        var src=DynamicGaussianSource.FromModel(new GaussianModel(data));
        var q=DynamicQuality.ViewerDefaults(40);
        var baseline=src.Select(view,q);
        Check(baseline.SourceIds.SequenceEqual(src.SelectSceneExperiment(view,q,SceneCoverageMode.Dynamic).SourceIds),"baseline parity");
        Check(src.Select(view,q with {CostPenalty=0}).SourceIds.SequenceEqual(src.SelectSceneExperiment(view,q,SceneCoverageMode.CostZero).SourceIds),"cost zero parity");
        Check(src.Select(view,q with {CostPenalty=4}).SourceIds.SequenceEqual(src.SelectSceneExperiment(view,q,SceneCoverageMode.CostHigh).SourceIds),"cost high parity");
        foreach(var mode in Enum.GetValues<SceneCoverageMode>()) {
            var r=src.SelectSceneExperiment(view,q,mode);var repeat=src.SelectSceneExperiment(view,q,mode);
            Check(r.EligibleCount==baseline.EligibleCount&&r.SourceIds.Length==40&&r.SourceIds.SequenceEqual(r.SourceIds.Distinct().Order())&&r.SourceIds.SequenceEqual(repeat.SourceIds),$"{mode} count, order, determinism");
            Check(src.SelectSceneExperiment(view,q with {Budget=300},mode).SourceIds.Length==r.EligibleCount,$"{mode} saturation");
            var away=view with {Camera=camera with {Forward=Vector3.UnitZ,Right=-Vector3.UnitX}};
            Check(src.SelectSceneExperiment(away,q,mode).SourceIds.Length==0,$"{mode} empty view");
            using var cancel=new CancellationTokenSource();cancel.Cancel();
            try{src.SelectSceneExperiment(view,q,mode,cancel.Token);throw new Exception("Missing cancellation");}catch(OperationCanceledException){}
        }
        var tile=src.SelectSceneExperiment(view,q,SceneCoverageMode.TileCoverage);
        Check(tile.SourceIds.Count(i=>i>=160)>baseline.SourceIds.Count(i=>i>=160),"quota spreads to central tile");
        // Compare the new bounded heaps to the exact dev5 full-sort control,
        // including equal scores, nonuniform tile populations, tiny budgets,
        // rejected candidates, both heap implementations and saturated views.
        var random=new Random(62023);
        for(int trial=0;trial<12;trial++) {
            int n=trial==0?37:2000;
            var sample=Enumerable.Range(0,n).Select(i=> {
                float x=i%5==0?0:(float)(random.NextDouble()*6-3);
                float y=i%5==0?0:(float)(random.NextDouble()*4-2);
                float z=i%5==0?-2:(float)(-random.NextDouble()*5-.01);
                if(i%17==0)z=1;
                float sigma=i%5==0?.02f:.002f+(i%9)*.005f;
                return Gaussian.Create(new(x,y,z),new(sigma),Quaternion.Identity,new(1,1,1,i%19==0?0:1));
            }).ToArray();
            var source=DynamicGaussianSource.FromModel(new GaussianModel(sample));
            foreach(bool dedicated in new[]{false,true})foreach(int budget in new[]{1,2,3,17,128,500,n+1}) {
                var quality=q with {Budget=budget,DedicatedSelectionHeap=dedicated};
                var old=source.SelectSceneExperiment(view,quality,SceneCoverageMode.CenterTileCoverageFine);
                var fast=source.SelectSceneExperiment(view,quality,SceneCoverageMode.CenterTileCoverageFineFast);
                Check(old.EligibleCount==fast.EligibleCount&&old.SourceIds.SequenceEqual(fast.SourceIds),$"exact fast quota parity trial={trial} budget={budget} heap={dedicated}");
                var weight2=source.SelectSceneExperiment(view,quality,SceneCoverageMode.CenterTileCoverageFineWeight2);
                var reference=source.SelectSceneExperiment(view,quality,SceneCoverageMode.CenterTileCoverageFineWeight2Reference);
                var live=source.Select(view,quality with {SceneSelection=SceneSelectionMode.CenterTileCoverageFineWeight2});
                Check(weight2.EligibleCount==reference.EligibleCount&&weight2.SourceIds.SequenceEqual(reference.SourceIds),"Weight2 full-sort parity");
                Check(live.EligibleCount==weight2.EligibleCount&&live.SourceIds.SequenceEqual(weight2.SourceIds),"live Weight2 static parity");
            }
        }
        Console.WriteLine("PASS: 168 comparisons each: dev5/fast tile, Weight2 full-sort/fast, static/live Weight2");
        Console.WriteLine("PASS: Scene coverage baseline parity, cost, quota spread, count, order, saturation, cancellation");
    }
}
