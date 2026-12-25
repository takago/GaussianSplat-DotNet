using GaussianSplat.Core;
using StereoKit;
using System.Diagnostics;
using System.Numerics;

namespace GaussianSplat.StereoKit;

public sealed record GaussianRenderStatistics(int SourceCount,int SelectedCount,int EligibleCount,bool Selecting,
    double SelectMilliseconds,double PrepareMilliseconds,double CommitMilliseconds,double SortMilliseconds,
    double RequestAgeMilliseconds,double Retention,int Updates,int Discarded,string? Error)
{
    public int EmptyResults {get;init;}
    public bool HoldingPrevious {get;init;}
    public double PendingAgeMilliseconds {get;init;}
    public double ViewErrorDegrees {get;init;}
}

/// <summary>Host-owned dynamic renderer. Construct, Update, Draw and Dispose on the SK frame thread.
/// Source loading and selection are CPU-only. Does not initialize/shutdown SK or change camera state.
/// One immutable view/transform/settings snapshot per request; staging buffer has a single owner.</summary>
public sealed class DynamicGaussianRenderer : IDisposable
{
    private sealed record Request(Matrix4x4 Transform,PerspectiveView[] Views,DynamicQuality Quality,int Version,long Started);
    private sealed record Result(Request Request,int[] Ids,int Eligible,GaussianModel? Model,GaussianRenderer.PreparedFrame? Frame,double SelectMs,double PrepareMs,double Keep);
    private readonly DynamicGaussianSource source;
    private readonly Shader shader;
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
    private bool holdingPrevious;
    private string? error;
    private bool disposed;
    private Matrix transform;
    public DynamicQuality Quality=>quality;
    public int Capacity=>capacity;
    public GaussianRenderStatistics Statistics=>new(source.SourceCount,ids.Length,eligible,worker!=null,selectMs,prepareMs,commitMs,
        renderer?.LastSortMilliseconds??0,age,keep,updates,discarded,error) {
        EmptyResults=emptyResults,HoldingPrevious=holdingPrevious,ViewErrorDegrees=viewError,
        PendingAgeMilliseconds=worker!=null&&activeRequest!=null?Stopwatch.GetElapsedTime(activeRequest.Started).TotalMilliseconds:0
    };
    public DynamicGaussianRenderer(DynamicGaussianSource source,Shader shader,DynamicQuality quality,int capacity=0,bool linearize=true,bool panelPriority=false) {
        quality.Validate();this.capacity=capacity==0?quality.Budget:capacity;
        if(this.capacity<quality.Budget||this.capacity>DynamicQuality.MaxBudget)throw new ArgumentOutOfRangeException(nameof(capacity));
        this.source=source;this.shader=shader;this.quality=quality;this.linearize=linearize;this.panelPriority=panelPriority;
    }
    public void SetQuality(DynamicQuality next) {
        ObjectDisposedException.ThrowIf(disposed,this);next.Validate();if(next.Budget>capacity)throw new ArgumentException("Budget exceeds startup capacity; restart with higher capacity.");
        if(next==quality)return;quality=next;version++;ApplyQuality();
    }
    /// <summary>Discard outstanding requests after a discontinuous model/view change.</summary>
    public void RefreshSelection() {
        ObjectDisposedException.ThrowIf(disposed,this);version++;lastRequest=null;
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
    private Result Select(Request r,int[] prior) {
        var timer=Stopwatch.StartNew();var result=source.Select(r.Transform,r.Views,r.Quality,prior,cancel.Token);var next=result.SourceIds;
        int common=0,a=0,b=0;while(a<prior.Length&&b<next.Length){if(prior[a]==next[b]){common++;a++;b++;}else if(prior[a]<next[b])a++;else b++;}
        var model=next.Length>0&&!prior.AsSpan().SequenceEqual(next)?source.CreateModel(next):null;
        double ms=timer.Elapsed.TotalMilliseconds;timer.Restart();GaussianRenderer.PreparedFrame? frame=null;
        if(model!=null){frame=GaussianRenderer.PrepareFrame(model,capacity,linearize,staging,cancel.Token);staging=frame.Pixels;}
        return new(r,next,result.EligibleCount,model,frame,ms,frame==null?0:timer.Elapsed.TotalMilliseconds,prior.Length==0?1:(double)common/prior.Length);
    }
    private static bool Changed(Request old,Matrix4x4 model,PerspectiveView[] views) {
        if(old.Transform!=model||old.Views.Length!=views.Length)return true;
        for(int i=0;i<views.Length;i++) {
            var a=old.Views[i];var b=views[i];
            if((a with {View=b.View})!=b)return true;
            if(!Matrix4x4.Invert(a.View,out var av)||!Matrix4x4.Invert(b.View,out var bv))return true;
            if(Vector3.DistanceSquared(av.Translation,bv.Translation)>.0025f)return true;
            if(Vector3.Dot(Vector3.Normalize(new(av.M31,av.M32,av.M33)),Vector3.Normalize(new(bv.M31,bv.M32,bv.M33)))<.99905f||
               Vector3.Dot(Vector3.Normalize(new(av.M11,av.M12,av.M13)),Vector3.Normalize(new(bv.M11,bv.M12,bv.M13)))<.99905f)return true;
        }
        return false;
    }
    public void Update(Matrix modelToWorld,PerspectiveView[] views) {
        ObjectDisposedException.ThrowIf(disposed,this);if(views.Length is <1 or >2)return;
        foreach(var view in views)view.Validate();
        transform=modelToWorld;var model=Numerics(modelToWorld);
        if(width!=views[0].Width||height!=views[0].Height){width=views[0].Width;height=views[0].Height;version++;ApplyQuality();}
        if(worker?.IsCompleted==true&&(renderer==null||renderer.CanSetFrameWithoutWaiting)) {
            var done=worker;worker=null;activeRequest=null;
            try {
                var r=done.GetAwaiter().GetResult();
                if(r.Request.Version!=version)discarded++;
                else {
                    selectMs=r.SelectMs;prepareMs=r.PrepareMs;keep=r.Keep;eligible=r.Eligible;age=Stopwatch.GetElapsedTime(r.Request.Started).TotalMilliseconds;
                    var timer=Stopwatch.StartNew();
                    if(r.Model!=null) {
                        if(renderer==null){renderer=new GaussianRenderer(r.Model,shader,linearize,capacity){AsyncSort=true};renderer.SetPanelPriority(panelPriority);ApplyQuality();}
                        else renderer.SetPreparedFrame(r.Frame!);
                        commitMs=timer.Elapsed.TotalMilliseconds;updates++;
                    }
                    // A delayed empty result must not erase the last valid GPU frame.
                    // Its geometry is still clipped by the CURRENT rendering camera.
                    // Do not retain more Gaussians than the user's new budget permits.
                    if(r.Ids.Length==0) {
                        emptyResults++;holdingPrevious=SelectionMotion.RetainOnEmpty(ids.Length,quality.Budget);
                        if(!holdingPrevious){ids=[];appliedRequest=null;}
                    } else {
                        ids=r.Ids;appliedRequest=r.Request;holdingPrevious=false;
                    }
                    appliedVersion=version;error=null;
                }
            } catch(Exception e){error=e.Message;lastRequest=null;}
        }
        viewError=appliedRequest==null?0:SelectionMotion.Between(appliedRequest.Transform,appliedRequest.Views,model,views).AngleDegrees;
        if(worker!=null)return;
        bool force=appliedVersion!=version;
        if(!force&&(!quality.Enabled||lastRequest!=null&&!Changed(lastRequest,model,views)))return;
        if(lastRequest!=null) {
            bool large=SelectionMotion.Between(lastRequest.Transform,lastRequest.Views,model,views).IsLarge;
            if(!SelectionMotion.Ready(Stopwatch.GetElapsedTime(lastRequest.Started).TotalSeconds,quality.IntervalSeconds,force,quality.Enabled,large))return;
        }
        var request=new Request(model,(PerspectiveView[])views.Clone(),quality,version,Stopwatch.GetTimestamp());lastRequest=request;activeRequest=request;
        int[] prior=ids;worker=Task.Run(()=>Select(request,prior));
    }
    public void Draw(){ObjectDisposedException.ThrowIf(disposed,this);if(ids.Length>0)renderer?.Draw(transform);}
    public void Dispose(){if(disposed)return;disposed=true;cancel.Cancel();try{worker?.GetAwaiter().GetResult();}catch(OperationCanceledException){}catch(Exception e){error=e.Message;}
        try{renderer?.CompleteSort();}finally{worker=null;renderer=null;staging=null;cancel.Dispose();}}
}
