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
    private readonly Action<string> report;
    private readonly DynamicCamera camera=new();
    private readonly ModelGrab grab=new();
    private bool directGrab=true;
    private readonly Stopwatch clock=Stopwatch.StartNew();
    private readonly List<double> intervals=new(512);
    private DynamicQuality quality;
    private ViewerRenderSession? engine;
    private readonly bool unified;
    // Optional host-owned controls, invoked inside the main panel on the SK frame thread.
    public Action? DrawHostControls { get; set; }
    private bool showMonitor,advanced;
    private string cameraStatus="";
    private float objectScale=.375f;
    private bool overview;
    private (Pose Pose,float Scale,float Pitch,float Yaw,float Roll) overviewReturn;
    private string? pendingPath,activePath;
    private int capacity,steps,referenceIndex;
    private ReferenceCamera[] references=[];
    private System.Numerics.Vector3 sourceUp=System.Numerics.Vector3.UnitY;
    private ModelNormalization normalization;
    private Pose pose,mainPanel,movePanel,qualityPanel,modelsPanel,monitorPanel;
    private bool placed,showMove,showQuality,showModels,sceneMode,draw=true,disposed;
    private float scale=1,pitch,yaw,roll,step=.5f;
    private double lastFrame,lastReport;
    private string status="Choose a model",fps="Measuring",lastMode="";
    public DynamicViewer(Shader shader,DynamicQuality quality,string settingsPath,string? initialPath,string? modelDirectory,
        bool xr,Action<string> report,float size=.8f,bool flip=false,float trim=0,float fov=60)
        :this(shader,quality,settingsPath,initialPath,modelDirectory,xr,report,false,size,flip,trim,fov) {}
    public DynamicViewer(Shader shader,DynamicQuality quality,string settingsPath,string? initialPath,string? modelDirectory,
        bool xr,Action<string> report,bool unified,float size=.8f,bool flip=false,float trim=0,float fov=60) {
        quality.Validate();this.shader=shader;this.quality=quality;this.settingsPath=settingsPath;this.modelDirectory=modelDirectory;
        this.xr=xr;this.report=report;this.size=size;this.flip=flip;this.trim=trim;this.fov=fov;startupScale=xr?quality.RenderScale:1;
        this.unified=unified;startupPreset=quality;nextRenderScale=quality.RenderScale;sceneStartupBudget=quality.Budget;sceneBudgetLimit=ViewerSceneBudget.Total(quality.Budget);
        pendingPath=initialPath;showModels=!unified||initialPath!=null;Refresh();
    }
    private Vec3 Forward(){var f=Input.Head.Forward;f=new Vec3(f.x,0,f.z);return f.Length>.001f?f/f.Length:new Vec3(0,0,-1);}
    private Pose Panel(float side,float up,float front) {
        var h=Input.Head;var f=Forward();var r=new Vec3(-f.z,0,f.x);var p=h.position+f*front+r*side+new Vec3(0,up,0);return new Pose(p,Quat.LookAt(p,h.position));
    }
    private void PlacePanels(){
        if(unified){mainPanel=Panel(.33f,.16f,.78f);modelsPanel=movePanel=qualityPanel=monitorPanel=globalPanel=Panel(-.33f,.16f,.78f);}
        else {mainPanel=Panel(.47f,.18f,.78f);modelsPanel=Panel(-.48f,.18f,.78f);movePanel=Panel(-.48f,-.23f,.78f);qualityPanel=Panel(.48f,-.23f,.78f);monitorPanel=Panel(0,.32f,1f);}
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
        FinishLoad();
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
                UI.SameLine();if(UI.Button("Quality"))showQuality=!showQuality;
                if(UI.Button("Save Home"))SaveHome();UI.SameLine();if(UI.Button("Go Home"))GoHome();
                if(sceneMode&&UI.Button(overview?"Return from overview":"Overview"))ToggleOverview();
                if(!overview&&sceneMode&&references.Length>0&&UI.Button("Return to camera"))ApplyReference();
                if(!sceneMode&&UI.Button("Bring to hand")){Place();engine.RefreshSelection();}
            }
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
        if(showQuality)QualityPanel();
        if(unified&&showGlobal)DrawGlobalPanel();
        if(!beforeTransform.Equals((pose.position,pose.orientation,scale,pitch,yaw,roll)))grab.Reset();
        SelectObjectOnPinch();
        if(xr&&directGrab&&!sceneMode&&draw&&engine!=null)grab.Step(ref pose,ref scale,Quat.FromAngles(pitch,yaw,roll));
        if((engine!=null&&draw)||(unified&&parked.Any(m=>m.Visible))) {
            var view=camera.Capture(xr,w,h,fov);
            if(unified&&parked.Count>0)DrawSceneFrame(view);else DrawActive(view);
        }
        if(now-lastReport>=2&&intervals.Count>0){intervals.Sort();double P(double p)=>intervals[Math.Clamp((int)Math.Ceiling(p*intervals.Count)-1,0,intervals.Count-1)];
            fps=$"FPS {1000/intervals.Average():F1} | P95 {P(.95):F1} ms | P99 {P(.99):F1} ms";
            if(engine is {IsDynamic:true}){var s=engine.Statistics;report($"v0.1.7 {fps} N={s.SelectedCount} budget={quality.Budget} kernel={quality.SelectionKernelName} heap={(quality.DedicatedSelectionHeap?"fixed":"standard")} camera={CameraMode} display={w}x{h} scale={startupScale:F2} select_ms={s.SelectMilliseconds:F2} prepare_ms={s.PrepareMilliseconds:F2} commit_ms={s.CommitMilliseconds:F2} sort_ms={s.SortMilliseconds:F2} keep={s.Retention:F3} updates={s.Updates} discarded={s.Discarded} request_age_ms={s.RequestAgeMilliseconds:F1} selecting={s.Selecting} pending_age_ms={s.PendingAgeMilliseconds:F1} view_error_deg={s.ViewErrorDegrees:F1} eligible={s.EligibleCount} empty_results={s.EmptyResults} holding_previous={s.HoldingPrevious} managed_bytes={GC.GetTotalMemory(false)}");}
            else if(engine!=null){var s=engine.Statistics;report($"Unified {engine.Mode} {fps} N={s.SelectedCount}/{s.SourceCount} display={w}x{h} scale={startupScale:F2} sort_ms={s.SortMilliseconds:F2} pose_ms={engine.PoseMilliseconds:F2}");}
            if(unified&&SceneCount>0)report($"Scene {fps} models={SceneCount} visible={VisibleCount} N={DrawnCount} reserved={SceneReserved}/{sceneBudgetLimit} managed_bytes={GC.GetTotalMemory(false)}");
            // The active entry is a UI selection, not necessarily the background.
            // Report every visible dynamic session without changing its update/draw path.
            if(engine is {IsDynamic:true}&&draw)ReportSelectionTiming(activeId,sceneMode,engine);
            if(unified)foreach(var m in parked)
                if(m.Visible&&m.Session.IsDynamic)ReportSelectionTiming(m.Id,m.SceneMode,m.Session);
            intervals.Clear();lastReport=now;}
    }
    private void ReportSelectionTiming(int id,bool scene,ViewerRenderSession session) {
        var s=session.Statistics;
        report(FormattableString.Invariant($"SelectionTiming id={id} scene={scene} N={s.SelectedCount} reserved={session.ReservedCount} source={s.SourceCount} applied={s.HasAppliedSelection} selecting={s.Selecting} select_ms={s.SelectMilliseconds:F2} prepare_ms={s.PrepareMilliseconds:F2} commit_ms={s.CommitMilliseconds:F2} sort_ms={s.SortMilliseconds:F2} request_age_ms={s.RequestAgeMilliseconds:F1} pending_age_ms={s.PendingAgeMilliseconds:F1} applied_age_ms={s.AppliedRequestAgeMilliseconds:F1} resident_age_ms={s.ResidentDataAgeMilliseconds:F1} first_draw_submit_age_ms={s.FirstDrawSubmitAgeMilliseconds:F1} view_error_deg={s.ViewErrorDegrees:F1} view_error_source_units={s.ViewPositionErrorSourceUnits:F5} keep={s.Retention:F3} updates={s.Updates} discarded={s.Discarded} empty_results={s.EmptyResults} holding_previous={s.HoldingPrevious}"));
    }
    private void QualityPanel() {
        if(loading!=null)return; // keep the load's captured budget and policy consistent
        var next=quality;float radius=next.Radius,interval=next.IntervalSeconds,cost=next.CostPenalty,margin=next.Margin,retention=next.Retention,rs=next.RenderScale;
        bool live=engine==null||engine.IsDynamic;
        int limit=engine is {IsDynamic:true}?capacity:AvailableBudget(false);
        UI.WindowBegin(unified?"Model quality":"Dynamic quality",ref qualityPanel,new Vec2(.34f,0));
        if(unified){if(UI.Button("Close"))CloseDetails();if(engine!=null)UI.Label($"#{activeId} {Path.GetFileName(activePath)}");}
        UI.Label(live?$"Budget {next.Budget:N0} / capacity {(engine==null?next.Budget:capacity):N0}":$"Next load budget {next.Budget:N0} (reload model)");
        if(UI.Button("Half budget"))next=next with {Budget=Math.Max(1,next.Budget/2)};
        if(UI.Button("Double budget"))next=next with {Budget=Math.Min(limit,next.Budget*2)};
        UI.Label($"Radius {radius:F2}");UI.HSlider("Radius",ref radius,1,3,.25f);
        if(live){
            UI.Label($"Interval {interval:F2}s");UI.HSlider("Interval",ref interval,.2f,3,.1f);
            if(UI.Button(advanced?"Hide advanced":"Advanced"))advanced=!advanced;
            if(advanced){UI.Label($"Cost {cost:F1}");UI.HSlider("Cost",ref cost,0,4,.25f);
                UI.Label($"Margin {margin:P0}");UI.HSlider("Margin",ref margin,0,.5f,.05f);
                UI.Label($"Retention {retention:P0}");UI.HSlider("Retention",ref retention,0,1,.05f);}
            if(UI.Button(next.Enabled?"Selection: live":"Selection: frozen"))next=next with {Enabled=!next.Enabled};
            if(sceneMode&&engine is {IsDynamic:true}) {
                if(UI.Button(next.PrefetchEnabled?"Prefetch: ON":"Prefetch: OFF"))next=next with {PrefetchEnabled=!next.PrefetchEnabled};
                if(advanced) {
                    if(UI.Button(next.DirectionalPrefetch?"Method: Directional":"Method: Dual camera"))
                        next=next with {DirectionalPrefetch=!next.DirectionalPrefetch};
                    float gain=next.PredictionGain,reserve=next.PrefetchFraction;
                    UI.Label($"Prediction gain {gain:P0}");UI.HSlider("Prediction gain",ref gain,0,1,.25f);
                    UI.Label($"Prefetch reserve {reserve:P0}");UI.HSlider("Prefetch reserve",ref reserve,0,.10f,.05f);
                    next=next with {PredictionGain=gain,PrefetchFraction=reserve};
                }
            }
            if(advanced&&UI.Button(next.JacobianSelection?"Kernel: Jacobian":next.FastSelection?"Kernel: Fast":"Kernel: Legacy"))
                next=next.JacobianSelection?next with {FastSelection=false,JacobianSelection=false}:
                    next.FastSelection?next with {JacobianSelection=true}:next with {FastSelection=true};
            if(advanced&&UI.Button(next.DedicatedSelectionHeap?"Heap: Fixed":"Heap: Standard"))next=next with {DedicatedSelectionHeap=!next.DedicatedSelectionHeap};
            if(advanced&&UI.Button(next.ProfileSelection?"Selection profile: ON":"Selection profile: OFF"))next=next with {ProfileSelection=!next.ProfileSelection};
        }
        if(xr&&!unified){UI.Label($"Render scale {rs:P0} (restart; active {startupScale:P0})");UI.HSlider("Resolution",ref rs,.5f,1,.05f);}
        if(!live||advanced){if(UI.Button(next.TightBounds?"Tight: ON":"Tight: OFF"))next=next with {TightBounds=!next.TightBounds};
            if(live&&UI.Button(next.StaticShader?"Static shader: ON":"Static shader: OFF"))next=next with {StaticShader=!next.StaticShader};}
        next=next with {Radius=radius,IntervalSeconds=interval,CostPenalty=cost,Margin=margin,Retention=retention,RenderScale=rs};
        try {
            if(UI.Button("Load settings")){next=DynamicQuality.Load(settingsPath);if(next.Budget>limit)throw new InvalidOperationException("Saved budget exceeds capacity; restart to apply");}
            if(UI.Button("Reset quality"))next=DynamicQuality.ViewerDefaults(budget:Math.Min(50000,limit),renderScale:unified&&xr ? .70f : xr ? .75f : 1);
            if(unified)next=next with {RenderScale=nextRenderScale};
            if(next!=quality){engine?.SetQuality(next);quality=next;}
            if(UI.Button("Save settings")){quality.Save(settingsPath);if(unified)startupPreset=quality;status="Saved settings";}
        }catch(Exception e){status=e.Message;report(status);}
        if(unified)UI.Label(status);
        UI.WindowEnd();
    }
    public void Dispose(){if(disposed)return;disposed=true;loadCancel?.Cancel();try{loading?.GetAwaiter().GetResult();}catch(Exception e){report("Load shutdown: "+e.Message);}finally{loadCancel?.Dispose();DisposeScene();}}
}
