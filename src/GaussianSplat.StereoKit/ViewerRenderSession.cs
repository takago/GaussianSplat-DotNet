using System.Diagnostics;
using GaussianSplat.Core;
using StereoKit;

namespace GaussianSplat.StereoKit;

/// <summary>One model instance, one render backend; frame-thread ownership. No XR lifecycle calls.</summary>
internal sealed class ViewerRenderSession : IDisposable
{
    private readonly DynamicGaussianRenderer? dynamicRenderer;
    private GaussianRenderer? fixedRenderer;
    private readonly GltfPlayer? player;
    private readonly Stopwatch animationClock=new();
    private DynamicQuality quality;
    private readonly bool matchDynamicGuard;
    public ObjectExperiment? Experiment {get;}
    public string? ObjectQualityLabel {get;}
    public ObjectSelectionMode? ObjectSelection {get;}
    private int width,height,clip,sourceCount;
    private bool poseDirty,disposed;
    private Matrix transform;
    public ViewerRenderMode Mode {get;}
    public bool IsDynamic=>dynamicRenderer!=null;
    public int ReservedCount=>dynamicRenderer?.Capacity??fixedRenderer?.Count??0;
    public int SourceCount=>sourceCount;
    public bool CanAnimate=>ClipCount>0;
    public int ClipCount=>player?.Scene.Clips.Length??0;
    public bool Playing=>animationClock.IsRunning;
    public string ClipLabel=>CanAnimate?$"Clip {clip+1}/{ClipCount}: {player!.Scene.Clips[clip].Name}":"";
    public double IndexUploadMilliseconds=>dynamicRenderer?.LastIndexUploadMilliseconds??fixedRenderer?.LastUploadMilliseconds??-1;
    public double DataUploadMilliseconds=>dynamicRenderer?.LastDataUploadMilliseconds??fixedRenderer?.LastFrameUploadMilliseconds??-1;
    public double PoseMilliseconds=>fixedRenderer?.LastFrameUploadMilliseconds??0;
    public GaussianRenderStatistics Statistics=>dynamicRenderer?.Statistics??new(sourceCount,fixedRenderer!.Count,fixedRenderer.Count,false,0,0,0,fixedRenderer.LastSortMilliseconds,0,1,0,0,null);

    public ViewerRenderSession(ViewerModelData model,Shader shader,DynamicQuality quality,ReferenceCamera? reference,string? objectQualityLabel=null) {
        this.quality=quality;ObjectQualityLabel=objectQualityLabel;ObjectSelection=model.ObjectSelection;Mode=model.Mode;sourceCount=model.SourceCount;Experiment=model.Experiment;matchDynamicGuard=model.Experiment?.MatchDynamicGuard==true;
        if(Mode==ViewerRenderMode.Dynamic) {
            dynamicRenderer=new DynamicGaussianRenderer(model.Source!,shader,quality,quality.Budget,panelPriority:true,selectionReference:reference);
        } else {
            player=model.Player;
            if(CanAnimate)player!.Evaluate(0,0);
            fixedRenderer=new GaussianRenderer(model.Model!,shader,model.Linearize,scene:model.Scene,player:player){AsyncSort=!CanAnimate};
            fixedRenderer.SetPanelPriority(true);
            if(CanAnimate)animationClock.Start();
        }
    }
    public void ToggleAnimation() {
        if(!CanAnimate)return;
        if(Playing)animationClock.Stop();else animationClock.Start();
        poseDirty=true;
    }
    public void RestartAnimation() {
        if(!CanAnimate)return;
        bool running=Playing;animationClock.Reset();if(running)animationClock.Start();poseDirty=true;
    }
    public void NextClip() {
        if(!CanAnimate)return;
        clip=(clip+1)%ClipCount;RestartAnimation();
    }
    public void SetPrefetchAllowed(bool allowed)=>dynamicRenderer?.SetPrefetchAllowed(allowed);
    public void SetPredictionReporter(Action<string>? reporter) {if(dynamicRenderer!=null)dynamicRenderer.PredictionReporter=reporter;}
    public void SetDetailedPredictionDiagnostics(bool enabled) {if(dynamicRenderer!=null)dynamicRenderer.DetailedPredictionDiagnostics=enabled;}
    public void RefreshSelection()=>dynamicRenderer?.RefreshSelection();
    public void SetQuality(DynamicQuality next) {
        next.Validate();dynamicRenderer?.SetQuality(next);
        bool changed=quality.Radius!=next.Radius||quality.TightBounds!=next.TightBounds;
        quality=next;if(changed&&fixedRenderer!=null&&width>0&&height>0)ApplyFixedQuality();
    }
    private void ApplyFixedQuality()=>fixedRenderer!.ApplyQuality(new(quality.Radius,1f/255f,quality.TightBounds,0,0,0,1,matchDynamicGuard?new ProjectionGuard(OversizeMode.Reject,.2f):default),width,height);
    public void Update(Matrix modelToWorld,SelectionView view) {
        ObjectDisposedException.ThrowIf(disposed,this);transform=modelToWorld;
        if(dynamicRenderer!=null){dynamicRenderer.Update(modelToWorld,view);return;}
        if(view.Width<=0||view.Height<=0)return;
        if(width!=view.Width||height!=view.Height){width=view.Width;height=view.Height;ApplyFixedQuality();}
        if(CanAnimate&&(Playing||poseDirty)){
            player!.Evaluate(clip,animationClock.Elapsed.TotalSeconds);fixedRenderer!.SetPose(player);poseDirty=false;
        }
    }
    public void Draw(){ObjectDisposedException.ThrowIf(disposed,this);if(dynamicRenderer!=null)dynamicRenderer.Draw();else fixedRenderer!.Draw(transform);}
    public void Dispose(){
        if(disposed)return;disposed=true;animationClock.Stop();
        try{dynamicRenderer?.Dispose();}finally{try{fixedRenderer?.CompleteSort();}finally{fixedRenderer=null;}}
    }
}
