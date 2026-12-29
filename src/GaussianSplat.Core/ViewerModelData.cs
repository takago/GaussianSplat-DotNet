using System.Numerics;

namespace GaussianSplat.Core;

public enum ViewerRenderMode { Auto, Fixed, Dynamic, Animated }

/// <summary>CPU-only viewer policy. Fixed means stable source IDs, not a frozen Screen Area selection.</summary>
public static class ViewerRenderPolicy
{
    public static bool IsGlb(string path)=>Path.GetExtension(path).Equals(".glb",StringComparison.OrdinalIgnoreCase);
    /// <summary>Default load policy for the unified viewer. GLB clip detection stays in Resolve.
    /// A manual override is a one-load option, not a global preset.</summary>
    public static ViewerRenderMode ForPlacement(string path,bool scene,ViewerRenderMode? manual=null) {
        if(IsGlb(path))return ViewerRenderMode.Auto;
        if(Path.GetExtension(path).ToLowerInvariant() is not (".ply" or ".splat" or ".spz"))throw new NotSupportedException("Expected PLY, SPLAT, SPZ or GLB.");
        if(manual.HasValue&&manual.Value is not (ViewerRenderMode.Auto or ViewerRenderMode.Fixed or ViewerRenderMode.Dynamic))
            throw new ArgumentException("Invalid manual rendering mode.",nameof(manual));
        return manual??(scene?ViewerRenderMode.Dynamic:ViewerRenderMode.Fixed);
    }
    public static ViewerRenderMode Resolve(string path,ViewerRenderMode requested,int count,int budget,bool animated=false) {
        if(count<=0||budget<=0||budget>DynamicQuality.MaxBudget)throw new ArgumentOutOfRangeException(nameof(budget));
        if(IsGlb(path)) {
            if(requested!=ViewerRenderMode.Auto)throw new NotSupportedException("GLB uses automatic static/animated selection.");
            return animated?ViewerRenderMode.Animated:ViewerRenderMode.Fixed;
        }
        if(Path.GetExtension(path).ToLowerInvariant() is not (".ply" or ".splat" or ".spz"))throw new NotSupportedException("Expected PLY, SPLAT, SPZ or GLB.");
        return requested switch {
            ViewerRenderMode.Auto=>count>budget?ViewerRenderMode.Dynamic:ViewerRenderMode.Fixed,
            ViewerRenderMode.Fixed=>ViewerRenderMode.Fixed,
            ViewerRenderMode.Dynamic=>ViewerRenderMode.Dynamic,
            _=>throw new NotSupportedException("PLY/SPLAT/SPZ cannot use node animation.")
        };
    }
    public static int[] FixedIds(int count,int budget) {
        if(count<=0||budget<=0)throw new ArgumentOutOfRangeException(nameof(budget));
        int n=Math.Min(count,budget);var ids=new int[n];
        for(int i=0;i<n;i++)ids[i]=(int)((long)i*count/n);
        return ids;
    }
}

/// <summary>Prepared model, independent of StereoKit. Create on a CPU worker, then hand off to the frame thread.
/// The GLB player is mutable and belongs exclusively to the receiving render session.</summary>
public sealed class ViewerModelData
{
    public ViewerRenderMode Mode {get;}
    public DynamicGaussianSource? Source {get;}
    public GaussianModel? Model {get;}
    public GltfScene? Scene {get;}
    public GltfPlayer? Player {get;}
    public ModelNormalization Normalization {get;}
    public Vector3 Minimum {get;}
    public Vector3 Maximum {get;}
    public int Count=>Source?.Count??Model!.Splats.Length;
    public int SourceCount=>Source?.SourceCount??Model!.SourceCount;
    public ObjectExperiment? Experiment {get;private init;}
    public ObjectSelectionMode? ObjectSelection {get;private init;}
    public int ValidCount {get;private init;}
    public double SelectionMilliseconds {get;private init;}
    public double ModelPrepareMilliseconds {get;private init;}
    public int SelectionEligible {get;private init;}
    public bool Linearize=>Scene==null||Scene.ColorSpace=="srgb_rec709_display";

    private ViewerModelData(ViewerRenderMode mode,DynamicGaussianSource? source,GaussianModel? model,GltfScene? scene,GltfPlayer? player,ModelNormalization norm,Vector3 lo,Vector3 hi) {
        Mode=mode;Source=source;Model=model;Scene=scene;Player=player;Normalization=norm;Minimum=lo;Maximum=hi;
    }
    public static ViewerModelData Load(string path,ViewerRenderMode requested,int budget,float size=.8f,bool flip=false,float trim=0,CancellationToken token=default) {
        return LoadInternal(path,requested,budget,size,flip,trim,token,null,null,null);
    }
    public static ViewerModelData LoadExperimental(string path,DynamicQuality quality,ObjectExperiment experiment,float size=.8f,bool flip=false,float trim=0,CancellationToken token=default) {
        ArgumentNullException.ThrowIfNull(experiment);quality.Validate();
        if(ViewerRenderPolicy.IsGlb(path))throw new NotSupportedException("Object experiment excludes GLB.");
        return LoadInternal(path,experiment.Mode==ObjectSelectionMode.Dynamic?ViewerRenderMode.Dynamic:ViewerRenderMode.Fixed,quality.Budget,size,flip,trim,token,experiment.Mode,quality,experiment);
    }
    // Unified Object: stable ranking, optional adaptive correction; all valid records when budget fits.
    public static ViewerModelData LoadObject(string path,DynamicQuality quality,float size=.8f,bool flip=false,float trim=0,CancellationToken token=default) {
        quality.Validate();
        if(ViewerRenderPolicy.IsGlb(path))return Load(path,ViewerRenderMode.Auto,quality.Budget,size,flip,trim,token);
        return LoadInternal(path,ViewerRenderMode.Fixed,quality.Budget,size,flip,trim,token,quality.AdaptiveObjectSelection?ObjectSelectionMode.LocalCoverageFineAdaptive:ObjectSelectionMode.SurfaceArea,quality,null);
    }
    private static ViewerModelData LoadInternal(string path,ViewerRenderMode requested,int budget,float size,bool flip,float trim,CancellationToken token,ObjectSelectionMode? selectionMode,DynamicQuality? quality,ObjectExperiment? experiment) {
        if(budget<=0||budget>DynamicQuality.MaxBudget||!float.IsFinite(size)||size<=0)throw new ArgumentOutOfRangeException();
        token.ThrowIfCancellationRequested();
        if(ViewerRenderPolicy.IsGlb(path)) {
            if(requested!=ViewerRenderMode.Auto)throw new NotSupportedException("GLB requires Auto mode.");
            var scene=GltfScene.Load(path,budget);token.ThrowIfCancellationRequested();
            var mode=ViewerRenderPolicy.Resolve(path,requested,scene.Model.SourceCount,budget,scene.Clips.Length>0);
            // Match the existing GltfPlayer rest-pose normalization exactly (3-sigma bounds).
            var raw=scene.CreatePlayer();var (a,b)=raw.Bounds();var e=b-a;
            var norm=new ModelNormalization(a*.5f+b*.5f,Math.Max(1e-7f,Math.Max(e.X,Math.Max(e.Y,e.Z))),size,flip);
            var player=scene.CreatePlayer(size,flip);var (lo,hi)=player.Bounds();
            if(!float.IsFinite(norm.Span)||!float.IsFinite(lo.LengthSquared())||!float.IsFinite(hi.LengthSquared()))throw new InvalidDataException("Invalid GLB bounds.");
            token.ThrowIfCancellationRequested();
            return new(mode,null,scene.Model,scene,player,norm,lo,hi);
        }
        var source=DynamicGaussianSource.Load(path,size,flip,trim,token);
        var chosen=ViewerRenderPolicy.Resolve(path,requested,source.Count,budget);
        if(chosen==ViewerRenderMode.Dynamic)return new(chosen,source,null,null,null,source.Normalization,source.Minimum,source.Maximum){Experiment=experiment,ObjectSelection=selectionMode,ValidCount=source.Count};
        var watch=System.Diagnostics.Stopwatch.StartNew();
        var selection=selectionMode is {} modeToSelect?ObjectSelectionPolicy.Select(source,modeToSelect,quality!,token:token):null;
        var ids=selection?.Ids??ViewerRenderPolicy.FixedIds(source.Count,budget);
        double selectionMs=watch.Elapsed.TotalMilliseconds;watch.Restart();
        var fixedModel=selectionMode is {} objectMode?source.CreateObjectModel(ids,objectMode,token):source.CreateModel(ids);
        token.ThrowIfCancellationRequested();
        return new(chosen,null,fixedModel,null,null,source.Normalization,source.Minimum,source.Maximum) {
            Experiment=experiment,ObjectSelection=selectionMode,ValidCount=source.Count,SelectionMilliseconds=selectionMs,ModelPrepareMilliseconds=watch.Elapsed.TotalMilliseconds,
            SelectionEligible=selection?.Eligible??source.Count};
    }
}
