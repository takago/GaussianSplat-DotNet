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
    // Diagnostic ages are CPU monotonic-clock measurements, not GPU fence times.
    public bool HasAppliedSelection {get;init;}
    public double AppliedRequestAgeMilliseconds {get;init;} = -1;
    public double ResidentDataAgeMilliseconds {get;init;} = -1;
    public double FirstDrawSubmitAgeMilliseconds {get;init;} = -1;
    public double ViewPositionErrorSourceUnits {get;init;} = -1;
}

/// <summary>Host-owned dynamic renderer. Construct, Update, Draw and Dispose on the SK frame thread.
/// Source loading and selection are CPU-only. Does not initialize/shutdown SK or change camera state.
/// One immutable view/transform/settings snapshot per request; staging buffer has a single owner.</summary>
public sealed class DynamicGaussianRenderer : IDisposable
{
    private sealed record Request(SelectionCamera Camera,DynamicQuality Quality,int Version,long Started,PredictionTrial? Trial,SelectionCamera? Future);
    private sealed record Result(Request Request,int[] Ids,int Eligible,GaussianModel? Model,GaussianRenderer.PreparedFrame? Frame,double SelectMs,double PrepareMs,double Keep,SelectionProfile? Profile,double CompareMs,double ModelMs,int PrefetchCount,int PrefetchCandidates,int PrefetchEvaluated,int DirectionalEvaluated,int DirectionalExtraProjected);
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
    // The viewer installs a reporter for each model instance. Library callers opt in.
    public Action<string>? PredictionReporter {get;set;}
    // Keep the existing opt-in library reporter behavior; bundled viewers disable verbose pose comparisons by default.
    public bool DetailedPredictionDiagnostics {get;set;}=true;
    private readonly ViewMotionEstimator motion=new();
    private HeadPoseSample? latestPose;
    private bool prefetchAllowed=true,hasModelPose;
    private Matrix4x4 lastModelPose;
    private long modelStableSince;
    public void SetPrefetchAllowed(bool allowed) {
        if(prefetchAllowed==allowed)return;
        prefetchAllowed=allowed;
        if(quality.PrefetchEnabled)RefreshSelection();
    }
    private SelectionCamera? FutureCamera(Matrix4x4 model,SelectionView view) {
        if(!prefetchAllowed||!quality.Enabled||!quality.PrefetchEnabled||quality.PrefetchFraction<=0||quality.PredictionGain<=0||ids.Length==0||
            !hasModelPose||Stopwatch.GetElapsedTime(modelStableSince).TotalSeconds<.15||
            !motion.TryPredict(horizonSeconds,out var f))return null;
        float gain=quality.PredictionGain;
        var p=Vector3.Lerp(f.Origin.Position,f.Predicted.Position,gain);
        var q=Quaternion.Normalize(Quaternion.Slerp(f.Origin.Rotation,f.Predicted.Rotation,gain));
        if(Vector3.Distance(p,f.Origin.Position)<.015f&&ViewMotionEstimator.AngleDegrees(f.Origin.Rotation,q)<2f)return null;
        var world=Matrix4x4.CreateFromQuaternion(q)*Matrix4x4.CreateTranslation(p);
        if(!Matrix4x4.Invert(world,out var predictedView))return null;
        return source.CameraFor(model,view with {View=predictedView},selectionReference);
    }
    private double horizonSeconds=.25,observedLatencySeconds=.25;
    private long requestSequence;
    private sealed record PredictionTrial(long Id,int Epoch,HeadForecast? Forecast,
        HeadForecast? Confidence,HeadForecast? Adaptive,float Gain,float Accel,float Agreement,float StableSeconds);
    private void PredictionLog(FormattableString message) {
        // Diagnostic reporting must not interrupt rendering.
        try {PredictionReporter?.Invoke(message.ToString(System.Globalization.CultureInfo.InvariantCulture));} catch(Exception) {}
    }
    private void ObserveMotion(SelectionView view) {
        if(PredictionReporter==null&&(!quality.PrefetchEnabled||!prefetchAllowed))return;
        double seconds=Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency;
        latestPose=motion.Observe(view,seconds,out var pose)?pose:null;
    }
    private PredictionTrial? StartPrediction() {
        if(PredictionReporter==null&&(!quality.PrefetchEnabled||!prefetchAllowed))return null;
        // A lightweight trial still tracks request IDs and updates the real prefetch horizon in EndPrediction.
        if(PredictionReporter==null||!DetailedPredictionDiagnostics)
            return new PredictionTrial(++requestSequence,motion.Epoch,null,null,null,0,0,0,0);
        bool hasForecast=motion.TryPredict(horizonSeconds,out var forecast);
        bool hasConfidence=motion.TryConfidencePredict(horizonSeconds,observedLatencySeconds,out var confidence,out var adaptive);
        var trial=new PredictionTrial(++requestSequence,motion.Epoch,hasForecast?forecast:null,
            hasConfidence?confidence:null,hasConfidence?adaptive:null,motion.AngularConfidence,motion.AngularAccelerationDegrees,motion.DirectionAgreement,motion.StableSeconds);
        if(trial.Forecast is {} f) {
            PredictionLog($"PredictionRequest request={trial.Id} valid=true horizon_ms={f.HorizonSeconds*1000:F1} speed_mps={f.LinearSpeed:F4} angular_dps={f.AngularSpeedDegrees:F2} offset_deg={ViewMotionEstimator.AngleDegrees(f.Origin.Rotation,f.Predicted.Rotation):F3} offset_m={Vector3.Distance(f.Origin.Position,f.Predicted.Position):F4} origin={PoseText(f.Origin)} forecast={PoseText(f.Predicted)} confidence={trial.Gain:F3} angular_accel_dps2={trial.Accel:F1} direction_cos={trial.Agreement:F3} stable_ms={trial.StableSeconds*1000:F1} latency_ema_ms={observedLatencySeconds*1000:F1} adaptive_horizon_ms={(trial.Adaptive?.HorizonSeconds??0)*1000:F1}");
        } else PredictionLog($"PredictionRequest request={trial.Id} valid=false horizon_ms={horizonSeconds*1000:F1}");
        return trial;
    }
    private static string PoseText(HeadPoseSample p)=>FormattableString.Invariant($"{p.Time:F6},{p.Position.X:F5},{p.Position.Y:F5},{p.Position.Z:F5},{p.Rotation.X:F7},{p.Rotation.Y:F7},{p.Rotation.Z:F7},{p.Rotation.W:F7}");
    private void EndPrediction(Request r,string outcome,double submitAge=-1) {
        if(r.Trial is not {} trial)return;
        // Compare predicted and original pose with the SAME actual Update sample.
        // The sample precedes Draw; neither this nor the submit age is display latency.
        if(submitAge>=0&&r.Version==version) {
            double measured=Math.Clamp(submitAge/1000,.05,.30);
            horizonSeconds=.8*horizonSeconds+.2*measured;
        }
        if(PredictionReporter==null||!DetailedPredictionDiagnostics)return;
        if(submitAge>=0&&r.Version==version&&trial.Epoch==motion.Epoch&&trial.Forecast is {} f&&latestPose is {} actual&&actual.Time>=f.Origin.Time) {
            double actualHorizon=(actual.Time-f.Origin.Time)*1000;
            observedLatencySeconds=.8*observedLatencySeconds+.2*Math.Clamp(actualHorizon/1000,.05,.50);
            float RotationError(float gain)=>ViewMotionEstimator.AngleDegrees(Quaternion.Slerp(f.Origin.Rotation,f.Predicted.Rotation,gain),actual.Rotation);
            float PositionError(float gain)=>Vector3.Distance(Vector3.Lerp(f.Origin.Position,f.Predicted.Position,gain),actual.Position);
            if(trial.Confidence is {} c&&trial.Adaptive is {} a)
                PredictionLog($"PredictionCompare request={trial.Id} outcome={outcome} valid=true confidence={trial.Gain:F3} angular_accel_dps2={trial.Accel:F1} direction_cos={trial.Agreement:F3} stable_ms={trial.StableSeconds*1000:F1} actual_sample_ms={actualHorizon:F1} horizon_ms={f.HorizonSeconds*1000:F1} adaptive_horizon_ms={a.HorizonSeconds*1000:F1} baseline_deg={RotationError(0):F3} gain50_deg={RotationError(.5f):F3} gain75_deg={RotationError(.75f):F3} gain100_deg={RotationError(1):F3} confidence_deg={ViewMotionEstimator.AngleDegrees(c.Predicted.Rotation,actual.Rotation):F3} adaptive_deg={ViewMotionEstimator.AngleDegrees(a.Predicted.Rotation,actual.Rotation):F3} baseline_m={PositionError(0):F5} gain50_m={PositionError(.5f):F5} gain75_m={PositionError(.75f):F5} gain100_m={PositionError(1):F5}");
            PredictionLog($"PredictionResult request={trial.Id} outcome={outcome} valid=true submit_age_ms={submitAge:F1} horizon_ms={f.HorizonSeconds*1000:F1} actual_sample_ms={actualHorizon:F1} horizon_error_ms={actualHorizon-f.HorizonSeconds*1000:F1} baseline_deg={ViewMotionEstimator.AngleDegrees(f.Origin.Rotation,actual.Rotation):F3} predicted_deg={ViewMotionEstimator.AngleDegrees(f.Predicted.Rotation,actual.Rotation):F3} baseline_m={Vector3.Distance(f.Origin.Position,actual.Position):F5} predicted_m={Vector3.Distance(f.Predicted.Position,actual.Position):F5} actual={PoseText(actual)} next_horizon_ms={horizonSeconds*1000:F1}");
        } else PredictionLog($"PredictionResult request={trial.Id} outcome={outcome} valid=false submit_age_ms={submitAge:F1} next_horizon_ms={horizonSeconds*1000:F1}");
    }
    private long residentSince;
    private double firstDrawSubmitAge=-1,positionError=-1;
    private bool holdingPrevious;
    private string? error;
    private bool disposed;
    private Matrix transform;
    public DynamicQuality Quality=>quality;
    public int Capacity=>capacity;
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
    private Result Select(Request r,int[] prior) {
        var timer=Stopwatch.StartNew();
        var profile=r.Quality.ProfileSelection?new SelectionProfile():null;
        var result=r.Future is {} future?(r.Quality.DirectionalPrefetch?
            source.SelectDirectionalPrefetch(r.Camera,future,r.Quality,prior,cancel.Token,profile):
            source.SelectPrefetch(r.Camera,future,r.Quality,prior,cancel.Token,profile)):
            profile==null?source.Select(r.Camera,r.Quality,prior,cancel.Token):source.SelectProfiled(r.Camera,r.Quality,profile,prior,cancel.Token);
        long compareStart=Stopwatch.GetTimestamp();
        var next=result.SourceIds;
        int common=0,a=0,b=0;while(a<prior.Length&&b<next.Length){if(prior[a]==next[b]){common++;a++;b++;}else if(prior[a]<next[b])a++;else b++;}
        bool changed=next.Length>0&&!prior.AsSpan().SequenceEqual(next);
        long modelStart=Stopwatch.GetTimestamp();
        var model=changed?source.CreateModel(next):null;
        double modelMs=Stopwatch.GetElapsedTime(modelStart).TotalMilliseconds;
        double compareMs=Stopwatch.GetElapsedTime(compareStart,modelStart).TotalMilliseconds;
        double ms=timer.Elapsed.TotalMilliseconds;timer.Restart();GaussianRenderer.PreparedFrame? frame=null;
        if(model!=null){frame=GaussianRenderer.PrepareFrame(model,capacity,linearize,staging,cancel.Token);staging=frame.Pixels;}
        return new(r,next,result.EligibleCount,model,frame,ms,frame==null?0:timer.Elapsed.TotalMilliseconds,prior.Length==0?1:(double)common/prior.Length,profile,compareMs,modelMs,result.PrefetchCount,result.PrefetchCandidates,result.PrefetchEvaluated,result.DirectionalEvaluated,result.DirectionalExtraProjected);
    }
    public void Update(Matrix modelToWorld,SelectionView view) {
        ObjectDisposedException.ThrowIf(disposed,this);if(view.Width<=0||view.Height<=0)return;
        transform=modelToWorld;var model=Numerics(modelToWorld);
        var current=source.CameraFor(model,view,selectionReference);
        ObserveMotion(view);
        if(!hasModelPose||!model.Equals(lastModelPose)) {
            lastModelPose=model;hasModelPose=true;modelStableSince=Stopwatch.GetTimestamp();
        }
        if(width!=view.Width||height!=view.Height){width=view.Width;height=view.Height;version++;ApplyQuality();}
        if(worker?.IsCompleted==true&&(renderer==null||renderer.CanSetFrameWithoutWaiting)) {
            var done=worker;var completedRequest=activeRequest;worker=null;activeRequest=null;
            try {
                var r=done.GetAwaiter().GetResult();
                if(r.Request.Trial is {} pre)
                    PredictionLog($"PrefetchSelection request={pre.Id} current_version={r.Request.Version==version} enabled={r.Request.Quality.PrefetchEnabled} active={r.Request.Future.HasValue} method={(r.Request.Quality.DirectionalPrefetch?"directional":"dual")} kernel={r.Request.Quality.SelectionKernelName} heap={(r.Request.Quality.DedicatedSelectionHeap?"fixed":"standard")} gain={r.Request.Quality.PredictionGain:F2} reserve_fraction={r.Request.Quality.PrefetchFraction:F2} selected={r.Ids.Length} baseline_eligible={r.Eligible} prefetched={r.PrefetchCount} future_candidates={r.PrefetchCandidates} future_evaluated={r.PrefetchEvaluated} directional_evaluated={r.DirectionalEvaluated} directional_extra_projected={r.DirectionalExtraProjected} select_ms={r.SelectMs:F3} prepare_ms={r.PrepareMs:F3}");
                if(r.Profile is {} p&&r.Request.Trial is {} trial)
                    PredictionLog($"SelectionProfile request={trial.Id} kernel={r.Request.Quality.SelectionKernelName} heap={(r.Request.Quality.DedicatedSelectionHeap?"fixed":"standard")} current_version={r.Request.Version==version} visited={p.Visited} eligible={p.Eligible} heap_inserted={p.HeapInserted} heap_replaced={p.HeapReplaced} setup_ms={p.SetupMilliseconds:F3} scan_ms={p.ScanMilliseconds:F3} export_ms={p.ExportMilliseconds:F3} score_samples={p.ScoreSamples} score_sample_ns={p.ScoreSampleNanoseconds:F1} heap_samples={p.HeapSamples} heap_sample_ns={p.HeapSampleNanoseconds:F1} compare_ms={r.CompareMs:F3} model_ms={r.ModelMs:F3} select_ms={r.SelectMs:F3} prepare_ms={r.PrepareMs:F3}");
                if(r.Request.Version!=version){discarded++;EndPrediction(r.Request,"discarded");}
                else {
                    selectMs=r.SelectMs;prepareMs=r.PrepareMs;keep=r.Keep;eligible=r.Eligible;age=Stopwatch.GetElapsedTime(r.Request.Started).TotalMilliseconds;
                    var timer=Stopwatch.StartNew();
                    if(r.Model!=null) {
                        if(renderer==null){renderer=new GaussianRenderer(r.Model,shader,linearize,capacity){AsyncSort=true};renderer.SetPanelPriority(panelPriority);ApplyQuality();}
                        else renderer.SetPreparedFrame(r.Frame!);
                        commitMs=timer.Elapsed.TotalMilliseconds;updates++;
                        residentSince=Stopwatch.GetTimestamp();
                    }
                    // A delayed empty result must not erase the last valid GPU frame.
                    // Its geometry is still clipped by the CURRENT rendering camera.
                    // Do not retain more Gaussians than the user's new budget permits.
                    if(r.Ids.Length==0) {
                        EndPrediction(r.Request,"empty");
                        emptyResults++;holdingPrevious=ids.Length>0&&ids.Length<=quality.Budget;
                        if(!holdingPrevious){ids=[];appliedRequest=null;firstDrawSubmitAge=-1;residentSince=0;}
                    } else {
                        ids=r.Ids;appliedRequest=r.Request;holdingPrevious=false;firstDrawSubmitAge=-1;appliedModelChanged=r.Model!=null;
                    }
                    appliedVersion=version;error=null;
                }
            } catch(Exception e){error=e.Message;lastRequest=null;if(completedRequest!=null)EndPrediction(completedRequest,"error");}
        }
        viewError=appliedRequest==null?0:current.AngleFrom(appliedRequest.Camera);
        positionError=appliedRequest==null?-1:Vector3.Distance(current.Camera.Position,appliedRequest.Camera.Camera.Position);
        if(worker!=null)return;
        bool force=appliedVersion!=version;
        if(!force&&!quality.Enabled)return;
        // Restore ordinary ranking once motion stops, even below the 5-degree trigger.
        bool changed=lastRequest==null||current.ChangedFrom(lastRequest.Camera);
        if(!force&&!changed&&lastRequest?.Future==null)return;
        if(!force&&lastRequest!=null&&Stopwatch.GetElapsedTime(lastRequest.Started).TotalSeconds<quality.IntervalSeconds)return;
        var future=FutureCamera(model,view);
        // Directional mode intentionally ignores translation-only forecasts and roll-only changes.
        if(quality.DirectionalPrefetch&&future is {} f&&!DirectionalMargin.FromCameras(current.Camera,f.Camera).Active)future=null;
        bool restoreBaseline=lastRequest?.Future!=null&&future==null;
        if(!force&&!changed&&!restoreBaseline)return;
        var started=Stopwatch.GetTimestamp();
        var request=new Request(current,quality,version,started,StartPrediction(),future);lastRequest=request;activeRequest=request;
        int[] prior=ids;worker=Task.Run(()=>Select(request,prior));
    }
    public void Draw(){
        ObjectDisposedException.ThrowIf(disposed,this);
        if(ids.Length>0&&renderer!=null){
            renderer.Draw(transform);
            if(appliedRequest!=null&&firstDrawSubmitAge<0) {
                firstDrawSubmitAge=Stopwatch.GetElapsedTime(appliedRequest.Started).TotalMilliseconds;
                EndPrediction(appliedRequest,appliedModelChanged?"drawn":"unchanged",firstDrawSubmitAge);
            }
        }
    }
    public void Dispose(){if(disposed)return;disposed=true;cancel.Cancel();try{worker?.GetAwaiter().GetResult();}catch(OperationCanceledException){}catch(Exception e){error=e.Message;}
        try{renderer?.CompleteSort();}finally{worker=null;renderer=null;staging=null;cancel.Dispose();}}
}
