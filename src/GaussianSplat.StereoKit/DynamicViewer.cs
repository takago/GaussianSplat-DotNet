using GaussianSplat.Core;
using StereoKit;
using System.Diagnostics;

namespace GaussianSplat.StereoKit;

/// <summary>Shared sample UI and frame loop; does not own SK initialization.</summary>
public sealed class DynamicViewer : IDisposable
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
    private DynamicGaussianRenderer? engine;
    private sealed record LoadResult(DynamicGaussianSource Source,ReferenceCamera[] Cameras,string CameraStatus);
    private Task<LoadResult>? loading;
    private string? selectedPath,loadingPath;
    private CameraImporter.Candidate[] candidates=[];
    private int cameraIndex;
    private bool selectedScene,restoreHome=true,showMonitor,advanced;
    private bool loadingScene,loadingRestore;
    private string cameraStatus="";
    private float objectScale=.375f;
    private bool overview,showOnline;
    private OnlineSample[] catalogue;
    private readonly string cataloguePath;
    private OnlineSample? onlineSelected;
    private string onlineCategory="Open",onlineStatus="Bundled catalogue";
    private int onlinePage;
    private bool confirmDelete;
    private Task<OnlineSample[]>? catalogueRefresh;
    private CancellationTokenSource? catalogueCancel;
    private Task<string>? download;
    private CancellationTokenSource? downloadCancel;
    private long downloaded,downloadTotal;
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
        bool xr,Action<string> report,float size=.8f,bool flip=false,float trim=0,float fov=60) {
        quality.Validate();this.shader=shader;this.quality=quality;this.settingsPath=settingsPath;this.modelDirectory=modelDirectory;
        this.xr=xr;this.report=report;this.size=size;this.flip=flip;this.trim=trim;this.fov=fov;startupScale=xr?quality.RenderScale:1;
        cataloguePath=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(settingsPath))!,"sample-catalogue.json");catalogue=OnlineSamples.LoadCached(cataloguePath);
        onlineStatus=File.Exists(cataloguePath)?"Local catalogue (refresh to update)":"Bundled catalogue";pendingPath=initialPath;showModels=true;Refresh();
    }
    private void Refresh() {
        if(modelDirectory==null)return;
        files=Directory.EnumerateFiles(modelDirectory).Where(p=>Path.GetExtension(p).ToLowerInvariant() is ".splat" or ".ply").Concat(OnlineSamples.LocalModels(modelDirectory)).OrderBy(p=>p,StringComparer.OrdinalIgnoreCase).ToArray();page=0;
    }
    private Vec3 Forward(){var f=Input.Head.Forward;f=new Vec3(f.x,0,f.z);return f.Length>.001f?f/f.Length:new Vec3(0,0,-1);}
    private Pose Panel(float side,float up,float front) {
        var h=Input.Head;var f=Forward();var r=new Vec3(-f.z,0,f.x);var p=h.position+f*front+r*side+new Vec3(0,up,0);return new Pose(p,Quat.LookAt(p,h.position));
    }
    private void PlacePanels(){mainPanel=Panel(.47f,.18f,.78f);modelsPanel=Panel(-.48f,.18f,.78f);movePanel=Panel(-.48f,-.23f,.78f);qualityPanel=Panel(.48f,-.23f,.78f);monitorPanel=Panel(0,.32f,1f);}
    private void Place(){grab.Reset();overview=false;var h=Input.Head;pose=new Pose(h.position+Forward()*(sceneMode?2f:.45f)-new Vec3(0,sceneMode?1f:.25f,0),Quat.Identity);scale=sceneMode?10:objectScale;pitch=yaw=roll=0;}
    private void SelectModel(string path){selectedPath=path;candidates=CameraImporter.Discover(path);cameraIndex=Array.FindIndex(candidates,c=>!c.Shared);if(cameraIndex<0&&candidates.Length>0&&files.Length==1)cameraIndex=0;selectedScene=cameraIndex>=0;showModels=true;showOnline=false;}
    private void BeginCatalogueRefresh(){if(catalogueRefresh!=null||download!=null)return;catalogueCancel=new();onlineStatus="Refreshing catalogue...";catalogueRefresh=OnlineSamples.RefreshAsync(catalogueCancel.Token,cataloguePath);}
    private void FinishCatalogueRefresh(){if(catalogueRefresh?.IsCompleted!=true)return;try{catalogue=catalogueRefresh.GetAwaiter().GetResult();onlineSelected=null;onlinePage=0;onlineStatus="Online catalogue updated";}catch(Exception e){onlineStatus="Refresh failed; using last catalogue: "+e.Message;report(onlineStatus);}finally{catalogueRefresh=null;catalogueCancel?.Dispose();catalogueCancel=null;}}
    private void BeginDownload(OnlineSample sample){if(download!=null||catalogueRefresh!=null||modelDirectory==null)return;downloadCancel=new();var token=downloadCancel.Token;Interlocked.Exchange(ref downloaded,0);Interlocked.Exchange(ref downloadTotal,0);var directory=modelDirectory;onlineStatus="Downloading "+sample.Name;download=Task.Run(()=>OnlineSamples.DownloadAsync(sample,directory,(n,t)=>{Interlocked.Exchange(ref downloaded,n);Interlocked.Exchange(ref downloadTotal,t??0);},token));}
    private void FinishDownload(){if(download?.IsCompleted!=true)return;try{var path=download.GetAwaiter().GetResult();Refresh();SelectModel(path);selectedScene=onlineSelected?.Mode=="Scene";status=onlineStatus="Sample verified and saved";}catch(Exception e){status=onlineStatus="Download: "+e.Message;report(status);}finally{download=null;downloadCancel?.Dispose();downloadCancel=null;}}
    private void OnlinePanel(){
        if(modelDirectory==null)return;
        UI.Label(onlineStatus);
        if(download!=null){long n=Interlocked.Read(ref downloaded),t=Interlocked.Read(ref downloadTotal);UI.Label(t>0?$"Current file {100.0*n/t:F0}%":$"Download {n/1048576.0:F1} MiB");if(UI.Button("Cancel download"))downloadCancel?.Cancel();return;}
        if(catalogueRefresh!=null){UI.Label("Updating sample list...");if(UI.Button("Cancel refresh"))catalogueCancel?.Cancel();return;}
        if(onlineSelected is OnlineSample sample){
            UI.Label(sample.Name+" / "+sample.Mode);UI.Label(sample.Author+" / "+sample.License);UI.Label(sample.Note);UI.Label("Source:");UI.Label(sample.SourceUrl);UI.Label("Terms:");UI.Label(sample.TermsUrl);
            var local=OnlineSamples.LocalPath(sample,modelDirectory);var transferred=Path.Combine(modelDirectory,sample.FileName);
            if(File.Exists(local)){
                if(UI.Button("Load downloaded model")){SelectModel(local);selectedScene=sample.Mode=="Scene";}
                if(activePath!=local&&UI.Button(confirmDelete?"Confirm delete downloaded files":"Delete download")){
                    if(confirmDelete){try{OnlineSamples.Delete(sample,modelDirectory);Refresh();onlineStatus="Download removed";}catch(Exception e){onlineStatus=e.Message;report(onlineStatus);}confirmDelete=false;}else confirmDelete=true;
                }
                if(confirmDelete&&UI.Button("Cancel delete"))confirmDelete=false;
                if(activePath==local)UI.Label("Load another model before deleting this one.");
            }else if(sample.CanDownload){if(UI.Button("Download from source"))BeginDownload(sample);}
            else UI.Label("Source guide only. Direct download not approved.");
            if(File.Exists(transferred)&&UI.Button("Load existing local file")){SelectModel(transferred);selectedScene=sample.Mode=="Scene";}
            if(UI.Button("Back to samples")){onlineSelected=null;confirmDelete=false;}
            return;
        }
        if(UI.Button(onlineCategory=="Open"?"Open [selected]":"Open")){onlineCategory="Open";onlinePage=0;}
        UI.SameLine();if(UI.Button(onlineCategory=="Research"?"Research [selected]":"Research")){onlineCategory="Research";onlinePage=0;}
        UI.Label(onlineCategory=="Open"?"Open / trial candidates":"Research / source guides");
        var entries=catalogue.Where(s=>s.Category==onlineCategory).ToArray();
        for(int i=onlinePage*5;i<Math.Min(entries.Length,onlinePage*5+5);i++)if(UI.Button(entries[i].Name+" / "+entries[i].Mode)){onlineSelected=entries[i];confirmDelete=false;}
        if(entries.Length==0)UI.Label("No entries in this category.");
        if(onlinePage>0&&UI.Button("Previous samples"))onlinePage--;
        if((onlinePage+1)*5<entries.Length&&UI.Button("Next samples"))onlinePage++;
        if(UI.Button("Refresh online catalogue"))BeginCatalogueRefresh();
        if(UI.Button("Back to models")){showOnline=false;onlineSelected=null;}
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
    private void BeginLoad(string path) {
        if(loading!=null||download!=null)return;
        loadCancel=new();var token=loadCancel.Token;loadingPath=path;loadingScene=selectedScene;loadingRestore=restoreHome;
        string? cameraPath=cameraIndex>=0&&cameraIndex<candidates.Length?candidates[cameraIndex].Path:null;
        string cache=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(settingsPath))!,"camera-cache");
        status="Loading "+Path.GetFileName(path);report(status);
        loading=Task.Run(()=>{var source=DynamicGaussianSource.Load(path,size,flip,trim,token);token.ThrowIfCancellationRequested();
            ReferenceCamera[] refs=[];string message="No camera selected";
            if(cameraPath!=null&&!source.Normalization.FlipY){try{refs=CameraImporter.Load(cameraPath,cache);message=$"{refs.Length} cameras: {Path.GetFileName(cameraPath)}";}catch(Exception e){message="Camera ignored: "+e.Message;}}
            else if(cameraPath!=null)message="Camera ignored: mirrored model";
            token.ThrowIfCancellationRequested();return new LoadResult(source,refs,message);});
    }
    private void FinishLoad() {
        if(loading?.IsCompleted!=true)return;
        try {
            var result=loading.GetAwaiter().GetResult();var source=result.Source;
            var refs=result.Cameras;bool useRef=loadingScene&&refs.Length>0;
            var replacement=new DynamicGaussianRenderer(source,shader,quality,quality.Budget,panelPriority:true,selectionReference:useRef?refs[0]:null);
            engine?.Dispose();engine=replacement;activePath=loadingPath;capacity=quality.Budget;sceneMode=loadingScene;referenceSelection=useRef;
            references=refs;referenceIndex=0;normalization=source.Normalization;sourceUp=refs.Length>0?LiveViewTransform.EstimateUp(refs):System.Numerics.Vector3.UnitY;
            cameraStatus=result.CameraStatus;report(cameraStatus);if(useRef)report($"Screen Area reference intrinsics {refs[0].Width}x{refs[0].Height}");
            var extent=source.Maximum-source.Minimum;objectScale=.30f/Math.Max(.0001f,Math.Max(extent.X,Math.Max(extent.Y,extent.Z)));objectScale=Math.Clamp(objectScale,.2f,3f);
            grab.SetBounds(source.Minimum,source.Maximum);directGrab=true;overview=false;
            status=$"{Path.GetFileName(activePath)} | {source.Count:N0}/{source.SourceCount:N0}";
            if(!(loadingRestore&&GoHome(true))&&!(sceneMode&&ApplyReference()))Place();
            if(cameraStatus.StartsWith("Camera ignored"))status=cameraStatus;report(status);draw=true;showModels=false;selectedPath=null;
        }catch(Exception e){status="Load error: "+e.Message;report(status);}
        finally{loading=null;loadingPath=null;loadCancel?.Dispose();loadCancel=null;}
    }
    private string CameraMode=>referenceSelection?"Screen Area (v0.1.4 intrinsics)":"Screen Area (configured intrinsics)";
    public void Step() {
        var info=SK.System;int w=info.displayWidth,h=info.displayHeight;
        if(w<=0||h<=0||++steps<3){lastFrame=0;return;}
        if(!placed){Place();PlacePanels();placed=true;}
        if(pendingPath!=null){SelectModel(pendingPath);pendingPath=null;}
        FinishLoad();FinishDownload();FinishCatalogueRefresh();
        double now=clock.Elapsed.TotalSeconds;if(lastFrame>0)intervals.Add((now-lastFrame)*1000);lastFrame=now;
        UI.WindowBegin("Dynamic Gaussian viewer",ref mainPanel,new Vec2(.36f,0));
        UI.Label(status);UI.Label(fps);var stat=engine?.Statistics;
        if(stat!=null)UI.Label($"{(sceneMode?"Scene":"Object")} | N {stat.SelectedCount:N0}/{stat.SourceCount:N0}");
        if(modelDirectory!=null&&UI.Button("Models"))showModels=!showModels;
        if(engine!=null){
            if(UI.Button(sceneMode?"Navigation / transform":"Object control"))showMove=!showMove;
            UI.SameLine();if(UI.Button("Quality"))showQuality=!showQuality;
            if(UI.Button("Save Home"))SaveHome();UI.SameLine();if(UI.Button("Go Home"))GoHome();
            if(sceneMode&&UI.Button(overview?"Return from overview":"Overview"))ToggleOverview();
            if(!overview&&sceneMode&&references.Length>0&&UI.Button("Return to camera"))ApplyReference();
            if(!sceneMode&&UI.Button("Bring to hand")){Place();engine.RefreshSelection();}
        }
        if(UI.Button("Monitor"))showMonitor=!showMonitor;
        if(UI.Button(draw?"Draw: ON":"Draw: OFF"))draw=!draw;
        if(UI.Button("Recenter panels"))PlacePanels();
        if(UI.Button("Exit"))SK.Quit();UI.WindowEnd();
        if(showModels&&modelDirectory!=null) {
            UI.WindowBegin("Load model",ref modelsPanel,new Vec2(.35f,0));
            if(loading!=null){UI.Label("Loading "+Path.GetFileName(loadingPath));if(UI.Button("Cancel loading"))loadCancel?.Cancel();}
            else if(showOnline)OnlinePanel();
            else if(selectedPath!=null){
                UI.Label(Path.GetFileName(selectedPath));UI.Label("Choose how to load:");
                if(UI.Button(selectedScene?"Object":"Object [selected]"))selectedScene=false;
                UI.SameLine();if(UI.Button(selectedScene?"Scene [selected]":"Scene"))selectedScene=true;
                UI.Label(cameraIndex<0?"Camera: none":Path.GetFileName(candidates[cameraIndex].Path));
                if(cameraIndex>=0&&candidates[cameraIndex].Shared)UI.Label("Shared camera file: verify it belongs to model");
                if(candidates.Length>0&&UI.Button("Next camera / none"))cameraIndex=cameraIndex+1>=candidates.Length?-1:cameraIndex+1;
                if(UI.Button(restoreHome?"Restore Home: ON":"Restore Home: OFF"))restoreHome=!restoreHome;
                if(selectedScene&&cameraIndex<0)UI.Label("No camera: start outside, use navigation");
                if(UI.Button("Load selected model"))BeginLoad(selectedPath);
                if(UI.Button("Back to models"))selectedPath=null;
            }else{
                if(UI.Button("Refresh"))Refresh();
                if(UI.Button("Online samples")){showOnline=true;onlineSelected=null;}
                for(int i=page*6;i<Math.Min(files.Length,page*6+6);i++)if(UI.Button(Path.GetDirectoryName(files[i])==modelDirectory?Path.GetFileName(files[i]):"Online: "+Path.GetFileName(files[i])))SelectModel(files[i]);
                if(page>0&&UI.Button("Previous"))page--;
                if((page+1)*6<files.Length&&UI.Button("Next"))page++;
            }
            UI.WindowEnd();
        }
        if(showMonitor){UI.WindowBegin("Performance monitor",ref monitorPanel,new Vec2(.35f,0));UI.Label(fps);UI.Label(CameraMode);UI.Label(cameraStatus);
            if(stat!=null){UI.Label($"N {stat.SelectedCount:N0}/{stat.SourceCount:N0} | eligible {stat.EligibleCount:N0}");UI.Label($"Select {stat.SelectMilliseconds:F1} / commit {stat.CommitMilliseconds:F1} ms");UI.Label($"Prepare {stat.PrepareMilliseconds:F1} / sort {stat.SortMilliseconds:F1} ms");if(stat.Selecting)UI.Label($"Selecting... {stat.PendingAgeMilliseconds:F0} ms");if(stat.HoldingPrevious)UI.Label("Empty result: keeping previous set");UI.Label($"View error {stat.ViewErrorDegrees:F1} deg | empty {stat.EmptyResults}");if(stat.Error!=null)UI.Label(stat.Error);}UI.WindowEnd();}
        var beforeTransform=(pose.position,pose.orientation,scale,pitch,yaw,roll);
        if(showMove&&engine!=null&&!overview) {
            UI.WindowBegin(sceneMode?"Scene navigation":"Object transform",ref movePanel,new Vec2(.33f,0));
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
                UI.Label($"Scale {scale:F2}");UI.HSlider("Scale",ref scale,.2f,sceneMode?50f:5f,.1f);
            }
            if(sceneMode&&references.Length>0)UI.Label("Level: camera mean up (estimated)");
            UI.Label($"Pitch {pitch:F0}");UI.HSlider("Pitch",ref pitch,-180,180,sceneMode?1:5);
            UI.Label($"Yaw {yaw:F0}");UI.HSlider("Yaw",ref yaw,-180,180,5);
            UI.Label($"Roll {roll:F0}");UI.HSlider("Roll",ref roll,-180,180,sceneMode?1:5);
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
            var view=camera.Capture(xr,w,h,fov);
            if(CameraMode!=lastMode){lastMode=CameraMode;report("Camera: "+lastMode);}
            engine.Update(Matrix.TRS(pose.position,pose.orientation*Quat.FromAngles(pitch,yaw,roll),scale),view);engine.Draw();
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
        if(UI.Button(advanced?"Hide advanced":"Advanced"))advanced=!advanced;
        if(advanced){UI.Label($"Cost {cost:F1}");UI.HSlider("Cost",ref cost,0,4,.25f);
        UI.Label($"Margin {margin:P0}");UI.HSlider("Margin",ref margin,0,.5f,.05f);
        UI.Label($"Retention {retention:P0}");UI.HSlider("Retention",ref retention,0,1,.05f);
        }
        if(xr){UI.Label($"Render scale {rs:P0} (restart; active {startupScale:P0})");UI.HSlider("Resolution",ref rs,.5f,1,.05f);}
        if(UI.Button(next.Enabled?"Selection: live":"Selection: fixed"))next=next with {Enabled=!next.Enabled};
        if(advanced){if(UI.Button(next.TightBounds?"Tight: ON":"Tight: OFF"))next=next with {TightBounds=!next.TightBounds};
        if(UI.Button(next.StaticShader?"Static shader: ON":"Static shader: OFF"))next=next with {StaticShader=!next.StaticShader};
        }
        next=next with {Radius=radius,IntervalSeconds=interval,CostPenalty=cost,Margin=margin,Retention=retention,RenderScale=rs};
        try {
            if(UI.Button("Load settings")){next=DynamicQuality.Load(settingsPath);if(engine!=null&&next.Budget>capacity)throw new InvalidOperationException("Saved budget exceeds capacity; restart to apply");}
            if(UI.Button("Reset quality"))next=new DynamicQuality(Budget:engine==null?50000:Math.Min(50000,capacity),RenderScale:xr ? .75f : 1);
            if(next!=quality){engine?.SetQuality(next);quality=next;}
            if(UI.Button("Save settings")){quality.Save(settingsPath);status="Saved settings";}
        }catch(Exception e){status=e.Message;report(status);}
        UI.WindowEnd();
    }
    public void Dispose(){if(disposed)return;disposed=true;catalogueCancel?.Cancel();try{catalogueRefresh?.GetAwaiter().GetResult();}catch(Exception e){report("Catalogue shutdown: "+e.Message);}finally{catalogueCancel?.Dispose();}downloadCancel?.Cancel();try{download?.GetAwaiter().GetResult();}catch(Exception e){report("Download shutdown: "+e.Message);}finally{downloadCancel?.Dispose();}loadCancel?.Cancel();try{loading?.GetAwaiter().GetResult();}catch(Exception e){report("Load shutdown: "+e.Message);}finally{loadCancel?.Dispose();engine?.Dispose();}}
}
