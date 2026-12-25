using GaussianSplat.Core;
using StereoKit;
using System.Diagnostics;

namespace GaussianSplat.StereoKit;

/// <summary>Shared sample UI and frame loop; does not own SK initialization.</summary>
public sealed class DynamicViewer : IDisposable
{
    private readonly Shader shader;
    private readonly bool xr,stereo,flip,preferReference;
    private bool referenceSelection;
    private readonly float size,trim,fov,startupScale;
    private readonly string settingsPath;
    private readonly string? modelDirectory;
    private readonly Action<string> report;
    private readonly DynamicCamera camera=new();
    private readonly ModelGrab grab=new();
    private bool directGrab=true;
    private readonly Stopwatch clock=Stopwatch.StartNew();
    private readonly List<double> intervals=new(512);
    private DynamicQuality quality;
    private DynamicGaussianRenderer? engine;
    private Task<DynamicGaussianSource>? loading;
    private CancellationTokenSource? loadCancel;
    private string? pendingPath,activePath;
    private int capacity,steps,page,referenceIndex;
    private ReferenceCamera[] references=[];
    private ModelNormalization normalization;
    private string[] files=[];
    private Pose pose,mainPanel,movePanel,qualityPanel,modelsPanel;
    private bool placed,showMove,showQuality,showModels,sceneMode,draw=true,disposed;
    private float scale=1,pitch,yaw,roll,step=.5f;
    private double lastFrame,lastReport;
    private string status="Choose a model",fps="Measuring",lastMode="";
    public DynamicViewer(Shader shader,DynamicQuality quality,string settingsPath,string? initialPath,string? modelDirectory,
        bool xr,Action<string> report,float size=.8f,bool flip=false,float trim=0,float fov=60,bool stereo=true,bool preferReference=false) {
        quality.Validate();this.shader=shader;this.quality=quality;this.settingsPath=settingsPath;this.modelDirectory=modelDirectory;
        this.xr=xr;this.report=report;this.size=size;this.flip=flip;this.trim=trim;this.fov=fov;this.stereo=stereo;this.preferReference=preferReference;startupScale=xr?quality.RenderScale:1;
        pendingPath=initialPath;showModels=initialPath==null;Refresh();
    }
    private void Refresh() {
        if(modelDirectory==null)return;
        files=Directory.EnumerateFiles(modelDirectory).Where(p=>Path.GetExtension(p).ToLowerInvariant() is ".splat" or ".ply").OrderBy(p=>p,StringComparer.OrdinalIgnoreCase).ToArray();page=0;
    }
    private Vec3 Forward(){var f=Input.Head.Forward;f=new Vec3(f.x,0,f.z);return f.Length>.001f?f/f.Length:new Vec3(0,0,-1);}
    private Pose Panel(float side,float up,float front) {
        var h=Input.Head;var f=Forward();var r=new Vec3(-f.z,0,f.x);var p=h.position+f*front+r*side+new Vec3(0,up,0);return new Pose(p,Quat.LookAt(p,h.position));
    }
    private void PlacePanels(){mainPanel=Panel(.47f,.18f,.78f);modelsPanel=Panel(-.48f,.18f,.78f);movePanel=Panel(-.48f,-.23f,.78f);qualityPanel=Panel(.48f,-.23f,.78f);}
    private void Place(){grab.Reset();var h=Input.Head;pose=new Pose(h.position+Forward()*(sceneMode?2f:Math.Max(1.4f,size*1.8f))-new Vec3(0,sceneMode?1f:0,0),Quat.Identity);scale=sceneMode?10:1;pitch=yaw=roll=0;}
    private void LoadReferences(string path,ModelNormalization fit) {
        references=[];referenceIndex=0;normalization=fit;
        string sidecar=Path.ChangeExtension(path,".cameras.json");
        if(!File.Exists(sidecar))return;
        if(fit.FlipY){report("Reference cameras ignored: --flip-y mirrors the model");return;}
        try { references=ReferenceCamera.Load(sidecar);report($"Reference cameras: {references.Length} ({sidecar})"); }
        catch(Exception e){report("Reference cameras ignored: "+e.Message);}
    }
    private bool ApplyReference() {
        if(references.Length==0||engine==null)return false;
        try {
            var head=Input.Head;
            var t=LiveViewTransform.AlignNormalized(references[referenceIndex],normalization,head.position,head.orientation);
            sceneMode=true;grab.Reset();pitch=yaw=roll=0;scale=t.Scale;pose=new Pose(t.Position,t.Rotation);
            engine.RefreshSelection();
            report($"Reference camera {referenceIndex+1}/{references.Length}: {references[referenceIndex].Name}, scale={scale:G6}");
            return true;
        }catch(Exception e){report("Reference alignment failed: "+e.Message);return false;}
    }
    private void BeginLoad(string path) {
        if(loading!=null)return;
        loadCancel=new();var token=loadCancel.Token;activePath=path;status="Loading "+Path.GetFileName(path);report(status);
        loading=Task.Run(()=>DynamicGaussianSource.Load(path,size,flip,trim,token));
    }
    private void FinishLoad() {
        if(loading?.IsCompleted!=true)return;
        try {
            var source=loading.GetAwaiter().GetResult();
            // Only replace the old model after successful CPU loading.
            engine?.Dispose();engine=null;capacity=quality.Budget;
            LoadReferences(activePath!,source.Normalization);referenceSelection=preferReference&&references.Length>0;
            engine=new DynamicGaussianRenderer(source,shader,quality,capacity,panelPriority:true,selectionReference:referenceSelection?references[0]:null);
            if(referenceSelection)report($"Screen Area reference intrinsics {references[0].Width}x{references[0].Height} fx={references[0].Fx:F1} fy={references[0].Fy:F1}");
            else if(preferReference)report("No usable reference camera; using head approximation");
            grab.SetBounds(source.Minimum,source.Maximum);if(!ApplyReference())Place();status=$"{Path.GetFileName(activePath)} | {source.Count:N0}/{source.SourceCount:N0}";report(status);draw=true;
        }catch(Exception e){status="Load error: "+e.Message;report(status);}
        finally{loading=null;loadCancel?.Dispose();loadCancel=null;}
    }
    private void RollScene(float degrees) {
        var head=Input.Head;
        var corrected=LiveViewTransform.RollAroundEye(pose.position,pose.orientation*Quat.FromAngles(pitch,yaw,roll),head.position,head.Forward,degrees);
        pose=new Pose(corrected.Position,corrected.Rotation);pitch=yaw=roll=0;grab.Reset();engine?.RefreshSelection();
    }
    private string CameraMode=>referenceSelection?"Screen Area (v0.1.4 intrinsics)":camera.Mode;
    public void Step() {
        var info=SK.System;int w=info.displayWidth,h=info.displayHeight;
        if(w<=0||h<=0||++steps<3){lastFrame=0;return;}
        if(!placed){Place();PlacePanels();placed=true;}
        if(pendingPath!=null){BeginLoad(pendingPath);pendingPath=null;}
        FinishLoad();
        double now=clock.Elapsed.TotalSeconds;if(lastFrame>0)intervals.Add((now-lastFrame)*1000);lastFrame=now;
        UI.WindowBegin("Dynamic Gaussian viewer",ref mainPanel,new Vec2(.36f,0));
        UI.Label(status);UI.Label(fps);UI.Label(CameraMode);
        var stat=engine?.Statistics;
        if(stat!=null){UI.Label($"N {stat.SelectedCount:N0}/{stat.SourceCount:N0} | eligible {stat.EligibleCount:N0}");UI.Label($"Select {stat.SelectMilliseconds:F1} / commit {stat.CommitMilliseconds:F1} ms");if(stat.Selecting)UI.Label($"Selecting... {stat.PendingAgeMilliseconds:F0} ms");if(stat.HoldingPrevious)UI.Label("Empty result: keeping previous set");UI.Label($"View error {stat.ViewErrorDegrees:F1} deg | empty {stat.EmptyResults}");if(stat.Error!=null)UI.Label(stat.Error);}
        if(modelDirectory!=null&&UI.Button("Models"))showModels=!showModels;
        if(UI.Button(sceneMode?"Mode: Scene":"Mode: Object")){sceneMode=!sceneMode;if(!sceneMode||!ApplyReference()) {Place();engine?.RefreshSelection();}}
        if(references.Length>0&&UI.Button("Return to camera"))ApplyReference();
        if(UI.Button("Move / rotate"))showMove=!showMove;
        UI.SameLine();if(UI.Button("Quality"))showQuality=!showQuality;
        if(UI.Button(draw?"Draw: ON":"Draw: OFF"))draw=!draw;
        if(UI.Button("Recenter panels"))PlacePanels();
        if(UI.Button("Exit"))SK.Quit();UI.WindowEnd();
        if(showModels&&modelDirectory!=null) {
            UI.WindowBegin("Dynamic models",ref modelsPanel,new Vec2(.35f,0));
            if(UI.Button("Refresh"))Refresh();
            if(loading==null){for(int i=page*6;i<Math.Min(files.Length,page*6+6);i++)if(UI.Button(Path.GetFileName(files[i])))BeginLoad(files[i]);}
            else if(UI.Button("Cancel loading"))loadCancel?.Cancel();
            if(page>0&&UI.Button("Previous"))page--;
            if((page+1)*6<files.Length&&UI.Button("Next"))page++;
            UI.WindowEnd();
        }
        var beforeTransform=(pose.position,pose.orientation,scale,pitch,yaw,roll);
        if(showMove) {
            UI.WindowBegin(sceneMode?"Scene navigation":"Object transform",ref movePanel,new Vec2(.33f,0));
            if(!sceneMode&&xr){if(UI.Button(directGrab?"Hand grab: ON":"Hand grab: OFF")){directGrab=!directGrab;grab.Reset();}
                if(UI.Button("Bring within reach")){var headPose=Input.Head;scale=GrabMath.ScaleForReach(scale,(pose.position-headPose.position).Length,.6f);pose.position=headPose.position+headPose.Forward*.6f;grab.Reset();}}
            if(references.Length>0&&sceneMode){
                UI.Label($"Camera {referenceIndex+1}/{references.Length}: {references[referenceIndex].Name}");
                if(UI.Button("Previous view")){referenceIndex=(referenceIndex+references.Length-1)%references.Length;ApplyReference();}
                UI.SameLine();if(UI.Button("Next view")){referenceIndex=(referenceIndex+1)%references.Length;ApplyReference();}
                if(UI.Button("First view")){referenceIndex=0;ApplyReference();}
                float nominal=1f/normalization.Scale;
                float relative=scale/nominal;
                UI.Label($"Scene scale {relative:F2} m/unit");
                if(UI.HSlider("Scene scale",ref relative,.2f,5f,.05f)){
                    // Preserve the viewer's current position in source coordinates while scaling.
                    var headPosition=Input.Head.position;float nextScale=relative*nominal;
                    pose.position=headPosition+(pose.position-headPosition)*(nextScale/scale);scale=nextScale;
                }
            }else{
                UI.Label($"Scale {scale:F2}");UI.HSlider("Scale",ref scale,.2f,sceneMode?50f:5f,.1f);
            }
            if(sceneMode){
                if(UI.Button("View roll -90"))RollScene(-90);
                UI.SameLine();if(UI.Button("View roll +90"))RollScene(90);
            }
            UI.Label($"Pitch {pitch:F0}");UI.HSlider("Pitch",ref pitch,-180,180,5);
            UI.Label($"Yaw {yaw:F0}");UI.HSlider("Yaw",ref yaw,-180,180,5);
            UI.Label($"Roll {roll:F0}");UI.HSlider("Roll",ref roll,-180,180,5);
            UI.Label($"Move step {step:F1} m");UI.HSlider("Step",ref step,.1f,2f,.1f);
            var f=Forward();var r=new Vec3(-f.z,0,f.x);float sign=sceneMode?-1:1;
            if(UI.Button("Forward"))pose.position+=f*step*sign;
            UI.SameLine();if(UI.Button("Back"))pose.position-=f*step*sign;
            if(UI.Button("Left"))pose.position-=r*step*sign;
            UI.SameLine();if(UI.Button("Right"))pose.position+=r*step*sign;
            if(UI.Button("Up"))pose.position+=new Vec3(0,step*sign,0);
            UI.SameLine();if(UI.Button("Down"))pose.position-=new Vec3(0,step*sign,0);
            if(UI.Button("Reset transform")){if(!sceneMode||!ApplyReference()){Place();engine?.RefreshSelection();}}UI.WindowEnd();
        }
        if(showQuality)QualityPanel();
        if(!beforeTransform.Equals((pose.position,pose.orientation,scale,pitch,yaw,roll)))grab.Reset();
        if(xr&&directGrab&&!sceneMode&&draw&&engine!=null)grab.Step(ref pose,ref scale,Quat.FromAngles(pitch,yaw,roll));
        if(engine!=null&&draw) {
            var views=camera.Capture(xr,w,h,fov,stereo:stereo&&!preferReference);
            if(CameraMode!=lastMode){lastMode=CameraMode;report("Camera: "+lastMode);}
            engine.Update(Matrix.TRS(pose.position,pose.orientation*Quat.FromAngles(pitch,yaw,roll),scale),views);engine.Draw();
        }
        if(now-lastReport>=2&&intervals.Count>0){intervals.Sort();double P(double p)=>intervals[Math.Clamp((int)Math.Ceiling(p*intervals.Count)-1,0,intervals.Count-1)];
            fps=$"FPS {1000/intervals.Average():F1} | P95 {P(.95):F1} ms | P99 {P(.99):F1} ms";
            if(engine!=null){var s=engine.Statistics;report($"v0.1.5 {fps} N={s.SelectedCount} budget={quality.Budget} camera={CameraMode} display={w}x{h} scale={startupScale:F2} select_ms={s.SelectMilliseconds:F2} prepare_ms={s.PrepareMilliseconds:F2} commit_ms={s.CommitMilliseconds:F2} sort_ms={s.SortMilliseconds:F2} keep={s.Retention:F3} updates={s.Updates} discarded={s.Discarded} request_age_ms={s.RequestAgeMilliseconds:F1} selecting={s.Selecting} pending_age_ms={s.PendingAgeMilliseconds:F1} view_error_deg={s.ViewErrorDegrees:F1} eligible={s.EligibleCount} empty_results={s.EmptyResults} holding_previous={s.HoldingPrevious} managed_bytes={GC.GetTotalMemory(false)}");}
            intervals.Clear();lastReport=now;}
    }
    private void QualityPanel() {
        var next=quality;float radius=next.Radius,interval=next.IntervalSeconds,cost=next.CostPenalty,margin=next.Margin,retention=next.Retention,rs=next.RenderScale;
        UI.WindowBegin("Dynamic quality",ref qualityPanel,new Vec2(.34f,0));
        UI.Label($"Budget {next.Budget:N0} / capacity {(engine==null?next.Budget:capacity):N0}");
        if(UI.Button("Half budget"))next=next with {Budget=Math.Max(1,next.Budget/2)};
        if(UI.Button("Double budget"))next=next with {Budget=Math.Min(engine==null?DynamicQuality.MaxBudget:capacity,next.Budget*2)};
        UI.Label($"Radius {radius:F2}");UI.HSlider("Radius",ref radius,1,3,.25f);
        UI.Label($"Interval {interval:F2}s");UI.HSlider("Interval",ref interval,.2f,3,.1f);
        UI.Label($"Cost {cost:F1}");UI.HSlider("Cost",ref cost,0,4,.25f);
        UI.Label($"Margin {margin:P0}");UI.HSlider("Margin",ref margin,0,.5f,.05f);
        UI.Label($"Retention {retention:P0}");UI.HSlider("Retention",ref retention,0,1,.05f);
        if(xr){UI.Label($"Render scale {rs:P0} (restart; active {startupScale:P0})");UI.HSlider("Resolution",ref rs,.5f,1,.05f);}
        if(UI.Button(next.Enabled?"Selection: live":"Selection: fixed"))next=next with {Enabled=!next.Enabled};
        if(UI.Button(next.TightBounds?"Tight: ON":"Tight: OFF"))next=next with {TightBounds=!next.TightBounds};
        if(UI.Button(next.StaticShader?"Static shader: ON":"Static shader: OFF"))next=next with {StaticShader=!next.StaticShader};
        next=next with {Radius=radius,IntervalSeconds=interval,CostPenalty=cost,Margin=margin,Retention=retention,RenderScale=rs};
        try {
            if(UI.Button("Load settings")){next=DynamicQuality.Load(settingsPath);if(engine!=null&&next.Budget>capacity)throw new InvalidOperationException("Saved budget exceeds capacity; restart to apply");}
            if(UI.Button("Reset quality"))next=new DynamicQuality(Budget:engine==null?50000:Math.Min(50000,capacity),RenderScale:xr ? .75f : 1);
            if(next!=quality){engine?.SetQuality(next);quality=next;}
            if(UI.Button("Save settings")){quality.Save(settingsPath);status="Saved settings";}
        }catch(Exception e){status=e.Message;report(status);}
        UI.WindowEnd();
    }
    public void Dispose(){if(disposed)return;disposed=true;loadCancel?.Cancel();try{loading?.GetAwaiter().GetResult();}catch(Exception e){report("Load shutdown: "+e.Message);}finally{loadCancel?.Dispose();engine?.Dispose();}}
}
