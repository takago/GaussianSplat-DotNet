using GaussianSplat.Core;
using StereoKit;
using System.Diagnostics;

namespace GaussianSplat.StereoKit;

/// <summary>Shared sample UI and frame loop; does not own SK initialization.</summary>
public sealed partial class DynamicViewer : IDisposable
{
    private readonly Shader shader;
    private readonly bool xr,flip;
    private bool referenceSelection;
    private readonly float size,trim,fov,startupScale;
    private readonly string settingsPath;
    private readonly string? modelDirectory;
    private readonly string[] bundledSamples;
    private readonly Action<string> report;
    private readonly DynamicCamera camera=new();
    private readonly ModelGrab grab=new();
    private bool directGrab=true;
    private readonly Stopwatch clock=Stopwatch.StartNew();
    private readonly List<double> intervals=new(512);
    private DynamicQuality quality;
    private ViewerRenderSession? engine;
    private readonly bool unified;
    private readonly ViewerDeviceProfile deviceProfile;
    private readonly int? explicitObjectBudget;
    // Optional host-owned controls, invoked inside the main panel on the SK frame thread.
    public Action? DrawHostControls { get; set; }
    private bool showMonitor;
    private string cameraStatus="";
    private float objectScale=.375f;
    private bool overview;
    private (Pose Pose,float Scale,float Pitch,float Yaw,float Roll) overviewReturn;
    private string? pendingPath,activePath;
    private int capacity,steps,referenceIndex;
    private ReferenceCamera[] references=[];
    private System.Numerics.Vector3 sourceUp=System.Numerics.Vector3.UnitY;
    private ModelNormalization normalization;
    private Pose pose,mainPanel,movePanel,modelsPanel,monitorPanel;
    private bool placed,showMove,showModels,sceneMode,draw=true,disposed;
    private float scale=1,pitch,yaw,roll,step=.5f;
    private double lastFrame,lastReport;
    private string status="Choose a model",fps="Measuring",lastMode="";
    public DynamicViewer(Shader shader,DynamicQuality quality,string settingsPath,string? initialPath,string? modelDirectory,
        bool xr,Action<string> report,float size=.8f,bool flip=false,float trim=0,float fov=60)
        :this(shader,quality,settingsPath,initialPath,modelDirectory,xr,report,false,size,flip,trim,fov) {}
    public DynamicViewer(Shader shader,DynamicQuality quality,string settingsPath,string? initialPath,string? modelDirectory,
        bool xr,Action<string> report,bool unified,float size=.8f,bool flip=false,float trim=0,float fov=60,
        ViewerDeviceProfile deviceProfile=ViewerDeviceProfile.Baseline,int? explicitObjectBudget=null,string[]? bundledSamples=null) {
        quality.Validate();this.shader=shader;this.quality=quality;this.settingsPath=settingsPath;this.modelDirectory=modelDirectory;
        this.xr=xr;this.report=report;this.size=size;this.flip=flip;this.trim=trim;this.fov=fov;startupScale=xr?quality.RenderScale:1;
        this.unified=unified;this.deviceProfile=deviceProfile;this.explicitObjectBudget=explicitObjectBudget;
        this.bundledSamples=bundledSamples??[];
        if(explicitObjectBudget is <1 or >DynamicQuality.MaxBudget)throw new ArgumentOutOfRangeException(nameof(explicitObjectBudget));
        startupPreset=quality;sceneStartupBudget=quality.Budget;
        sceneBudgetLimit=unified?Math.Max(ViewerObjectQuality.InitialTotal(deviceProfile,quality.Budget),ViewerQualityPresets.SceneCap(quality,xr)):ViewerQualityPresets.SceneCap(quality,xr);
        if(unified)report($"ViewerDevice profile={deviceProfile} object_multiplier={ViewerObjectQuality.Multiplier(deviceProfile)} total_budget={sceneBudgetLimit} scene_budget={sceneStartupBudget} object_override={explicitObjectBudget?.ToString()??"none"}");
        pendingPath=initialPath;showModels=!unified||initialPath!=null;Refresh();
    }
    private Vec3 Forward(){var f=Input.Head.Forward;f=new Vec3(f.x,0,f.z);return f.Length>.001f?f/f.Length:new Vec3(0,0,-1);}
    private Pose Panel(float side,float up,float front) {
        var h=Input.Head;var f=Forward();var r=new Vec3(-f.z,0,f.x);var p=h.position+f*front+r*side+new Vec3(0,up,0);return new Pose(p,Quat.LookAt(p,h.position));
    }
    private void PlacePanels(){
        if(unified){mainPanel=Panel(.33f,.16f,.78f);modelsPanel=movePanel=monitorPanel=globalPanel=Panel(-.33f,.16f,.78f);}
        else {mainPanel=Panel(.47f,.18f,.78f);modelsPanel=Panel(-.48f,.18f,.78f);movePanel=Panel(-.48f,-.23f,.78f);globalPanel=Panel(.48f,-.23f,.78f);monitorPanel=Panel(0,.32f,1f);}
    }
    private void Place(){grab.Reset();overview=false;var h=Input.Head;pose=new Pose(h.position+Forward()*(sceneMode?2f:.45f)-new Vec3(0,sceneMode?1f:.25f,0),Quat.Identity);scale=sceneMode?10:objectScale;pitch=yaw=roll=0;}
    private System.Numerics.Quaternion HeadHeading(){var h=Input.Head;return ViewerHome.Heading(h.Forward,System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitX,(System.Numerics.Quaternion)h.orientation));}
    private void SaveHome(){if(activePath==null||engine==null||overview)return;try{var v=ViewerHome.Capture(pose.position,pose.orientation,scale,pitch,yaw,roll,sceneMode,ViewerHome.Stamp(activePath,normalization),Input.Head.position,HeadHeading());v.Save(ViewerHome.PathFor(settingsPath,activePath,sceneMode));status="Home saved";}catch(Exception e){status=e.Message;report(status);}}
    private bool GoHome(bool quiet=false){if(activePath==null||engine==null)return false;try{var path=ViewerHome.PathFor(settingsPath,activePath,sceneMode);if(!File.Exists(path)){if(!quiet)status="No saved home";return false;}var v=ViewerHome.Load(path);if(v.Scene!=sceneMode||v.ModelStamp!=ViewerHome.Stamp(activePath,normalization))throw new InvalidDataException("Home belongs to a different model version/fit.");var t=v.Restore(Input.Head.position,HeadHeading());pose=new Pose(t.Position,t.Rotation);scale=v.Scale;pitch=v.Pitch;yaw=v.Yaw;roll=v.Roll;overview=false;grab.Reset();engine.RefreshSelection();status="Home restored";return true;}catch(Exception e){status=e.Message;report(status);return false;}}
    private void ToggleOverview(){if(engine==null||!sceneMode)return;if(overview){(pose,scale,pitch,yaw,roll)=overviewReturn;overview=false;}else{overviewReturn=(pose,scale,pitch,yaw,roll);var h=Input.Head;pose=new Pose(h.position+Forward()*.9f-new Vec3(0,.2f,0),pose.orientation);scale=objectScale*2;overview=true;}grab.Reset();engine.RefreshSelection();}
    private static (Pose Pose,float Scale) ReferencePlacement(ReferenceCamera reference,ModelNormalization norm,System.Numerics.Vector3 up) {
        var head=Input.Head;
        var t=LiveViewTransform.AlignNormalizedLevel(reference,norm,up,head.position,head.orientation);
        return (new Pose(t.Position,t.Rotation),t.Scale);
    }
    private bool ApplyReference(int? requestedIndex=null) {
        int index=requestedIndex??referenceIndex;
        if(engine==null||index<0||index>=references.Length)return false;
        try {
            var t=ReferencePlacement(references[index],normalization,sourceUp);
            referenceIndex=index;sceneMode=true;overview=false;grab.Reset();pitch=yaw=roll=0;scale=t.Scale;pose=t.Pose;
            engine.RefreshSelection();
            report($"Reference camera {referenceIndex+1}/{references.Length}: {references[referenceIndex].Name}, scale={scale:G6}");
            return true;
        }catch(Exception e){report("Reference alignment failed: "+e.Message);return false;}
    }
    private string CameraMode=>engine is {IsDynamic:false}?engine.Mode.ToString():referenceSelection?"Screen Area (v0.1.4 intrinsics)":"Screen Area (configured intrinsics)";
    public void Step() {
        var info=SK.System;int w=info.displayWidth,h=info.displayHeight;
        if(w<=0||h<=0||++steps<3){lastFrame=0;return;}
        if(!placed){Place();PlacePanels();placed=true;}
        if(pendingPath!=null){if(unified&&modelDirectory!=null){selectedScene=ViewerModelCatalog.SuggestedScene(modelDirectory,pendingPath);Refresh();}SelectModel(pendingPath);pendingPath=null;}
        FinishRemote();FinishLoad();
        double now=clock.Elapsed.TotalSeconds;if(lastFrame>0)intervals.Add((now-lastFrame)*1000);lastFrame=now;
        var stat=engine?.Statistics;
        if(unified)DrawUnifiedMain();
        else {
            UI.WindowBegin("Dynamic Gaussian viewer",ref mainPanel,new Vec2(.36f,0));
            UI.Label(status);UI.Label(fps);stat=engine?.Statistics;
            DrawHostControls?.Invoke();
            if(stat!=null)UI.Label($"{(sceneMode?"Scene":"Object")} | {engine!.Mode} | N {stat.SelectedCount:N0}/{stat.SourceCount:N0}");
            if(modelDirectory!=null&&UI.Button("Models"))showModels=!showModels;
            if(engine!=null){
                if(engine.CanAnimate){UI.Label(engine.ClipLabel);if(UI.Button(engine.Playing?"Pause animation":"Play animation"))engine.ToggleAnimation();UI.SameLine();if(UI.Button("Restart"))engine.RestartAnimation();if(engine.ClipCount>1&&UI.Button("Next clip"))engine.NextClip();}
                if(UI.Button(sceneMode?"Navigation / transform":"Object control"))showMove=!showMove;
                if(UI.Button("Save Home"))SaveHome();UI.SameLine();if(UI.Button("Go Home"))GoHome();
                if(sceneMode&&UI.Button(overview?"Return from overview":"Overview"))ToggleOverview();
                if(!overview&&sceneMode&&references.Length>0&&UI.Button("Return to camera"))ApplyReference();
                if(!sceneMode&&UI.Button("Bring to hand")){Place();engine.RefreshSelection();}
            }
            if(UI.Button(showGlobal?"Close quality":"Quality"))showGlobal=!showGlobal;
            if(UI.Button("Monitor"))showMonitor=!showMonitor;
            if(UI.Button(draw?"Draw: ON":"Draw: OFF")){draw=!draw;grab.Reset();if(draw)engine?.RefreshSelection();}
            if(UI.Button("Recenter panels"))PlacePanels();
            if(UI.Button("Exit"))SK.Quit();UI.WindowEnd();
        }
        DrawModelPicker();
        stat=engine?.Statistics; // scene selection/removal may have changed the active entry
        if(showMonitor){UI.WindowBegin("Performance monitor",ref monitorPanel,new Vec2(.35f,0));if(unified){if(UI.Button("Close"))CloseDetails();UI.Label($"Scene N {DrawnCount:N0} | reserved {SceneReserved:N0}");}UI.Label(fps);UI.Label(CameraMode);UI.Label(cameraStatus);
            if(stat!=null&&engine!.IsDynamic){UI.Label($"N {stat.SelectedCount:N0}/{stat.SourceCount:N0} | eligible {stat.EligibleCount:N0}");UI.Label($"Select {stat.SelectMilliseconds:F1} / commit {stat.CommitMilliseconds:F1} ms");UI.Label($"Prepare {stat.PrepareMilliseconds:F1} / sort {stat.SortMilliseconds:F1} ms");if(stat.Selecting)UI.Label($"Selecting... {stat.PendingAgeMilliseconds:F0} ms");if(stat.HoldingPrevious)UI.Label("Empty result: keeping previous set");UI.Label($"View error {stat.ViewErrorDegrees:F1} deg | empty {stat.EmptyResults}");if(stat.Error!=null)UI.Label(stat.Error);}
            else if(stat!=null){UI.Label($"N {stat.SelectedCount:N0}/{stat.SourceCount:N0} | sort {stat.SortMilliseconds:F1} ms");UI.Label($"Pose upload {engine!.PoseMilliseconds:F1} ms");}UI.WindowEnd();}
        var beforeTransform=(pose.position,pose.orientation,scale,pitch,yaw,roll);
        if(showMove&&engine!=null&&!overview) {
            UI.WindowBegin(sceneMode?"Scene navigation":"Object transform",ref movePanel,new Vec2(.33f,0));
            if(unified){if(UI.Button("Close"))CloseDetails();UI.Label($"#{activeId} {ShortName(Path.GetFileName(activePath!),26)}");
                UI.Label($"World position {pose.position.x:F2}, {pose.position.y:F2}, {pose.position.z:F2} m");
                if(UI.Button("Save Home"))SaveHome();UI.SameLine();if(UI.Button("Go Home"))GoHome();
                UI.Label(status);
            }
            if(!sceneMode&&xr){if(UI.Button(directGrab?"Hand grab: ON":"Hand grab: OFF")){directGrab=!directGrab;grab.Reset();}
                if(UI.Button("Bring within reach")){Place();engine?.RefreshSelection();}}
            if(references.Length>0&&sceneMode){
                // Unified camera controls live below the background row, independently of selection.
                if(!unified){
                    UI.Label($"Camera {referenceIndex+1}/{references.Length}: {references[referenceIndex].Name}");
                    if(UI.Button("Previous view"))ApplyReference(ViewerCameraNavigation.Offset(referenceIndex,references.Length,-1));
                    UI.SameLine();if(UI.Button("Next view"))ApplyReference(ViewerCameraNavigation.Offset(referenceIndex,references.Length,1));
                    if(UI.Button("First view"))ApplyReference(0);
                }
                float nominal=1f/normalization.Scale;
                float relative=scale/nominal;
                UI.Label($"Scene scale {relative:F2} m/unit");
                if(UI.HSlider("Scene scale",ref relative,.2f,5f,.05f)){
                    // Preserve the viewer's current position in source coordinates while scaling.
                    var headPosition=Input.Head.position;float nextScale=relative*nominal;
                    pose.position=headPosition+(pose.position-headPosition)*(nextScale/scale);scale=nextScale;
                }
            }else{
                UI.Label($"Scale {scale:F2}");UI.HSlider("Scale",ref scale,.2f,sceneMode?50f:5f,unified&&!sceneMode ? .01f : .1f);
            }
            if(sceneMode&&references.Length>0)UI.Label("Level: camera mean up (estimated)");
            UI.Label($"Pitch {pitch:F0}");UI.HSlider("Pitch",ref pitch,-180,180,unified||sceneMode?1:5);
            UI.Label($"Yaw {yaw:F0}");UI.HSlider("Yaw",ref yaw,-180,180,unified?1:5);
            UI.Label($"Roll {roll:F0}");UI.HSlider("Roll",ref roll,-180,180,unified||sceneMode?1:5);
            UI.Label(unified?$"Move step {step:F2} m":$"Move step {step:F1} m");UI.HSlider("Step",ref step,unified ? .01f : .1f,2f,unified ? .01f : .1f);
            var f=Forward();var r=new Vec3(-f.z,0,f.x);float sign=sceneMode?-1:1;
            if(UI.Button("Forward"))pose.position+=f*step*sign;
            UI.SameLine();if(UI.Button("Back"))pose.position-=f*step*sign;
            if(UI.Button("Left"))pose.position-=r*step*sign;
            UI.SameLine();if(UI.Button("Right"))pose.position+=r*step*sign;
            if(UI.Button("Up"))pose.position+=new Vec3(0,step*sign,0);
            UI.SameLine();if(UI.Button("Down"))pose.position-=new Vec3(0,step*sign,0);
            if(UI.Button("Reset transform")){if(!sceneMode||!ApplyReference()){Place();engine?.RefreshSelection();}}UI.WindowEnd();
        }
        if(showGlobal)DrawGlobalPanel();
        if(!beforeTransform.Equals((pose.position,pose.orientation,scale,pitch,yaw,roll)))grab.Reset();
        SelectObjectOnPinch();
        if(xr&&directGrab&&!sceneMode&&draw&&engine!=null)grab.Step(ref pose,ref scale,Quat.FromAngles(pitch,yaw,roll));
        if((engine!=null&&draw)||(unified&&parked.Any(m=>m.Visible))) {
            var view=camera.Capture(xr,w,h,fov);
            if(unified&&parked.Count>0)DrawSceneFrame(view);else DrawActive(view);
        }
        if(now-lastReport>=2&&intervals.Count>0){intervals.Sort();double P(double p)=>intervals[Math.Clamp((int)Math.Ceiling(p*intervals.Count)-1,0,intervals.Count-1)];
            fps=$"FPS {1000/intervals.Average():F1} | P95 {P(.95):F1} ms | P99 {P(.99):F1} ms";
            if(engine is {IsDynamic:true}){var s=engine.Statistics;report($"v0.2.1 {fps} N={s.SelectedCount} budget={quality.Budget} kernel={quality.SelectionKernelName} heap={(quality.DedicatedSelectionHeap?"fixed":"standard")} camera={CameraMode} display={w}x{h} scale={startupScale:F2} select_ms={s.SelectMilliseconds:F2} prepare_ms={s.PrepareMilliseconds:F2} commit_ms={s.CommitMilliseconds:F2} sort_ms={s.SortMilliseconds:F2} keep={s.Retention:F3} updates={s.Updates} discarded={s.Discarded} request_age_ms={s.RequestAgeMilliseconds:F1} selecting={s.Selecting} pending_age_ms={s.PendingAgeMilliseconds:F1} view_error_deg={s.ViewErrorDegrees:F1} eligible={s.EligibleCount} empty_results={s.EmptyResults} holding_previous={s.HoldingPrevious} managed_bytes={GC.GetTotalMemory(false)}");}
            else if(engine!=null){var s=engine.Statistics;report($"Unified {engine.Mode} {fps} N={s.SelectedCount}/{s.SourceCount} display={w}x{h} scale={startupScale:F2} sort_ms={s.SortMilliseconds:F2} pose_ms={engine.PoseMilliseconds:F2}");}
            if(unified&&SceneCount>0)report($"Scene {fps} models={SceneCount} visible={VisibleCount} N={DrawnCount} reserved={SceneReserved}/{sceneBudgetLimit} managed_bytes={GC.GetTotalMemory(false)}");
            // The active entry is a UI selection, not necessarily the background.
            // Report every visible dynamic session without changing its update/draw path.
            if(engine is {IsDynamic:true}&&draw)ReportSelectionTiming(activeId,sceneMode,engine);
            if(unified)foreach(var m in parked)
                if(m.Visible&&m.Session.IsDynamic)ReportSelectionTiming(m.Id,m.SceneMode,m.Session);
            if(engine is {Experiment:not null}&&draw)ReportObjectExperiment(activeId,engine);
            if(unified)foreach(var m in parked)if(m.Visible&&m.Session.Experiment!=null)ReportObjectExperiment(m.Id,m.Session);
            intervals.Clear();lastReport=now;}
    }
    private void ReportObjectExperiment(int id,ViewerRenderSession session) {
        var s=session.Statistics;
        report(FormattableString.Invariant($"ObjectTiming id={id} mode={session.Experiment!.Mode} N={s.SelectedCount} reserved={session.ReservedCount} {fps} sort_ms={s.SortMilliseconds:F2} index_upload_ms={session.IndexUploadMilliseconds:F2} data_upload_ms={session.DataUploadMilliseconds:F2} select_ms={s.SelectMilliseconds:F2} prepare_ms={s.PrepareMilliseconds:F2} commit_ms={s.CommitMilliseconds:F2} keep={s.Retention:F3} updates={s.Updates} view_error_deg={s.ViewErrorDegrees:F2} managed_bytes={GC.GetTotalMemory(false)}"));
    }
    private void ReportSelectionTiming(int id,bool scene,ViewerRenderSession session) {
        var s=session.Statistics;
        report(FormattableString.Invariant($"SelectionTiming id={id} scene={scene} N={s.SelectedCount} reserved={session.ReservedCount} source={s.SourceCount} applied={s.HasAppliedSelection} selecting={s.Selecting} select_ms={s.SelectMilliseconds:F2} prepare_ms={s.PrepareMilliseconds:F2} commit_ms={s.CommitMilliseconds:F2} sort_ms={s.SortMilliseconds:F2} request_age_ms={s.RequestAgeMilliseconds:F1} pending_age_ms={s.PendingAgeMilliseconds:F1} applied_age_ms={s.AppliedRequestAgeMilliseconds:F1} resident_age_ms={s.ResidentDataAgeMilliseconds:F1} first_draw_submit_age_ms={s.FirstDrawSubmitAgeMilliseconds:F1} view_error_deg={s.ViewErrorDegrees:F1} view_error_source_units={s.ViewPositionErrorSourceUnits:F5} keep={s.Retention:F3} updates={s.Updates} discarded={s.Discarded} empty_results={s.EmptyResults} holding_previous={s.HoldingPrevious}"));
    }
    public void Dispose(){if(disposed)return;disposed=true;CancelRemote();try{remoteWork?.GetAwaiter().GetResult();}catch{}finally{remoteCancel?.Dispose();}loadCancel?.Cancel();try{loading?.GetAwaiter().GetResult();}catch(Exception e){report("Load shutdown: "+e.Message);}finally{loadCancel?.Dispose();DisposeScene();}}
}
