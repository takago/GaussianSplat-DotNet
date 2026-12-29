using System.Numerics;

namespace GaussianSplat.Core;

/// <summary>Full eligible source in original coordinates; normalization is fixed at load. IDs index the retained CPU array.
/// Legacy offline SPLAT original-record IDs and selection are deliberately unchanged.</summary>
public sealed class DynamicGaussianSource
{
    public const int MaxRecords=2_097_152;
    private readonly GaussianModel model;
    // Experimental, source-owned immutable moments. Never allocated by the live path.
    private SceneSizeCorrection.Analysis? sceneAnalysis;
    public int Count=>model.Splats.Length;
    public int SourceCount=>model.SourceCount;
    public Vector3 Minimum { get; }
    public Vector3 Maximum { get; }
    public ModelNormalization Normalization { get; }
    public Matrix4x4 SourceToNormalized => Matrix4x4.CreateTranslation(-Normalization.Center) *
        Matrix4x4.CreateScale(Normalization.Sign * Normalization.Scale);
    private DynamicGaussianSource(GaussianModel model,float size,bool flip,float trim,CancellationToken token) {
        this.model=model;Normalization=ModelNormalization.Compute(model,size,flip,trim);
        Vector3 lo=new(float.PositiveInfinity),hi=new(float.NegativeInfinity);
        for(int i=0;i<Count;i++) {
            if((i&4095)==0)token.ThrowIfCancellationRequested();
            var center=Normalization.Point(model.Splats[i].Center);lo=Vector3.Min(lo,center);hi=Vector3.Max(hi,center);
        }
        Minimum=lo;Maximum=hi;
    }
    // Preserve the original camera transform and bounds; never re-fit reduced data.
    private DynamicGaussianSource(GaussianModel reduced,DynamicGaussianSource original) {
        model=reduced;Normalization=original.Normalization;Minimum=original.Minimum;Maximum=original.Maximum;
    }
    public DynamicGaussianSource MergeSceneExperiment(int percent,out SceneMergeStats stats,CancellationToken token=default,SceneMergePolicy policy=SceneMergePolicy.Legacy) {
        if(percent is not (75 or 50 or 25))throw new ArgumentOutOfRangeException(nameof(percent));
        var reduced=SceneGaussianMerge.Reduce(model,Math.Max(1,(int)Math.Ceiling(Count*percent/100.0)),policy,out stats,token);
        return new(reduced,this);
    }
    public static DynamicGaussianSource Load(string path,float size=.8f,bool flip=false,float trim=0,CancellationToken token=default) {
        using var s=File.OpenRead(path);
        var m=Path.GetExtension(path).ToLowerInvariant() switch {
            ".splat"=>GaussianLoader.ReadSplat(s,MaxRecords,GaussianSampling.Uniform,token,true),
            ".ply"=>GaussianLoader.ReadPly(s,MaxRecords,GaussianSampling.Uniform,token,true),
            ".spz"=>GaussianLoader.ReadSpz(s,MaxRecords,GaussianSampling.Uniform,token,true),
            _=>throw new NotSupportedException("Dynamic selection supports SPLAT, original 3DGS PLY and SPZ v4.")};
        return new(m,size,flip,trim,token);
    }
    public static DynamicGaussianSource FromModel(GaussianModel model,float size=.8f,bool flip=false,float trim=0,CancellationToken token=default) {
        if(model.Splats.Length>MaxRecords)throw new ArgumentException("Source exceeds record limit");
        return new(new GaussianModel((Gaussian[])model.Splats.Clone(),model.SourceCount),size,flip,trim,token);
    }
    /// <summary>Map the current head through the complete source-to-world transform.
    /// Optional captured intrinsics preserve the v0.1.4 depth range and motion threshold.
    /// Otherwise derive symmetric intrinsics and convert world clip distances to source units.</summary>
    public SelectionCamera CameraFor(Matrix4x4 modelToWorld, SelectionView view, ReferenceCamera? reference=null) {
        view.Validate();
        if(!Matrix4x4.Invert(SourceToNormalized*modelToWorld*view.View,out var eyeToSource))
            throw new ArgumentException("Invalid selection transform.");
        Vector3 Axis(Vector3 v)=>Vector3.Normalize(Vector3.TransformNormal(v,eyeToSource));
        var right=Axis(Vector3.UnitX);var down=Axis(-Vector3.UnitY);var forward=Axis(-Vector3.UnitZ);
        if(reference!=null)return new(reference with {Position=eyeToSource.Translation,Right=right,Down=down,Forward=forward},.2,200,.1f);
        float units=Vector3.TransformNormal(-Vector3.UnitZ,eyeToSource).Length();
        if(!float.IsFinite(units)||units<=0)throw new ArgumentException("Invalid model scale.");
        float focal=view.Height*.5f/MathF.Tan(view.VerticalFov*MathF.PI/360);
        return new(new ReferenceCamera("head",view.Width,view.Height,focal,focal,eyeToSource.Translation,right,down,forward),
            view.Near*(double)units,view.Far*(double)units,.05f*units);
    }
    public ViewSelectionResult Select(SelectionCamera view,DynamicQuality quality,int[]? previous=null,CancellationToken token=default) {
        quality.Validate();bool stable=previous is {Length:>0};
        return ScreenAreaSelector.SelectWithClip(model.Splats,view.Camera,quality.Budget,quality.Radius,.2,token,null,previous,
            stable?quality.Retention:0,stable?quality.Margin:0,quality.CostPenalty,view.Near,view.Far,fast:quality.FastSelection,dedicatedHeap:quality.DedicatedSelectionHeap,jacobian:quality.JacobianSelection,sceneMode:quality.SceneSelection);
    }
    /// <summary>Developer-only independent Scene capture; never invoked by the live renderer.</summary>
    public ViewSelectionResult SelectSceneExperiment(SelectionCamera view,DynamicQuality quality,SceneCoverageMode mode,CancellationToken token=default)
        => ScreenAreaSelector.SelectSceneExperiment(model.Splats,view,quality,mode,token);
    // Separate entry point keeps the existing Select signature and ranking intact.
    public ViewSelectionResult SelectProfiled(SelectionCamera view,DynamicQuality quality,SelectionProfile profile,int[]? previous=null,CancellationToken token=default) {
        ArgumentNullException.ThrowIfNull(profile);
        quality.Validate();bool stable=previous is {Length:>0};
        return ScreenAreaSelector.SelectWithClip(model.Splats,view.Camera,quality.Budget,quality.Radius,.2,token,null,previous,
            stable?quality.Retention:0,stable?quality.Margin:0,quality.CostPenalty,view.Near,view.Far,profile,fast:quality.FastSelection,dedicatedHeap:quality.DedicatedSelectionHeap,jacobian:quality.JacobianSelection,sceneMode:quality.SceneSelection);
    }
    /// <summary>One traversal; keep the current ranking and reserve at most a fraction for future-only candidates.</summary>
    public ViewSelectionResult SelectPrefetch(SelectionCamera current,SelectionCamera future,DynamicQuality quality,
        int[]? previous=null,CancellationToken token=default,SelectionProfile? profile=null) {
        quality.Validate();bool stable=previous is {Length:>0};
        if(!quality.PrefetchEnabled||!stable||quality.PrefetchFraction<=0)
            return profile==null?Select(current,quality,previous,token):SelectProfiled(current,quality,profile,previous,token);
        return ScreenAreaSelector.SelectWithClip(model.Splats,current.Camera,quality.Budget,quality.Radius,.2,token,null,previous,
            quality.Retention,quality.Margin,quality.CostPenalty,current.Near,current.Far,profile,future,quality.PrefetchFraction,fast:quality.FastSelection,dedicatedHeap:quality.DedicatedSelectionHeap,jacobian:quality.JacobianSelection,sceneMode:quality.SceneSelection);
    }
    /// <summary>Single-camera projection with an asymmetric additional margin. No parallax approximation.</summary>
    public ViewSelectionResult SelectDirectionalPrefetch(SelectionCamera current,SelectionCamera future,DynamicQuality quality,
        int[]? previous=null,CancellationToken token=default,SelectionProfile? profile=null) {
        quality.Validate();bool stable=previous is {Length:>0};
        var direction=DirectionalMargin.FromCameras(current.Camera,future.Camera);
        if(!quality.PrefetchEnabled||!stable||quality.PrefetchFraction<=0||!direction.Active)
            return profile==null?Select(current,quality,previous,token):SelectProfiled(current,quality,profile,previous,token);
        return ScreenAreaSelector.SelectWithClip(model.Splats,current.Camera,quality.Budget,quality.Radius,.2,token,null,previous,
            quality.Retention,quality.Margin,quality.CostPenalty,current.Near,current.Far,profile,null,quality.PrefetchFraction,direction,fast:quality.FastSelection,dedicatedHeap:quality.DedicatedSelectionHeap,jacobian:quality.JacobianSelection,sceneMode:quality.SceneSelection);
    }
    /// <summary>Deterministic top-K by the existing alpha * absolute determinant metric; IDs sorted in source order.</summary>
    public int[] ImportanceIds(int budget,bool dedicated=true,CancellationToken token=default)
        => RankedFixedIds(budget,ObjectSelectionMode.Importance,dedicated,token);
    /// <summary>View-independent, bounded top-K. Scores use original axes; uniform normalization cannot change ranking.</summary>
    internal int[] RankedFixedIds(int budget,ObjectSelectionMode mode,bool dedicated=true,CancellationToken token=default) {
        Func<Gaussian,double> score=mode switch {
            ObjectSelectionMode.Importance=>GaussianSelection.Importance,
            ObjectSelectionMode.ImportanceArea=>GaussianSelection.ImportanceArea,
            ObjectSelectionMode.SurfaceArea=>GaussianSelection.SurfaceArea,
            _=>throw new ArgumentOutOfRangeException(nameof(mode))
        };
        if(budget<1)throw new ArgumentOutOfRangeException(nameof(budget));
        token.ThrowIfCancellationRequested();
        if(Count<=budget)return ViewerRenderPolicy.FixedIds(Count,budget);
        var heap=new SelectionTopK(budget,dedicated);
        for(int i=0;i<Count;i++) {
            if((i&4095)==0)token.ThrowIfCancellationRequested();
            heap.Offer(i,score(model.Splats[i]));
        }
        var ids=new int[heap.Count];heap.CopyIds(ids,0);Array.Sort(ids);token.ThrowIfCancellationRequested();return ids;
    }
    internal int[] SpatialFixedIds(int budget,ObjectSelectionMode mode,bool dedicated,CancellationToken token)
        => SpatialObjectSelector.Select(model.Splats,budget,mode,dedicated,token);
    public GaussianModel CreateObjectModel(int[] ids,ObjectSelectionMode mode,CancellationToken token=default) {
        token.ThrowIfCancellationRequested();
        var result=CreateModel(ids);
        if(ids.Length<Count&&ObjectSizeCorrection.Enabled(mode))
            ObjectSizeCorrection.Apply(model.Splats,ids,result.Splats,mode,token);
        return result;
    }
    public GaussianModel CreateSceneExperimentModel(int[] ids,int eligible,SceneCoverageMode mode,SelectionCamera view,bool guard,out SceneScaleStats stats,CancellationToken token=default) {
        token.ThrowIfCancellationRequested();
        if(!Enum.IsDefined(mode)||eligible<ids.Length||eligible>Count)throw new ArgumentException("Invalid scene correction parameters.");
        var result=CreateModel(ids);
        stats=SceneSizeCorrection.Apply(model.Splats,ids,result.Splats,eligible,mode,view.Camera,guard,ref sceneAnalysis,token);
        return result;
    }
    public GaussianModel CreateModel(int[] ids) {
        var selected=new Gaussian[ids.Length];int last=-1;
        for(int i=0;i<ids.Length;i++) { int id=ids[i];if(id<=last||id>=Count)throw new ArgumentException("Invalid source IDs");var g=model.Splats[id];selected[i]=new(Normalization.Point(g.Center),Normalization.Axis(g.AxisX),Normalization.Axis(g.AxisY),Normalization.Axis(g.AxisZ),g.Rgba);last=id; }
        return new(selected,SourceCount);
    }
}
