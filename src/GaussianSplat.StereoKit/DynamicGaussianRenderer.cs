using GaussianSplat.Core;
using StereoKit;
using System.Diagnostics;
using System.Numerics;

namespace GaussianSplat.StereoKit;

/// <summary>Host-owned dynamic renderer. Construct, Update, Draw and Dispose on the SK frame thread.
/// Source loading and selection are CPU-only. Does not initialize/shutdown SK or change camera state.
/// One immutable view/transform/settings snapshot per request; staging buffer has a single owner.</summary>
public sealed partial class DynamicGaussianRenderer : IDisposable
{
    private sealed record Request(SelectionCamera Camera,DynamicQuality Quality,int Version,long Started,PredictionTrial? Trial,SelectionCamera? Future);
    private sealed record Result(Request Request,int[] Ids,int Eligible,GaussianModel? Model,GaussianRenderer.PreparedFrame? Frame,double SelectMs,double PrepareMs,double Keep,SelectionProfile? Profile,double CompareMs,double ModelMs,int PrefetchCount,int PrefetchCandidates,int PrefetchEvaluated,int DirectionalEvaluated,int DirectionalExtraProjected,AdaptiveCoverageReport? AdaptiveCoverage);
    private readonly DynamicGaussianSource source;
    private readonly Shader shader;
    private readonly ReferenceCamera? selectionReference;
    private readonly int capacity;
    private readonly bool linearize,panelPriority;
    private readonly CancellationTokenSource cancel=new();
    private GaussianRenderer? renderer;
    private Task<Result>? worker;
    private Color[]? staging;
    private int[] ids=[];
    private Request? lastRequest,appliedRequest,activeRequest;
    private DynamicQuality quality;
    private int version,appliedVersion=-1,eligible,updates,discarded,width,height;
    private double selectMs,prepareMs,commitMs,age,keep=1,viewError;
    private int emptyResults;
    private bool appliedModelChanged;
    private long residentSince;
    private double firstDrawSubmitAge=-1,positionError=-1;
    private bool holdingPrevious;
    private string? error;
    private bool disposed;
    private Matrix transform;
    public DynamicQuality Quality=>quality;
    public int Capacity=>capacity;
    public double LastDataUploadMilliseconds=>renderer?.LastFrameUploadMilliseconds??-1;
    public double LastIndexUploadMilliseconds=>renderer?.LastUploadMilliseconds??-1;
    public GaussianRenderStatistics Statistics=>new(source.SourceCount,ids.Length,eligible,worker!=null,selectMs,prepareMs,commitMs,
        renderer?.LastSortMilliseconds??0,age,keep,updates,discarded,error) {
        EmptyResults=emptyResults,HoldingPrevious=holdingPrevious,ViewErrorDegrees=viewError,
        HasAppliedSelection=appliedRequest!=null,
        AppliedRequestAgeMilliseconds=appliedRequest!=null?Stopwatch.GetElapsedTime(appliedRequest.Started).TotalMilliseconds:-1,
        ResidentDataAgeMilliseconds=appliedRequest!=null&&residentSince!=0?Stopwatch.GetElapsedTime(residentSince).TotalMilliseconds:-1,
        FirstDrawSubmitAgeMilliseconds=firstDrawSubmitAge,
        ViewPositionErrorSourceUnits=positionError,
        PendingAgeMilliseconds=worker!=null&&activeRequest!=null?Stopwatch.GetElapsedTime(activeRequest.Started).TotalMilliseconds:0
    };
    public DynamicGaussianRenderer(DynamicGaussianSource source,Shader shader,DynamicQuality quality,int capacity=0,bool linearize=true,bool panelPriority=false,ReferenceCamera? selectionReference=null) {
        quality.Validate();this.capacity=capacity==0?quality.Budget:capacity;
        if(this.capacity<quality.Budget||this.capacity>DynamicQuality.MaxBudget)throw new ArgumentOutOfRangeException(nameof(capacity));
        this.source=source;this.shader=shader;this.quality=quality;this.linearize=linearize;this.panelPriority=panelPriority;this.selectionReference=selectionReference;
    }
    public void SetQuality(DynamicQuality next) {
        ObjectDisposedException.ThrowIf(disposed,this);next.Validate();if(next.Budget>capacity)throw new ArgumentException("Budget exceeds startup capacity; restart with higher capacity.");
        if(next==quality)return;quality=next;version++;ApplyQuality();
    }
    /// <summary>Discard outstanding requests after a discontinuous model/view change.</summary>
    public void RefreshSelection() {
        ObjectDisposedException.ThrowIf(disposed,this);version++;lastRequest=null;motion.Reset();latestPose=null;hasModelPose=false;
    }
    private void ApplyQuality() {
        if(renderer==null||width<=0||height<=0)return;
        renderer.ApplyQuality(new(quality.Radius,1f/255f,quality.TightBounds,0,0,0,1,new ProjectionGuard(OversizeMode.Reject,.2f)),width,height);
        renderer.SetStaticShaderPath(quality.StaticShader);
    }
    public static Matrix4x4 Numerics(Matrix m) {
        var o=m.Transform(new Vec3(0,0,0));var x=m.Transform(new Vec3(1,0,0))-o;var y=m.Transform(new Vec3(0,1,0))-o;var z=m.Transform(new Vec3(0,0,1))-o;
        return new(x.x,x.y,x.z,0,y.x,y.y,y.z,0,z.x,z.y,z.z,0,o.x,o.y,o.z,1);
    }
    public void Draw()=>Draw(transform);
    /// <summary>Diagnostic hosts may remap a synthetic selection view to the actual render camera.
    /// The remapping must preserve the relative camera/model pose.</summary>
    public void Draw(Matrix displayTransform){
        ObjectDisposedException.ThrowIf(disposed,this);
        if(ids.Length>0&&renderer!=null){
            renderer.Draw(displayTransform);
            if(appliedRequest!=null&&firstDrawSubmitAge<0) {
                firstDrawSubmitAge=Stopwatch.GetElapsedTime(appliedRequest.Started).TotalMilliseconds;
                EndPrediction(appliedRequest,appliedModelChanged?"drawn":"unchanged",firstDrawSubmitAge);
            }
        }
    }
    public void Dispose(){if(disposed)return;disposed=true;cancel.Cancel();try{worker?.GetAwaiter().GetResult();}catch(OperationCanceledException){}catch(Exception e){error=e.Message;}
        try{renderer?.CompleteSort();}finally{worker=null;renderer=null;staging=null;cancel.Dispose();}}
}
