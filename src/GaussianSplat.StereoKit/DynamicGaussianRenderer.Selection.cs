using GaussianSplat.Core;
using StereoKit;
using System.Diagnostics;
using System.Numerics;

namespace GaussianSplat.StereoKit;

public sealed partial class DynamicGaussianRenderer
{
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
        return new(r,next,result.EligibleCount,model,frame,ms,frame==null?0:timer.Elapsed.TotalMilliseconds,prior.Length==0?1:(double)common/prior.Length,profile,compareMs,modelMs,result.PrefetchCount,result.PrefetchCandidates,result.PrefetchEvaluated,result.DirectionalEvaluated,result.DirectionalExtraProjected,result.AdaptiveCoverage);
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
                if(r.AdaptiveCoverage is {} coverage)
                    PredictionLog($"AdaptiveCoverage current_version={r.Request.Version==version} decision={coverage.Decision} baseline_deficit={coverage.BaselineDeficit:F4} selected_deficit={coverage.SelectedDeficit:F4} evaluations={coverage.Evaluations} select_ms={r.SelectMs:F3}");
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
}
