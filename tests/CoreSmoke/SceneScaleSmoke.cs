using System.Numerics;
using GaussianSplat.Core;

internal static class SceneScaleSmoke
{
    public static void Run() {
        static void Check(bool ok,string name) {if(!ok)throw new Exception("FAIL: Scene scale "+name);}
        var camera=new ReferenceCamera("plane",1280,800,640,640,Vector3.Zero,Vector3.UnitX,-Vector3.UnitY,-Vector3.UnitZ);
        var view=new SelectionCamera(camera,.05,200,.05f);
        // Uniform plane with a thin normal (Z). Fine grid cells have neighbors.
        var data=Enumerable.Range(0,400).Select(i=>Gaussian.Create(new((i%20)*.01f-.1f,(i/20)*.01f-.1f,-2),new(.01f,.01f,.001f),Quaternion.Identity,Vector4.One)).ToArray();
        var source=DynamicGaussianSource.FromModel(new GaussianModel(data));
        var modes=new[]{(SceneCoverageMode.Dynamic,SceneCoverageMode.DynamicAdaptive),(SceneCoverageMode.CenterTileCoverageFineFast,SceneCoverageMode.TileFineAdaptive),(SceneCoverageMode.CenterTileCoverageFineWeight2,SceneCoverageMode.TileWeight2Adaptive),(SceneCoverageMode.CenterTileCoverageFineWeight2,SceneCoverageMode.TileWeight2Tangential),(SceneCoverageMode.CenterTileCoverageFineWeight2,SceneCoverageMode.TileWeight2Structure)};
        foreach(var (baseMode,mode) in modes) {
            var q=DynamicQuality.ViewerDefaults(100);
            var a=source.SelectSceneExperiment(view,q,baseMode);var b=source.SelectSceneExperiment(view,q,mode);
            Check(a.SourceIds.SequenceEqual(b.SourceIds)&&a.EligibleCount==b.EligibleCount,"ID parity "+mode);
            var plain=source.CreateModel(b.SourceIds);var scaled=source.CreateSceneExperimentModel(b.SourceIds,b.EligibleCount,mode,view,true,out var stats);
            var repeat=source.CreateSceneExperimentModel(b.SourceIds,b.EligibleCount,mode,view,true,out _);
            Check(scaled.Splats.SequenceEqual(repeat.Splats)&&source.CreateModel(b.SourceIds).Splats.SequenceEqual(plain.Splats),"determinism/source immutability");
            Check(stats.MeanScale>=1&&stats.MaxScale<=2&&stats.AreaRatio>=1-1e-6,"bounded scale");
            for(int i=0;i<plain.Splats.Length;i++) {
                var x=plain.Splats[i];var y=scaled.Splats[i];
                Check(x.Center==y.Center&&x.Rgba==y.Rgba,"center and color unchanged");
                if(mode is SceneCoverageMode.TileWeight2Tangential or SceneCoverageMode.TileWeight2Structure)Check(x.AxisZ==y.AxisZ,"normal unchanged");
            }
            var full=source.SelectSceneExperiment(view,q with {Budget=400},mode);
            var all=source.CreateSceneExperimentModel(full.SourceIds,full.EligibleCount,mode,view,true,out var sat);
            Check(sat.Expanded==0&&all.Splats.SequenceEqual(source.CreateModel(full.SourceIds).Splats),"saturation unchanged");
        }
        // Dense, co-located clusters with a remote anchor give robust local area deficit.
        var dense=Enumerable.Range(0,100).Select(i=>Gaussian.Create(new(i%10*.001f,i/10*.001f,-2),new(.01f,.01f,.001f),Quaternion.Identity,Vector4.One)).Append(Gaussian.Create(new(1,1,-2),new(.01f),Quaternion.Identity,Vector4.One)).ToArray();
        var src=DynamicGaussianSource.FromModel(new GaussianModel(dense));
        var ids=new[]{0,10,20,30,40,50,60,70,80,90};
        var p=src.CreateModel(ids);var s=src.CreateSceneExperimentModel(ids,101,SceneCoverageMode.TileWeight2Adaptive,view,false,out var info);
        Check(info.Expanded==ids.Length&&info.MaxScale==2&&s.Splats[0].AxisX==2*p.Splats[0].AxisX,"density deficit expands");
        var tangent=src.CreateSceneExperimentModel(ids,101,SceneCoverageMode.TileWeight2Structure,view,false,out var st);
        Check(st.Expanded>0&&st.MaxScale<=1.5&&tangent.Splats[0].AxisZ==p.Splats[0].AxisZ,"planar gate and thickness");
        var softModes=new[]{SceneCoverageMode.TileWeight2Soft125,SceneCoverageMode.TileWeight2Soft150,SceneCoverageMode.TileWeight2Soft175,SceneCoverageMode.TileWeight2Relaxed150};
        var caps=new[]{1.25,1.5,1.75,1.5};
        var cold=DynamicGaussianSource.FromModel(new GaussianModel(dense));
        for(int i=0;i<softModes.Length;i++) {
            var selected=cold.SelectSceneExperiment(view,DynamicQuality.ViewerDefaults(10),softModes[i]);
            var control=cold.SelectSceneExperiment(view,DynamicQuality.ViewerDefaults(10),SceneCoverageMode.CenterTileCoverageFineWeight2);
            Check(selected.SourceIds.SequenceEqual(control.SourceIds)&&selected.EligibleCount==control.EligibleCount,"soft selection parity");
            var a=cold.CreateSceneExperimentModel(ids,101,softModes[i],view,false,out var sa);
            var b=cold.CreateSceneExperimentModel(ids,101,softModes[i],view,false,out var sb);
            Check(sa.CacheHit==(i>0)&&sb.CacheHit&&a.Splats.SequenceEqual(b.Splats),"cold/warm exact parity");
            Check(sa.Expanded==ids.Length&&sa.MaxScale>1&&sa.MaxScale<=caps[i]+1e-6,"soft cap");
            Check(sa.ProjectedAreaRatio>1&&sa.ProjectedAreaRatio<=caps[i]*caps[i]+1e-6,"projected area bound");
            Check(a.Splats[0].AxisZ==p.Splats[0].AxisZ,"soft thickness preserved");
            var other=Enumerable.Range(1,10).Select(j=>j*9).ToArray();
            var changed=cold.CreateSceneExperimentModel(other,101,softModes[i],view,true,out var sc);
            var fresh=DynamicGaussianSource.FromModel(new GaussianModel(dense));
            var independent=fresh.CreateSceneExperimentModel(other,101,softModes[i],view,true,out var sd);
            Check(sc.CacheHit&&!sd.CacheHit&&changed.Splats.SequenceEqual(independent.Splats),"cache independent of selection");
            Check(cold.CreateModel(ids).Splats.SequenceEqual(p.Splats),"source unmodified");
        }
        var mixed=dense.Select((g,i)=>g with {Rgba=i%2==0?Vector4.One:new Vector4(0,0,0,1)}).ToArray();
        var mixedSource=DynamicGaussianSource.FromModel(new GaussianModel(mixed));
        mixedSource.CreateSceneExperimentModel(ids,101,SceneCoverageMode.TileWeight2Structure,view,false,out var mixedStats);
        Check(mixedStats.Expanded==0,"color boundary rejected");
        foreach(var mode in softModes) {
            mixedSource.CreateSceneExperimentModel(ids,101,mode,view,false,out var sm);
            Check(sm.Expanded==0,"soft color boundary rejected");
        }
        // Two short axes indicate a line, not a planar splat.
        var line=DynamicGaussianSource.FromModel(new GaussianModel(dense.Select(g=>g with {AxisY=new Vector3(0,.001f,0)}).ToArray()));
        line.CreateSceneExperimentModel(ids,101,SceneCoverageMode.TileWeight2Relaxed150,view,false,out var ls);
        Check(ls.Expanded==0,"line shape rejected");
        var oversized=dense.Select(g=>g with {AxisX=new Vector3(.49f,0,0),AxisY=new Vector3(0,.49f,0)}).ToArray();
        var large=DynamicGaussianSource.FromModel(new GaussianModel(oversized));
        large.CreateSceneExperimentModel(ids,101,SceneCoverageMode.TileWeight2Adaptive,view,true,out var guarded);
        Check(guarded.GuardLimited==ids.Length&&guarded.MaxScale<1.02,"projected guard limits growth");
        using var canceled=new CancellationTokenSource();canceled.Cancel();
        try{src.CreateSceneExperimentModel(ids,101,SceneCoverageMode.TileWeight2Adaptive,view,true,out _,canceled.Token);throw new Exception("missing cancellation");}catch(OperationCanceledException){}
        Console.WriteLine("PASS: Scene scale selection parity, geometry/color invariants, local deficit, planar/color gate, guard and saturation");
    }
}
