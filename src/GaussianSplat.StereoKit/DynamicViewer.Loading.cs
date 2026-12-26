using GaussianSplat.Core;
using StereoKit;

namespace GaussianSplat.StereoKit;

public sealed partial class DynamicViewer
{
    private sealed record LoadRequest(string Path,ViewerRenderMode Mode,bool Add,int ReplaceId,bool Scene,bool RestoreHome,
        DynamicQuality Quality,string? CameraPath,string Cache,string? ObjectQualityLabel,int RequestedBudget);
    private sealed record LoadResult(ViewerModelData Model,ReferenceCamera[] Cameras,string CameraStatus,double CpuLoadMs,long FileBytes);
    private LoadRequest? loadRequest;
    private Task<LoadResult>? loading;
    private CancellationTokenSource? loadCancel;
    private string? loadingPath=>loadRequest?.Path;
    private string? selectedPath;
    private CameraImporter.Candidate[] candidates=[];
    private int cameraIndex,page;
    private bool selectedScene,restoreHome=true;
    private string objectQualityPreference="Balanced";
    private string[] files=[];
    // All cache mutations stay on the UI thread. At most one bounded metadata job
    // is in flight; Refresh invalidates old results without blocking rendering.
    private readonly Dictionary<string,int?> pickerCounts=new(StringComparer.Ordinal);
    private int pickerGeneration;
    private Task<(int Generation, (string Path,int? Count)[] Counts)>? pickerCountWork;
    private void UpdatePickerCounts(IEnumerable<string> paths){
        if(pickerCountWork is {IsCompleted:true}){
            if(pickerCountWork.IsCompletedSuccessfully){
                var result=pickerCountWork.Result;
                if(result.Generation==pickerGeneration)foreach(var item in result.Counts)pickerCounts[item.Path]=item.Count;
            }
            pickerCountWork=null;
        }
        if(pickerCountWork!=null)return;
        var missing=paths.Distinct(StringComparer.Ordinal).Where(p=>!pickerCounts.ContainsKey(p)).Take(6).ToArray();
        if(missing.Length==0)return;
        int generation=pickerGeneration;
        pickerCountWork=Task.Run(()=>(generation,missing.Select(p=>(p,ViewerModelCount.TryRead(p))).ToArray()));
    }
    private string PickerCountLabel(string path)=>pickerCounts.TryGetValue(path,out int? n)?(n.HasValue?$"{n.Value:N0}":"?"):"...";


    private ViewerRenderMode EffectiveLoadMode(string path)=>unified
        ?ViewerRenderPolicy.ForPlacement(path,selectedScene):ViewerRenderMode.Dynamic;
    private void ChoosePlacement(bool scene){
        selectedScene=scene;
    }
    private void Refresh() {
        if(modelDirectory==null)return;
        files=unified?ViewerModelCatalog.Discover(modelDirectory,selectedScene):LocalModelFiles.Discover(modelDirectory);page=0;pickerCounts.Clear();pickerGeneration++;
    }
    private void SelectModel(string path){
        selectedPath=path;objectQualityPreference=explicitObjectBudget.HasValue?"Custom":"Balanced";
        candidates=unified&&ViewerRenderPolicy.IsGlb(path)?[]:CameraImporter.Discover(path);
        cameraIndex=Array.FindIndex(candidates,c=>!c.Shared);if(cameraIndex<0&&candidates.Length>0&&files.Length==1)cameraIndex=0;
        if(!unified)selectedScene=cameraIndex>=0;showModels=true;
    }
    private void BeginLoad(string path) {
        if(loading!=null)return;
        var plan=unified?PlanPlacement(selectedScene):default;
        bool adding=unified&&plan.RetainedCount>0;
        if(unified&&plan.RetainedCount>=ViewerSceneBudget.MaxModels){status="Scene model limit reached; remove a model";report(status);return;}
        var choice=unified&&!selectedScene?ResolveObjectQuality(path,plan):null;
        if(unified&&!selectedScene&&choice==null){status="Object quality unavailable; check source count or remaining budget";report(status);return;}
        int requestedBudget=choice?.Budget??sceneStartupBudget;
        int budget=unified?ViewerSceneBudget.LoadBudget(requestedBudget,plan.Remaining):ModelLoadBudget(false);
        if(budget<=0){status="No scene budget left; remove a model or raise the scene cap";report(status);return;}
        var nextQuality=startupPreset with {Budget=budget};
        string? cameraPath=cameraIndex>=0&&cameraIndex<candidates.Length?candidates[cameraIndex].Path:null;
        string cache=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(settingsPath))!,"camera-cache");
        var request=new LoadRequest(path,EffectiveLoadMode(path),adding,plan.ReplaceId,selectedScene,restoreHome,nextQuality,cameraPath,cache,choice?.Label,requestedBudget);
        loadRequest=request;loadCancel=new();var token=loadCancel.Token;
        status="Loading "+Path.GetFileName(path);report(status);
        loading=Task.Run(()=>PrepareLoad(request,token));
    }
    private LoadResult PrepareLoad(LoadRequest request,CancellationToken token) {
        long bytes=new FileInfo(request.Path).Length;
        var watch=System.Diagnostics.Stopwatch.StartNew();
        var experiment=unified&&!request.Scene&&!ViewerRenderPolicy.IsGlb(request.Path)&&modelDirectory!=null
            ?ObjectExperiment.LoadOptional(modelDirectory):null;
        var model=experiment!=null?ViewerModelData.LoadExperimental(request.Path,request.Quality,experiment,size,flip,trim,token)
            :unified&&!request.Scene?ViewerModelData.LoadObject(request.Path,request.Quality,size,flip,trim,token)
            :ViewerModelData.Load(request.Path,request.Mode,request.Quality.Budget,size,flip,trim,token);
        watch.Stop();
        if(request.ObjectQualityLabel=="Full"&&model.SourceCount>request.Quality.Budget)
            throw new InvalidDataException("Source count exceeds the Full budget; refresh the model list and try again.");
        token.ThrowIfCancellationRequested();
        ReferenceCamera[] refs=[];string message="No camera selected";
        if(request.CameraPath!=null&&!model.Normalization.FlipY){
            try{refs=CameraImporter.Load(request.CameraPath,request.Cache);message=$"{refs.Length} cameras: {Path.GetFileName(request.CameraPath)}";}
            catch(Exception e){message="Camera ignored: "+e.Message;}
        }else if(request.CameraPath!=null)message="Camera ignored: mirrored model";
        token.ThrowIfCancellationRequested();return new LoadResult(model,refs,message,watch.Elapsed.TotalMilliseconds,bytes);
    }
    private void FinishLoad() {
        if(loading?.IsCompleted!=true)return;
        var request=loadRequest!;bool adding=request.Add;
        try {
            var result=loading.GetAwaiter().GetResult();loadCancel?.Token.ThrowIfCancellationRequested();var model=result.Model;
            report(FormattableString.Invariant($"ModelLoad format={Path.GetExtension(request.Path)} file_bytes={result.FileBytes} source={model.SourceCount} retained={model.Count} cpu_load_ms={result.CpuLoadMs:F2} managed_heap_bytes={GC.GetTotalMemory(false)}"));
            var refs=result.Cameras;bool useRef=request.Scene&&refs.Length>0;
            var nextQuality=request.Quality;
            if(unified&&ViewerRenderPolicy.IsGlb(request.Path)&&model.SourceCount>model.Count)
                throw new InvalidOperationException($"GLB requires {model.SourceCount:N0} Gaussians; load budget {nextQuality.Budget:N0} is insufficient. Raise the scene cap or remove another model; per-model budget also applies.");
            int reserved=model.Mode==ViewerRenderMode.Dynamic?nextQuality.Budget:model.Count;
            if(unified&&reserved>PlanPlacement(request.Scene).Remaining)throw new InvalidOperationException("Scene reservation would exceed the total budget.");
            // Bound retained large CPU sources as well as allocated GPU slots.
            if(unified&&model.Mode==ViewerRenderMode.Dynamic) {
                long dynamicRecords=parked.Where(m=>m.Id!=request.ReplaceId&&m.Session.IsDynamic).Sum(m=>(long)m.Session.SourceCount);
                if(activeId!=request.ReplaceId&&engine is {IsDynamic:true})dynamicRecords+=engine.SourceCount;
                if(dynamicRecords+model.SourceCount>DynamicGaussianSource.MaxRecords)throw new InvalidOperationException("Combined dynamic sources exceed the viewer record limit; remove a large model first.");
            }
            var nextUp=refs.Length>0?LiveViewTransform.EstimateUp(refs):System.Numerics.Vector3.UnitY;
            var sessionWatch=System.Diagnostics.Stopwatch.StartNew();
            var replacement=new ViewerRenderSession(model,shader,nextQuality,useRef?refs[0]:null,request.ObjectQualityLabel);
            if(request.ObjectQualityLabel!=null)report(FormattableString.Invariant($"ObjectLoad profile={deviceProfile} preset={request.ObjectQualityLabel} requested={request.RequestedBudget} budget={nextQuality.Budget} mode={model.ObjectSelection?.ToString()??model.Mode.ToString()} experiment={model.Experiment!=null} valid={(model.ValidCount>0?model.ValidCount:model.SourceCount)} retained={model.Count} reserved={reserved} select_ms={model.SelectionMilliseconds:F2} model_ms={model.ModelPrepareMilliseconds:F2} data_upload_ms={replacement.DataUploadMilliseconds:F2} index_upload_ms={replacement.IndexUploadMilliseconds:F2}"));
            if(model.Experiment is {} experiment)report(FormattableString.Invariant($"ObjectExperiment mode={experiment.Mode} valid={model.ValidCount} source={model.SourceCount} retained={model.Count} budget={nextQuality.Budget} radius={nextQuality.Radius:F2} guard={(model.Mode==ViewerRenderMode.Dynamic||experiment.MatchDynamicGuard?"reject20":"none")} eligible={model.SelectionEligible} select_ms={model.SelectionMilliseconds:F2} model_ms={model.ModelPrepareMilliseconds:F2} session_ms={sessionWatch.Elapsed.TotalMilliseconds:F2} data_upload_ms={replacement.DataUploadMilliseconds:F2} index_upload_ms={replacement.IndexUploadMilliseconds:F2} managed_bytes={GC.GetTotalMemory(false)}"));
            if(unified)CommitPlacement(replacement,request.ReplaceId);else DisposeSession(engine);
            engine=replacement;quality=nextQuality;activeId=++nextSceneId;activePath=request.Path;capacity=quality.Budget;sceneMode=request.Scene;referenceSelection=useRef&&replacement.IsDynamic;
            int predictionId=activeId;
            if(replacement.IsDynamic) {
                var diagnostics=Environment.GetEnvironmentVariable("GSPLAT_PREDICTION_DIAGNOSTICS");
                replacement.SetDetailedPredictionDiagnostics(diagnostics=="1");
                if(diagnostics!="0")replacement.SetPredictionReporter(message=>report($"{message} id={predictionId}"));
            }
            references=refs;referenceIndex=0;normalization=model.Normalization;sourceUp=nextUp;
            cameraStatus=result.CameraStatus;report(cameraStatus);if(referenceSelection)report($"Screen Area reference intrinsics {refs[0].Width}x{refs[0].Height}");
            var extent=model.Maximum-model.Minimum;objectScale=.30f/Math.Max(.0001f,Math.Max(extent.X,Math.Max(extent.Y,extent.Z)));objectScale=Math.Clamp(objectScale,.2f,3f);
            activeMinimum=model.Minimum;activeMaximum=model.Maximum;
            grab.SetBounds(activeMinimum,activeMaximum);directGrab=true;overview=false;step=.5f;
            status=$"{Path.GetFileName(activePath)} | {model.ObjectSelection?.ToString()??model.Mode.ToString()} | {model.Count:N0}/{model.SourceCount:N0}";
            if(!(request.RestoreHome&&GoHome(true))&&!(sceneMode&&ApplyReference())){Place();OffsetNewObject(adding);}
            if(cameraStatus.StartsWith("Camera ignored"))status=cameraStatus;report(status);draw=true;showModels=false;selectedPath=null;
            if(unified){CloseDetails();confirmRemoveId=0;report($"Scene {(adding?"added":"loaded")} #{activeId}; models={SceneCount} reserved={SceneReserved}/{sceneBudgetLimit}");}
        }catch(Exception e){status="Load error: "+e.Message;report(status);}
        finally{loading=null;loadRequest=null;loadCancel?.Dispose();loadCancel=null;}
    }
    private void DrawModelPicker() {
        if(!showModels||modelDirectory==null)return;
        UI.WindowBegin(unified?(selectedScene?"Select Scene":"Add Object"):"Load model",ref modelsPanel,new Vec2(.35f,0));
        if(unified&&UI.Button("Close")){CloseDetails();UI.WindowEnd();return;}
        if(loading!=null){
            UI.Label("Loading "+Path.GetFileName(loadingPath));
            if(UI.Button("Cancel loading"))loadCancel?.Cancel();
        }else if(remoteMode){
            DrawRemotePicker();
        }else if(selectedPath!=null){
            UpdatePickerCounts([selectedPath]);
            DrawSelectedFile(selectedPath);
        }else{
            if(unified){
                if(selectedScene&&PlanPlacement(true).ReplaceId!=0&&UI.Button("No Scene (keep objects)")){RemoveBackground();CloseDetails();UI.WindowEnd();return;}
            }
            if(unified&&UI.Button("Server models")){OpenRemote();UI.WindowEnd();return;}
            if(UI.Button("Refresh"))Refresh();
            if(unified&&files.Length==0)UI.Label(selectedScene?"No files in scenes/":"No files in objects/");
            UpdatePickerCounts(files.Skip(page*6).Take(6));
            UI.Label("Model | source Gaussians");
            for(int i=page*6;i<Math.Min(files.Length,page*6+6);i++){
                string name=unified?Path.GetFileName(files[i]):Path.GetRelativePath(modelDirectory,files[i]);
                if(UI.Button($"{i+1}. {ShortName(name,18)} | {PickerCountLabel(files[i])}"))SelectModel(files[i]);
            }
            if(page>0&&UI.Button("Previous"))page--;
            if((page+1)*6<files.Length&&UI.Button("Next"))page++;
        }
        UI.WindowEnd();
    }
    private ObjectQualityChoice[] ObjectChoices(string path,ViewerPlacementPlan plan)=>
        pickerCounts.TryGetValue(path,out int? count)
            ?ViewerObjectQuality.Choices(deviceProfile,plan.Remaining,count,explicitObjectBudget,ViewerRenderPolicy.IsGlb(path))
            :[];
    private ObjectQualityChoice? ResolveObjectQuality(string path,ViewerPlacementPlan plan)=>
        ViewerObjectQuality.ResolveChoice(ObjectChoices(path,plan),deviceProfile,objectQualityPreference,explicitObjectBudget);
    private void DrawObjectQuality(string path,ViewerPlacementPlan plan){
        if(!pickerCounts.ContainsKey(path)){UI.Label("Reading source count...");return;}
        var options=ObjectChoices(path,plan);
        if(options.Length==0){UI.Label(ViewerRenderPolicy.IsGlb(path)?"GLB needs a larger load budget":"No Object budget available");return;}
        var selected=ViewerObjectQuality.ResolveChoice(options,deviceProfile,objectQualityPreference,explicitObjectBudget);
        if(options.Length==1){
            var only=options[0];
            UI.Label($"{only.Label} | {(pickerCounts[path].HasValue?"":"up to ")}{only.Budget:N0}");
            return;
        }
        UI.Label("Object quality");
        foreach(var option in options){
            if(UI.Button($"{option.Label} | {option.Budget:N0}{(selected==option?" [selected]":"")}"))objectQualityPreference=option.Label;
        }
    }
    private void DrawSelectedFile(string path) {
        UI.Label(ShortName(DisplayName(path),36));
        UI.Label($"Source Gaussians: {PickerCountLabel(path)}");
        if(unified&&modelDirectory!=null)UI.Label(ShortName(Path.GetRelativePath(modelDirectory,path),38));
        bool glb=ViewerRenderPolicy.IsGlb(path);
        if(!unified){
            UI.Label("Choose placement:");
            if(UI.Button(selectedScene?"Object":"Object [selected]"))ChoosePlacement(false);
            UI.SameLine();if(UI.Button(selectedScene?"Scene [selected]":"Scene"))ChoosePlacement(true);
        }
        if(unified){
            UI.Label(selectedScene?"Scene / background":"Object / grabbable");
            if(glb)UI.Label("GLB: all records required; animation automatic");
            else UI.Label(selectedScene?"Rendering: Dynamic":"Rendering: Fixed / SurfaceArea");
            if(!selectedScene){
                DrawObjectQuality(path,PlanPlacement(false));
                if(!glb&&modelDirectory!=null&&File.Exists(Path.Combine(modelDirectory,ObjectExperiment.FileName)))
                    UI.Label("Developer selection override active");
            }
        }
        if(!unified||selectedScene){
            UI.Label(cameraIndex<0?"Camera: none":Path.GetFileName(candidates[cameraIndex].Path));
            if(cameraIndex>=0&&candidates[cameraIndex].Shared)UI.Label("Shared camera file: verify it belongs to model");
            if(candidates.Length>0&&UI.Button("Next camera / none"))cameraIndex=cameraIndex+1>=candidates.Length?-1:cameraIndex+1;
        }
        if(UI.Button(restoreHome?"Restore Home: ON":"Restore Home: OFF"))restoreHome=!restoreHome;
        if(selectedScene&&cameraIndex<0)UI.Label("No camera: start outside, use navigation");
        if(unified){
            var plan=PlanPlacement(selectedScene);
            var choice=selectedScene?null:ResolveObjectQuality(path,plan);
            int effective=selectedScene?ViewerSceneBudget.LoadBudget(sceneStartupBudget,plan.Remaining):choice?.Budget??0;
            UI.Label($"Available {plan.Remaining:N0} | load up to {effective:N0}");
            if(selectedScene&&effective<sceneStartupBudget)UI.Label("Limited by total budget");
            if(plan.CanLoad&&effective>0){if(UI.Button(selectedScene?"Load Scene":"Add Object"))BeginLoad(path);}
            else if(!selectedScene&&!pickerCounts.ContainsKey(path))UI.Label("Waiting for source metadata");
            else UI.Label("Load unavailable: model or budget limit");
        }else if(UI.Button("Load selected model"))BeginLoad(path);
        if(UI.Button("Back to models"))selectedPath=null;
    }
}
