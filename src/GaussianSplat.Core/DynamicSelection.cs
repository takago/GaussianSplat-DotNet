using System.Numerics;
using System.Text.Json;

namespace GaussianSplat.Core;

/// <summary>Single symmetric selection camera in host world coordinates. Not an XR eye projection.</summary>
public readonly record struct SelectionView(Matrix4x4 View, float VerticalFov, int Width, int Height,
    float Near = .05f, float Far = 200f)
{
    public void Validate() {
        if(Width<=0||Height<=0||!float.IsFinite(VerticalFov)||VerticalFov<=0||VerticalFov>=180||
            !float.IsFinite(Near)||!float.IsFinite(Far)||Near<=0||Far<=Near||
            !Matrix4x4.Invert(View,out var inverse)||!float.IsFinite(inverse.GetDeterminant()))
            throw new ArgumentException("Invalid selection view.");
    }
}

/// <summary>Screen Area input in original model units, including the movement threshold.</summary>
public readonly record struct SelectionCamera(ReferenceCamera Camera,double Near,double Far,float MoveThreshold)
{
    public bool ChangedFrom(SelectionCamera old) =>
        Camera.Width!=old.Camera.Width||Camera.Height!=old.Camera.Height||Camera.Fx!=old.Camera.Fx||Camera.Fy!=old.Camera.Fy||
        Math.Abs(Near-old.Near)>1e-6*Math.Max(Near,old.Near)||Math.Abs(Far-old.Far)>1e-6*Math.Max(Far,old.Far)||
        Vector3.DistanceSquared(Camera.Position,old.Camera.Position)>=MoveThreshold*MoveThreshold||
        Vector3.Dot(Camera.Forward,old.Camera.Forward)<=.9961947f||Vector3.Dot(Camera.Right,old.Camera.Right)<=.9961947f;
    public float AngleFrom(SelectionCamera old)=>Math.Max(LiveViewTransform.AngleDegrees(Camera.Forward,old.Camera.Forward),
        LiveViewTransform.AngleDegrees(Camera.Right,old.Camera.Right));
}

public sealed record DynamicQuality(int Budget=50000, float Radius=2, float IntervalSeconds=.2f,
    float Retention=.15f, float Margin=.15f, float CostPenalty=1, float RenderScale=.75f,
    bool TightBounds=true, bool StaticShader=true, bool Enabled=true, int SchemaVersion=1)
{
    // Opt-in to preserve the v0.1.6 library and saved-settings defaults.
    public bool PrefetchEnabled {get;init;}
    // Directional is preferred when prefetch is enabled. Library/old JSON default remains OFF.
    public bool DirectionalPrefetch {get;init;}=true;
    public float PrefetchFraction {get;init;}=.10f;
    public float PredictionGain {get;init;}=.75f;
    public bool ProfileSelection {get;init;}
    // Old JSON and library callers retain the legacy kernel.
    public bool FastSelection {get;init;}
    // Jacobian row reuse; takes precedence over FastSelection.
    public bool JacobianSelection {get;init;}
    [System.Text.Json.Serialization.JsonIgnore]
    public string SelectionKernelName=>JacobianSelection?"jacobian":FastSelection?"fast":"legacy";
    // Independent of the projection kernel; old settings retain the standard queue.
    public bool DedicatedSelectionHeap {get;init;}
    /// <summary>Recommended new viewer preset; explicit library defaults and saved JSON are unchanged.</summary>
    public static DynamicQuality ViewerDefaults(int budget=50000,float renderScale=.75f)=>
        new DynamicQuality(Budget:budget,RenderScale:renderScale) {
            PrefetchEnabled=true,DirectionalPrefetch=true,FastSelection=true,JacobianSelection=true,
            DedicatedSelectionHeap=true,ProfileSelection=false
        };
    public const int MaxBudget=300000;
    public void Validate() {
        static bool In(float v,float a,float b)=>float.IsFinite(v)&&v>=a&&v<=b;
        if(SchemaVersion!=1||Budget<1||Budget>MaxBudget||!In(Radius,1,3)||!In(IntervalSeconds,.2f,3)||
            !In(Retention,0,1)||!In(Margin,0,.5f)||!In(CostPenalty,0,4)||!In(RenderScale,.5f,1)||
            !In(PrefetchFraction,0,.10f)||!In(PredictionGain,0,1))
            throw new ArgumentException("Invalid dynamic quality settings.");
    }
    public static DynamicQuality Load(string path) {
        var q=JsonSerializer.Deserialize<DynamicQuality>(File.ReadAllText(path))??throw new InvalidDataException("Empty settings");q.Validate();return q;
    }
    public void Save(string path) {
        Validate();path=Path.GetFullPath(path);Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try { File.WriteAllText(tmp,JsonSerializer.Serialize(this,new JsonSerializerOptions{WriteIndented=true}));File.Move(tmp,path,true); }
        finally { if(File.Exists(tmp))File.Delete(tmp); }
    }
}

/// <summary>Full eligible source in original coordinates; normalization is fixed at load. IDs index the retained CPU array.
/// Legacy offline SPLAT original-record IDs and selection are deliberately unchanged.</summary>
public sealed class DynamicGaussianSource
{
    public const int MaxRecords=2_097_152;
    private readonly GaussianModel model;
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
    public static DynamicGaussianSource Load(string path,float size=.8f,bool flip=false,float trim=0,CancellationToken token=default) {
        using var s=File.OpenRead(path);
        var m=Path.GetExtension(path).ToLowerInvariant() switch {
            ".splat"=>GaussianLoader.ReadSplat(s,MaxRecords,GaussianSampling.Uniform,token,true),
            ".ply"=>GaussianLoader.ReadPly(s,MaxRecords,GaussianSampling.Uniform,token,true),
            _=>throw new NotSupportedException("Dynamic selection supports SPLAT and original 3DGS PLY.")};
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
            stable?quality.Retention:0,stable?quality.Margin:0,quality.CostPenalty,view.Near,view.Far,fast:quality.FastSelection,dedicatedHeap:quality.DedicatedSelectionHeap,jacobian:quality.JacobianSelection);
    }
    // Separate entry point keeps the existing Select signature and ranking intact.
    public ViewSelectionResult SelectProfiled(SelectionCamera view,DynamicQuality quality,SelectionProfile profile,int[]? previous=null,CancellationToken token=default) {
        ArgumentNullException.ThrowIfNull(profile);
        quality.Validate();bool stable=previous is {Length:>0};
        return ScreenAreaSelector.SelectWithClip(model.Splats,view.Camera,quality.Budget,quality.Radius,.2,token,null,previous,
            stable?quality.Retention:0,stable?quality.Margin:0,quality.CostPenalty,view.Near,view.Far,profile,fast:quality.FastSelection,dedicatedHeap:quality.DedicatedSelectionHeap,jacobian:quality.JacobianSelection);
    }
    /// <summary>One traversal; keep the current ranking and reserve at most a fraction for future-only candidates.</summary>
    public ViewSelectionResult SelectPrefetch(SelectionCamera current,SelectionCamera future,DynamicQuality quality,
        int[]? previous=null,CancellationToken token=default,SelectionProfile? profile=null) {
        quality.Validate();bool stable=previous is {Length:>0};
        if(!quality.PrefetchEnabled||!stable||quality.PrefetchFraction<=0)
            return profile==null?Select(current,quality,previous,token):SelectProfiled(current,quality,profile,previous,token);
        return ScreenAreaSelector.SelectWithClip(model.Splats,current.Camera,quality.Budget,quality.Radius,.2,token,null,previous,
            quality.Retention,quality.Margin,quality.CostPenalty,current.Near,current.Far,profile,future,quality.PrefetchFraction,fast:quality.FastSelection,dedicatedHeap:quality.DedicatedSelectionHeap,jacobian:quality.JacobianSelection);
    }
    /// <summary>Single-camera projection with an asymmetric additional margin. No parallax approximation.</summary>
    public ViewSelectionResult SelectDirectionalPrefetch(SelectionCamera current,SelectionCamera future,DynamicQuality quality,
        int[]? previous=null,CancellationToken token=default,SelectionProfile? profile=null) {
        quality.Validate();bool stable=previous is {Length:>0};
        var direction=DirectionalMargin.FromCameras(current.Camera,future.Camera);
        if(!quality.PrefetchEnabled||!stable||quality.PrefetchFraction<=0||!direction.Active)
            return profile==null?Select(current,quality,previous,token):SelectProfiled(current,quality,profile,previous,token);
        return ScreenAreaSelector.SelectWithClip(model.Splats,current.Camera,quality.Budget,quality.Radius,.2,token,null,previous,
            quality.Retention,quality.Margin,quality.CostPenalty,current.Near,current.Far,profile,null,quality.PrefetchFraction,direction,fast:quality.FastSelection,dedicatedHeap:quality.DedicatedSelectionHeap,jacobian:quality.JacobianSelection);
    }
    public GaussianModel CreateModel(int[] ids) {
        var selected=new Gaussian[ids.Length];int last=-1;
        for(int i=0;i<ids.Length;i++) { int id=ids[i];if(id<=last||id>=Count)throw new ArgumentException("Invalid source IDs");var g=model.Splats[id];selected[i]=new(Normalization.Point(g.Center),Normalization.Axis(g.AxisX),Normalization.Axis(g.AxisY),Normalization.Axis(g.AxisZ),g.Rgba);last=id; }
        return new(selected,SourceCount);
    }
}
