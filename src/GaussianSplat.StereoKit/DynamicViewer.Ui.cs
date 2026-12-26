using GaussianSplat.Core;
using StereoKit;

namespace GaussianSplat.StereoKit;

public sealed partial class DynamicViewer
{
    // Unified Quest presentation only. Existing scene sessions and renderer
    // lifetimes remain owned by DynamicViewer and DynamicViewer.Scene.
    private enum Detail { None, Transform, Global, Monitor }
    private bool compact,showGlobal,showCapacity;
    private int confirmRemoveId;
    private readonly DynamicQuality startupPreset;
    private DynamicQuality? savedPreset;
    private string presetStatus="";
    private Pose globalPanel;

    private static string ShortName(string name,int max=19)=>name.Length<=max?name:name[..(max-3)]+"...";
    private void CloseDetails(){CloseRemote();showModels=showMove=showMonitor=showGlobal=false;}
    private void ToggleDetail(Detail detail){
        bool wasOpen=detail switch {Detail.Transform=>showMove,Detail.Global=>showGlobal,Detail.Monitor=>showMonitor,_=>false};
        CloseDetails();confirmRemoveId=0;
        if(wasOpen)return;
        switch(detail){
            case Detail.Transform:showMove=true;break;
            case Detail.Global:showGlobal=true;break;
            case Detail.Monitor:showMonitor=true;break;
        }
    }
    private void OpenModelPicker(bool scene){
        bool wasOpen=showModels&&selectedScene==scene;CloseDetails();confirmRemoveId=0;
        if(wasOpen)return;
        selectedScene=scene;selectedPath=null;showModels=true;Refresh();
    }
    private void ToggleVisible(int id){
        if(loading!=null)return;
        if(id==activeId&&engine!=null){draw=!draw;grab.Reset();if(draw)engine.RefreshSelection();return;}
        int i=parked.FindIndex(m=>m.Id==id);if(i<0)return;
        var m=parked[i];parked[i]=m with {Visible=!m.Visible};if(!m.Visible)m.Session.RefreshSelection();
    }
    private void DrawSceneCameras(int id){
        ReferenceCamera[] cameras;int index;
        if(id==activeId&&engine!=null&&sceneMode){cameras=references;index=referenceIndex;}
        else {
            var m=parked.Find(m=>m.Id==id&&m.SceneMode);if(m==null)return;
            cameras=m.References;index=m.ReferenceIndex;
        }
        if(cameras.Length==0){UI.Label("No capture cameras");return;}
        UI.Label($"Camera {index+1}/{cameras.Length}: {ShortName(cameras[index].Name,20)}");
        if(cameras.Length>1){
            if(UI.Button("Previous view"))ApplyBackgroundReference(id,ViewerCameraNavigation.Offset(index,cameras.Length,-1));
            UI.SameLine();if(UI.Button("Next view"))ApplyBackgroundReference(id,ViewerCameraNavigation.Offset(index,cameras.Length,1));
            if(UI.Button("First view"))ApplyBackgroundReference(id,0);
            UI.SameLine();
        }
        if(UI.Button("Return to camera"))ApplyBackgroundReference(id,index);
    }
    private void DrawUnifiedMain(){
        UI.WindowBegin("Gaussian viewer",ref mainPanel,new Vec2(compact ? .27f : .36f,0));
        // Host-owned passthrough control is always first, even while loading or compact.
        DrawHostControls?.Invoke();
        if(UI.Button(compact?"Expand panel":"Minimize panel")){
            compact=!compact;CloseDetails();confirmRemoveId=0;
        }
        if(compact){UI.WindowEnd();return;}
        UI.Label(fps.Split('|')[0].Trim());
        UI.Label($"Draw {DrawnCount:N0} | reserve {SceneReserved:N0}/{sceneBudgetLimit:N0}");
        if(loading!=null){
            UI.Label("Loading "+ShortName(Path.GetFileName(loadingPath!),26));
            if(UI.Button("Cancel load"))loadCancel?.Cancel();
            if(UI.Button("Recenter panels"))PlacePanels();
            UI.WindowEnd();return;
        }
        UI.Label($"Models {SceneCount}/{ViewerSceneBudget.MaxModels} | visible {VisibleCount}");
        var rows=parked.Select(m=>(Id:m.Id,Path:m.Path,Visible:m.Visible,Scene:m.SceneMode)).ToList();
        if(engine!=null)rows.Add((activeId,activePath!,draw,sceneMode));
        void DrawRows(bool scene){
            foreach(var m in rows.Where(m=>m.Scene==scene).OrderBy(m=>m.Id)){
                string name=ShortName(DisplayName(m.Path));
                if(UI.Button($"{(m.Id==activeId?"> ":"")}#{m.Id} {name}")){
                    if(m.Id!=activeId){SelectSceneEntry(m.Id);confirmRemoveId=0;if(overview&&showMove)CloseDetails();}
                }
                UI.SameLine();if(UI.Button(m.Visible?$"Hide #{m.Id}":$"Show #{m.Id}"))ToggleVisible(m.Id);
                if(scene)DrawSceneCameras(m.Id);
            }
        }
        UI.Label("Scene");
        if(!rows.Any(m=>m.Scene))UI.Label("No background");
        DrawRows(true);
        if(modelDirectory!=null&&UI.Button("Select Scene"))OpenModelPicker(true);
        UI.Label("Objects");
        DrawRows(false);
        if(modelDirectory!=null&&UI.Button("+ Add Object"))OpenModelPicker(false);
        if(engine!=null){
            UI.Label($"Selected #{activeId} | {engine.Mode} | {(sceneMode?"Scene":"Object")}");
            if(engine.ObjectQualityLabel is {} label)UI.Label($"{label} | {engine.ReservedCount:N0} Gaussians");
            if(engine.CanAnimate){
                if(UI.Button(engine.Playing?"Pause":"Play"))engine.ToggleAnimation();
                UI.SameLine();if(UI.Button("Restart"))engine.RestartAnimation();
                if(engine.ClipCount>1){UI.Label(engine.ClipLabel);if(UI.Button("Next clip"))engine.NextClip();}
            }
            if(sceneMode){
                if(UI.Button(overview?"Return from overview":"Overview")){ToggleOverview();if(overview&&showMove)CloseDetails();}
            }else if(UI.Button("Bring to hand")){Place();engine.RefreshSelection();}
            if(!overview&&UI.Button(showMove?"Close transform":"Transform"))ToggleDetail(Detail.Transform);
            if(confirmRemoveId==activeId){
                UI.Label($"Remove instance #{activeId}? (file kept)");
                if(UI.Button("Confirm remove")){RemoveActive();CloseDetails();confirmRemoveId=0;}
                UI.SameLine();if(UI.Button("Cancel remove"))confirmRemoveId=0;
            }else if(UI.Button("Remove selected"))confirmRemoveId=activeId;
        }
        if(UI.Button(showGlobal?"Close quality":"Quality"))ToggleDetail(Detail.Global);
        UI.SameLine();if(UI.Button(showMonitor?"Close monitor":"Monitor"))ToggleDetail(Detail.Monitor);
        if(UI.Button("Recenter panels"))PlacePanels();
        UI.SameLine();if(UI.Button("Exit"))SK.Quit();
        // Full paths and loading errors remain available; normal status is compact.
        if(status.StartsWith("Load error:")||status.StartsWith("Camera ignored")||status.StartsWith("No scene budget")||status.StartsWith("Scene model limit"))UI.Label(status);
        UI.WindowEnd();
    }
    private void DrawGlobalPanel(){
        if(loading!=null)return;
        UI.WindowBegin("Viewer quality",ref globalPanel,new Vec2(.35f,0));
        if(UI.Button("Close")){if(unified)CloseDetails();else showGlobal=false;UI.WindowEnd();return;}
        UI.Label($"Active: {ViewerQualityPresets.Name(startupPreset,xr)}");
        UI.Label($"{startupPreset.Budget:N0} {(unified?"Scene budget":"per model")} | resolution {startupScale:P0}");
        if(unified)UI.Label($"Device: {deviceProfile} | Object quality at load");
        UI.Label("Select and save for next launch");
        void PresetButton(ViewerQualityPreset preset,string description){
            var next=ViewerQualityPresets.Create(preset,xr);
            bool selected=next==(savedPreset??startupPreset);
            if(UI.Button($"{preset}{(selected?" [selected]":"")}")){
                try{
                    next.Save(settingsPath);savedPreset=next;
                    presetStatus=next==startupPreset?"Saved; already active":"Saved; restart viewer to apply";
                    report($"Quality preset saved: {preset}; budget={next.Budget}; scale={next.RenderScale:F2}");
                }catch(Exception e){presetStatus="Settings error: "+e.Message;report(presetStatus);}
            }
            UI.Label(description);
        }
        PresetButton(ViewerQualityPreset.Fast,xr?"30k | 60% resolution":"30k | faster");
        PresetButton(ViewerQualityPreset.Balanced,xr?"50k | 70% (recommended)":"50k | recommended");
        PresetButton(ViewerQualityPreset.High,xr?"75k | 100% (may be slow)":"75k | higher detail");
        if(savedPreset!=null&&savedPreset!=startupPreset)UI.Label($"Next launch: {ViewerQualityPresets.Name(savedPreset,xr)}");
        if(presetStatus.Length>0)UI.Label(presetStatus);
        if(unified){
            UI.Label($"Scene reserve {SceneReserved:N0}/{sceneBudgetLimit:N0}");
            if(UI.Button(showCapacity?"Hide capacity options":"More capacity options"))showCapacity=!showCapacity;
            if(showCapacity){
                UI.Label("Total cap (session only)");
                if(UI.Button("Cap -25k"))sceneBudgetLimit=ViewerSceneBudget.AdjustTotal(sceneBudgetLimit,SceneReserved,-1);
                UI.SameLine();if(UI.Button("Cap +25k"))sceneBudgetLimit=ViewerSceneBudget.AdjustTotal(sceneBudgetLimit,SceneReserved,1);
            }
        }
        UI.WindowEnd();
    }
}
