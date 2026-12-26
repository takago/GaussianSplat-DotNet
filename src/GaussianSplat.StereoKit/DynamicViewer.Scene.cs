using GaussianSplat.Core;
using StereoKit;
using NVector3=System.Numerics.Vector3;

namespace GaussianSplat.StereoKit;

public sealed partial class DynamicViewer
{
    // The active entry uses the existing controls and transform fields. Inactive
    // entries keep independent render sessions and transforms, not reloaded files.
    private sealed record SceneEntry(int Id,string Path,ViewerRenderSession Session,DynamicQuality Quality,int Capacity,
        bool SceneMode,bool ReferenceSelection,ReferenceCamera[] References,int ReferenceIndex,
        ModelNormalization Normalization,NVector3 SourceUp,NVector3 Minimum,NVector3 Maximum,string CameraStatus,
        Pose Pose,float Scale,float Pitch,float Yaw,float Roll,float ObjectScale,float Step,
        bool Visible,bool DirectGrab,bool Overview,(Pose Pose,float Scale,float Pitch,float Yaw,float Roll) OverviewReturn)
    {
        public int Reserved=>Session.ReservedCount;
    }
    private readonly List<SceneEntry> parked=[];
    private int sceneBudgetLimit;
    private readonly int sceneStartupBudget;
    private int activeId,nextSceneId;
    private NVector3 activeMinimum,activeMaximum;
    private bool showSceneObjects,loadingAdd;
    private DynamicQuality? loadingQuality;
    private int ActiveReserved=>engine?.ReservedCount??0;
    private int ParkedReserved=>parked.Sum(m=>m.Reserved);
    private int SceneCount=>parked.Count+(engine==null?0:1);
    private int SceneReserved=>ParkedReserved+ActiveReserved;
    private int VisibleCount=>parked.Count(m=>m.Visible)+(engine!=null&&draw?1:0);
    private int DrawnCount=>parked.Where(m=>m.Visible).Sum(m=>m.Session.Statistics.SelectedCount)+(engine!=null&&draw?engine.Statistics.SelectedCount:0);
    private int AvailableBudget(bool add)=>unified?ViewerSceneBudget.Remaining(sceneBudgetLimit,ParkedReserved,ActiveReserved,add):DynamicQuality.MaxBudget;
    private int RequestedBudget(bool add)=>add?Math.Max(sceneStartupBudget,quality.Budget):quality.Budget;
    private int ModelLoadBudget(bool add)=>ViewerSceneBudget.LoadBudget(RequestedBudget(add),AvailableBudget(add));

    private SceneEntry CaptureActive()=>new(activeId,activePath!,engine!,quality,capacity,sceneMode,referenceSelection,references,referenceIndex,
        normalization,sourceUp,activeMinimum,activeMaximum,cameraStatus,pose,scale,pitch,yaw,roll,objectScale,step,draw,directGrab,overview,overviewReturn);

    private void RestoreActive(SceneEntry m) {
        activeId=m.Id;activePath=m.Path;engine=m.Session;quality=m.Quality;capacity=m.Capacity;
        sceneMode=m.SceneMode;referenceSelection=m.ReferenceSelection;references=m.References;referenceIndex=m.ReferenceIndex;
        normalization=m.Normalization;sourceUp=m.SourceUp;activeMinimum=m.Minimum;activeMaximum=m.Maximum;cameraStatus=m.CameraStatus;
        pose=m.Pose;scale=m.Scale;pitch=m.Pitch;yaw=m.Yaw;roll=m.Roll;objectScale=m.ObjectScale;step=m.Step;
        draw=m.Visible;directGrab=m.DirectGrab;overview=m.Overview;overviewReturn=m.OverviewReturn;
        grab.SetBounds(activeMinimum,activeMaximum);lastMode="";
        status=$"#{activeId} {Path.GetFileName(activePath)} | {engine.Mode}";
        report("Scene selected: "+status);
    }
    private void SelectSceneEntry(int id) {
        if(loading!=null||id==activeId)return;
        int index=parked.FindIndex(m=>m.Id==id);if(index<0)return;
        var target=parked[index];parked.RemoveAt(index);
        if(engine!=null)parked.Add(CaptureActive());
        RestoreActive(target);
    }
    private void DisposeSession(ViewerRenderSession? session) {
        try{session?.Dispose();}catch(Exception e){report("Scene disposal: "+e.Message);}
    }
    private void RemoveActive() {
        if(loading!=null||engine==null)return;
        var old=engine;var oldId=activeId;engine=null;activePath=null;activeId=0;capacity=0;
        DisposeSession(old);grab.Reset();
        if(parked.Count>0) {
            var target=parked[0];parked.RemoveAt(0);RestoreActive(target);
        } else {
            status="Choose a model";cameraStatus="";references=[];referenceIndex=0;referenceSelection=false;
            sceneMode=false;overview=false;draw=true;showMove=false;showQuality=false;lastMode="";
            quality=quality with {Budget=sceneStartupBudget};
        }
        report($"Scene removed #{oldId}; models={SceneCount}");
    }
    private void DrawSceneObjectsPanel() {
        int select=0;bool remove=false;
        UI.WindowBegin("Scene objects",ref modelsPanel,new Vec2(.36f,0));
        UI.Label($"Models {SceneCount}/{ViewerSceneBudget.MaxModels} | visible {VisibleCount}");
        UI.Label($"Reserved {SceneReserved:N0}/{sceneBudgetLimit:N0} Gaussians");
        if(loading!=null)UI.Label("Finish or cancel loading first");
        else {
            UI.Label("Total cap (higher may reduce FPS)");
            if(UI.Button("Cap -25k"))sceneBudgetLimit=ViewerSceneBudget.AdjustTotal(sceneBudgetLimit,SceneReserved,-1);
            UI.SameLine();if(UI.Button("Cap +25k"))sceneBudgetLimit=ViewerSceneBudget.AdjustTotal(sceneBudgetLimit,SceneReserved,1);
            if(engine!=null) {
                UI.Label($"#{activeId} {Path.GetFileName(activePath)} [selected]");
                UI.Label($"{engine.Mode} | reserve {ActiveReserved:N0}");
                if(UI.Button(draw?$"Hide #{activeId}":$"Show #{activeId}")){draw=!draw;grab.Reset();if(draw)engine.RefreshSelection();}
                UI.SameLine();if(UI.Button("Remove selected"))remove=true;
            }
            for(int i=0;i<parked.Count;i++) {
                var m=parked[i];UI.Label($"#{m.Id} {Path.GetFileName(m.Path)}");
                UI.Label($"{m.Session.Mode} | reserve {m.Reserved:N0}");
                if(UI.Button($"Select #{m.Id}"))select=m.Id;
                UI.SameLine();if(UI.Button(m.Visible?$"Hide #{m.Id}":$"Show #{m.Id}")) {
                    parked[i]=m with {Visible=!m.Visible};if(!m.Visible)m.Session.RefreshSelection();
                }
            }
            if(UI.Button("Add / replace from files")){showSceneObjects=false;showModels=true;selectedPath=null;}
        }
        if(UI.Button("Close scene list"))showSceneObjects=false;
        UI.WindowEnd();
        if(remove)RemoveActive();else if(select!=0)SelectSceneEntry(select);
    }
    // Default new objects to a nearby position without changing the background.
    // An explicit saved Home still wins over this default.
    private void OffsetNewObject() {
        if(!loadingAdd||sceneMode)return;
        int objects=parked.Count(m=>!m.SceneMode);if(objects==0)return;
        var f=Forward();var right=new Vec3(-f.z,0,f.x);
        float offset=.24f*((objects+1)/2)*(objects%2==1?1:-1);
        pose.position+=right*offset;
    }
    private void DrawActive(SelectionView view) {
        if(engine==null||!draw)return;
        if(CameraMode!=lastMode){lastMode=CameraMode;report("Camera: "+lastMode);}
        engine.Update(Matrix.TRS(pose.position,pose.orientation*Quat.FromAngles(pitch,yaw,roll),scale),view);engine.Draw();
    }
    private void DrawSceneFrame(SelectionView view) {
        // Keep background submissions before objects regardless of selected entry.
        // StereoKit still owns actual mesh ordering; no global per-splat sort.
        for(int pass=0;pass<2;pass++) {
            bool background=pass==0;
            for(int i=0;i<parked.Count;i++) {
                var m=parked[i];if(!m.Visible||m.SceneMode!=background)continue;
                try {
                    m.Session.Update(Matrix.TRS(m.Pose.position,m.Pose.orientation*Quat.FromAngles(m.Pitch,m.Yaw,m.Roll),m.Scale),view);
                    m.Session.Draw();
                }catch(Exception e){parked[i]=m with {Visible=false};report($"Scene #{m.Id} hidden after render error: {e.Message}");}
            }
            if(sceneMode==background)DrawActive(view);
        }
    }
    private void DisposeScene() {
        DisposeSession(engine);engine=null;
        foreach(var m in parked)DisposeSession(m.Session);parked.Clear();
    }
}
