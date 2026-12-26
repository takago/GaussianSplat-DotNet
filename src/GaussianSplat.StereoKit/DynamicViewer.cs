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
    private ViewerRenderMode selectedMode=ViewerRenderMode.Auto;
    private sealed record LoadResult(ViewerModelData Model,ReferenceCamera[] Cameras,string CameraStatus);
    private Task<LoadResult>? loading;
    private string? selectedPath,loadingPath;
    private CameraImporter.Candidate[] candidates=[];
    private int cameraIndex;
    private bool selectedScene,restoreHome=true,showMonitor,advanced;
    private bool loadingScene,loadingRestore;
    private string cameraStatus="";
    private float objectScale=.375f;
    private bool overview;
    private (Pose Pose,float Scale,float Pitch,float Yaw,float Roll) overviewReturn;
    private CancellationTokenSource? loadCancel;
    private string? pendingPath,activePath;
    private int capacity,steps,page,referenceIndex;
    private ReferenceCamera[] references=[];
    private System.Numerics.Vector3 sourceUp=System.Numerics.Vector3.UnitY;
    private ModelNormalization normalization;
    private string[] files=[];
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
        pendingPath=initialPath;showModels=true;Refresh();
    }
    private void Refresh() {
        if(modelDirectory==null)return;
        files=LocalModelFiles.Discover(modelDirectory,includeGlb:unified);page=0;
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
    private void SelectModel(string path){
        selectedPath=path;loadOptions=false;selectedMode=unified?ViewerRenderMode.Auto:ViewerRenderMode.Dynamic;
        candidates=unified&&ViewerRenderPolicy.IsGlb(path)?[]:CameraImporter.Discover(path);
        cameraIndex=Array.FindIndex(candidates,c=>!c.Shared);if(cameraIndex<0&&candidates.Length>0&&files.Length==1)cameraIndex=0;
        selectedScene=cameraIndex>=0;showModels=true;
    }
    private System.Numerics.Quaternion HeadHeading(){var h=Input.Head;return ViewerHome.Heading(h.Forward,System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitX,(System.Numerics.Quaternion)h.orientation));}
    private void SaveHome(){if(activePath==null||engine==null||overview)return;try{var v=ViewerHome.Capture(pose.position,pose.orientation,scale,pitch,yaw,roll,sceneMode,ViewerHome.Stamp(activePath,normalization),Input.Head.position,HeadHeading());v.Save(ViewerHome.PathFor(settingsPath,activePath,sceneMode));status="Home saved";}catch(Exception e){status=e.Message;report(status);}}
    private bool GoHome(bool quiet=false){if(activePath==null||engine==null)return false;try{var path=ViewerHome.PathFor(settingsPath,activePath,sceneMode);if(!File.Exists(path)){if(!quiet)status="No saved home";return false;}var v=ViewerHome.Load(path);if(v.Scene!=sceneMode||v.ModelStamp!=ViewerHome.Stamp(activePath,normalization))throw new InvalidDataException("Home belongs to a different model version/fit.");var t=v.Restore(Input.Head.position,HeadHeading());pose=new Pose(t.Position,t.Rotation);scale=v.Scale;pitch=v.Pitch;yaw=v.Yaw;roll=v.Roll;overview=false;grab.Reset();engine.RefreshSelection();status="Home restored";return true;}catch(Exception e){status=e.Message;report(status);return false;}}
    private void ToggleOverview(){if(engine==null||!sceneMode)return;if(overview){(pose,scale,pitch,yaw,roll)=overviewReturn;overview=false;}else{overviewReturn=(pose,scale,pitch,yaw,roll);var h=Input.Head;pose=new Pose(h.position+Forward()*.9f-new Vec3(0,.2f,0),pose.orientation);scale=objectScale*2;overview=true;}grab.Reset();engine.RefreshSelection();}
    private bool ApplyReference() {
        if(references.Length==0||engine==null)return false;
        try {
            var head=Input.Head;
            var t=LiveViewTransform.AlignNormalizedLevel(references[referenceIndex],normalization,sourceUp,head.position,head.orientation);
            sceneMode=true;overview=false;grab.Reset();pitch=yaw=roll=0;scale=t.Scale;pose=new Pose(t.Position,t.Rotation);
            engine.RefreshSelection();
            report($"Reference camera {referenceIndex+1}/{references.Length}: {references[referenceIndex].Name}, scale={scale:G6}");
            return true;
        }catch(Exception e){report("Reference alignment failed: "+e.Message);return false;}
    }
    private void BeginLoad(string path,bool add=false) {
        if(loading!=null)return;
        loadingAdd=unified&&add&&engine!=null;
        if(loadingAdd&&SceneCount>=ViewerSceneBudget.MaxModels){status="Scene model limit reached; remove a model";report(status);return;}
        int budget=ModelLoadBudget(loadingAdd);
        if(budget<=0){status="No scene budget left; remove a model or raise the scene cap";report(status);return;}
        loadingQuality=quality with {Budget=budget,RenderScale=unified?nextRenderScale:quality.RenderScale};
        loadCancel=new();var token=loadCancel.Token;loadingPath=path;loadingScene=selectedScene;loadingRestore=restoreHome;
        string? cameraPath=cameraIndex>=0&&cameraIndex<candidates.Length?candidates[cameraIndex].Path:null;
        string cache=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(settingsPath))!,"camera-cache");
        var mode=selectedMode;
        status="Loading "+Path.GetFileName(path);report(status);
        loading=Task.Run(()=>{var model=ViewerModelData.Load(path,mode,budget,size,flip,trim,token);token.ThrowIfCancellationRequested();
            ReferenceCamera[] refs=[];string message="No camera selected";
            if(cameraPath!=null&&!model.Normalization.FlipY){try{refs=CameraImporter.Load(cameraPath,cache);message=$"{refs.Length} cameras: {Path.GetFileName(cameraPath)}";}catch(Exception e){message="Camera ignored: "+e.Message;}}
            else if(cameraPath!=null)message="Camera ignored: mirrored model";
            token.ThrowIfCancellationRequested();return new LoadResult(model,refs,message);});
    }
    private void FinishLoad() {
        if(loading?.IsCompleted!=true)return;
        try {
            var result=loading.GetAwaiter().GetResult();loadCancel?.Token.ThrowIfCancellationRequested();var model=result.Model;
            var refs=result.Cameras;bool useRef=loadingScene&&refs.Length>0;
            var nextQuality=loadingQuality!;
            if(loadingAdd&&ViewerRenderPolicy.IsGlb(loadingPath!)&&model.SourceCount>model.Count)
                throw new InvalidOperationException($"GLB requires {model.SourceCount:N0} Gaussians; add budget {nextQuality.Budget:N0} is insufficient. Raise the scene cap or remove another model; per-model budget also applies.");
            int reserved=model.Mode==ViewerRenderMode.Dynamic?nextQuality.Budget:model.Count;
            if(unified&&reserved>AvailableBudget(loadingAdd))throw new InvalidOperationException("Scene reservation would exceed the total budget.");
            // Bound retained large CPU sources as well as allocated GPU slots.
            if(unified&&model.Mode==ViewerRenderMode.Dynamic) {
                long dynamicRecords=parked.Where(m=>m.Session.IsDynamic).Sum(m=>(long)m.Session.SourceCount);
                if(loadingAdd&&engine is {IsDynamic:true})dynamicRecords+=engine.SourceCount;
                if(dynamicRecords+model.SourceCount>DynamicGaussianSource.MaxRecords)throw new InvalidOperationException("Combined dynamic sources exceed the viewer record limit; remove a large model first.");
            }
            var nextUp=refs.Length>0?LiveViewTransform.EstimateUp(refs):System.Numerics.Vector3.UnitY;
            var replacement=new ViewerRenderSession(model,shader,nextQuality,useRef?refs[0]:null);
            if(loadingAdd)parked.Add(CaptureActive());else DisposeSession(engine);
            engine=replacement;quality=nextQuality;activeId=++nextSceneId;activePath=loadingPath;capacity=quality.Budget;sceneMode=loadingScene;referenceSelection=useRef&&replacement.IsDynamic;
            references=refs;referenceIndex=0;normalization=model.Normalization;sourceUp=nextUp;
            cameraStatus=result.CameraStatus;report(cameraStatus);if(referenceSelection)report($"Screen Area reference intrinsics {refs[0].Width}x{refs[0].Height}");
            var extent=model.Maximum-model.Minimum;objectScale=.30f/Math.Max(.0001f,Math.Max(extent.X,Math.Max(extent.Y,extent.Z)));objectScale=Math.Clamp(objectScale,.2f,3f);
            activeMinimum=model.Minimum;activeMaximum=model.Maximum;
            grab.SetBounds(activeMinimum,activeMaximum);directGrab=true;overview=false;step=.5f;
            status=$"{Path.GetFileName(activePath)} | {model.Mode} | {model.Count:N0}/{model.SourceCount:N0}";
            if(!(loadingRestore&&GoHome(true))&&!(sceneMode&&ApplyReference())){Place();OffsetNewObject();}
            if(cameraStatus.StartsWith("Camera ignored"))status=cameraStatus;report(status);draw=true;showModels=false;selectedPath=null;
            if(unified){CloseDetails();confirmRemoveId=0;report($"Scene {(loadingAdd?"added":"loaded")} #{activeId}; models={SceneCount} reserved={SceneReserved}/{sceneBudgetLimit}");}
        }catch(Exception e){status="Load error: "+e.Message;report(status);}
        finally{loading=null;loadingPath=null;loadingQuality=null;loadingAdd=false;loadCancel?.Dispose();loadCancel=null;}
    }
    private string CameraMode=>engine is {IsDynamic:false}?engine.Mode.ToString():referenceSelection?"Screen Area (v0.1.4 intrinsics)":"Screen Area (configured intrinsics)";
    public void Step() {
        var info=SK.System;int w=info.displayWidth,h=info.displayHeight;
        if(w<=0||h<=0||++steps<3){lastFrame=0;return;}
        if(!placed){Place();PlacePanels();placed=true;}
        if(pendingPath!=null){SelectModel(pendingPath);pendingPath=null;}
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
        if(showModels&&modelDirectory!=null) {
            UI.WindowBegin("Load model",ref modelsPanel,new Vec2(.35f,0));
            if(unified&&UI.Button("Close"))CloseDetails();
            if(loading!=null){UI.Label("Loading "+Path.GetFileName(loadingPath));if(UI.Button("Cancel loading"))loadCancel?.Cancel();}
            else if(selectedPath!=null){
                UI.Label(Path.GetFileName(selectedPath));
                if(!unified)UI.Label("Choose how to load:");
                if(unified){
                    if(ViewerRenderPolicy.IsGlb(selectedPath))UI.Label("Render: Auto (GLB / animation)");
                    else if(UI.Button("Render: "+selectedMode+" (change)"))selectedMode=selectedMode switch {ViewerRenderMode.Auto=>ViewerRenderMode.Fixed,ViewerRenderMode.Fixed=>ViewerRenderMode.Dynamic,_=>ViewerRenderMode.Auto};
                }
                if(UI.Button(selectedScene?"Object":"Object [selected]"))selectedScene=false;
                UI.SameLine();if(UI.Button(selectedScene?"Scene [selected]":"Scene"))selectedScene=true;
                if(unified&&UI.Button(loadOptions?"Hide load options":"Load options"))loadOptions=!loadOptions;
                if(!unified||loadOptions||selectedScene){
                    UI.Label(cameraIndex<0?"Camera: none":Path.GetFileName(candidates[cameraIndex].Path));
                    if(cameraIndex>=0&&candidates[cameraIndex].Shared)UI.Label("Shared camera file: verify it belongs to model");
                    if(candidates.Length>0&&UI.Button("Next camera / none"))cameraIndex=cameraIndex+1>=candidates.Length?-1:cameraIndex+1;
                    if(!unified||loadOptions){if(UI.Button(restoreHome?"Restore Home: ON":"Restore Home: OFF"))restoreHome=!restoreHome;}
                }
                if(selectedScene&&cameraIndex<0)UI.Label("No camera: start outside, use navigation");
                if(unified&&engine!=null){
                    UI.Label(loadOptions?$"Add budget {ModelLoadBudget(true):N0} | replace {ModelLoadBudget(false):N0}":$"Add budget {ModelLoadBudget(true):N0}");
                    if(SceneCount<ViewerSceneBudget.MaxModels&&ModelLoadBudget(true)>0){if(UI.Button("Add to scene"))BeginLoad(selectedPath,true);}
                    else UI.Label("Add unavailable: model or budget limit");
                    if(loadOptions&&UI.Button("Replace selected model"))BeginLoad(selectedPath);
                }else if(UI.Button("Load selected model"))BeginLoad(selectedPath);
                if(UI.Button("Back to models"))selectedPath=null;
            }else{
                if(UI.Button("Refresh"))Refresh();
                for(int i=page*6;i<Math.Min(files.Length,page*6+6);i++)if(UI.Button(unified?$"{i+1}. {ShortName(Path.GetFileName(files[i]),25)}":Path.GetRelativePath(modelDirectory,files[i])))SelectModel(files[i]);
                if(page>0&&UI.Button("Previous"))page--;
                if((page+1)*6<files.Length&&UI.Button("Next"))page++;
            }
            UI.WindowEnd();
        }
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
            if(engine is {IsDynamic:true}){var s=engine.Statistics;report($"v0.1.5 {fps} N={s.SelectedCount} budget={quality.Budget} camera={CameraMode} display={w}x{h} scale={startupScale:F2} select_ms={s.SelectMilliseconds:F2} prepare_ms={s.PrepareMilliseconds:F2} commit_ms={s.CommitMilliseconds:F2} sort_ms={s.SortMilliseconds:F2} keep={s.Retention:F3} updates={s.Updates} discarded={s.Discarded} request_age_ms={s.RequestAgeMilliseconds:F1} selecting={s.Selecting} pending_age_ms={s.PendingAgeMilliseconds:F1} view_error_deg={s.ViewErrorDegrees:F1} eligible={s.EligibleCount} empty_results={s.EmptyResults} holding_previous={s.HoldingPrevious} managed_bytes={GC.GetTotalMemory(false)}");}
            else if(engine!=null){var s=engine.Statistics;report($"Unified {engine.Mode} {fps} N={s.SelectedCount}/{s.SourceCount} display={w}x{h} scale={startupScale:F2} sort_ms={s.SortMilliseconds:F2} pose_ms={engine.PoseMilliseconds:F2}");}
            if(unified&&SceneCount>0)report($"Scene {fps} models={SceneCount} visible={VisibleCount} N={DrawnCount} reserved={SceneReserved}/{sceneBudgetLimit} managed_bytes={GC.GetTotalMemory(false)}");
            intervals.Clear();lastReport=now;}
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
        }
        if(xr&&!unified){UI.Label($"Render scale {rs:P0} (restart; active {startupScale:P0})");UI.HSlider("Resolution",ref rs,.5f,1,.05f);}
        if(!live||advanced){if(UI.Button(next.TightBounds?"Tight: ON":"Tight: OFF"))next=next with {TightBounds=!next.TightBounds};
            if(live&&UI.Button(next.StaticShader?"Static shader: ON":"Static shader: OFF"))next=next with {StaticShader=!next.StaticShader};}
        next=next with {Radius=radius,IntervalSeconds=interval,CostPenalty=cost,Margin=margin,Retention=retention,RenderScale=rs};
        try {
            if(UI.Button("Load settings")){next=DynamicQuality.Load(settingsPath);if(next.Budget>limit)throw new InvalidOperationException("Saved budget exceeds capacity; restart to apply");}
            if(UI.Button("Reset quality"))next=new DynamicQuality(Budget:Math.Min(50000,limit),RenderScale:xr ? .75f : 1);
            if(unified)next=next with {RenderScale=nextRenderScale};
            if(next!=quality){engine?.SetQuality(next);quality=next;}
            if(UI.Button("Save settings")){quality.Save(settingsPath);if(unified)startupPreset=quality;status="Saved settings";}
        }catch(Exception e){status=e.Message;report(status);}
        if(unified)UI.Label(status);
        UI.WindowEnd();
    }
    public void Dispose(){if(disposed)return;disposed=true;loadCancel?.Cancel();try{loading?.GetAwaiter().GetResult();}catch(Exception e){report("Load shutdown: "+e.Message);}finally{loadCancel?.Dispose();DisposeScene();}}
}
