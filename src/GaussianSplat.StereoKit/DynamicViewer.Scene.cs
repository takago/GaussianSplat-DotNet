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
    private int ActiveReserved=>engine?.ReservedCount??0;
    private int ParkedReserved=>parked.Sum(m=>m.Reserved);
    private int SceneCount=>parked.Count+(engine==null?0:1);
    private int SceneReserved=>ParkedReserved+ActiveReserved;
    private int VisibleCount=>parked.Count(m=>m.Visible)+(engine!=null&&draw?1:0);
    private int DrawnCount=>parked.Where(m=>m.Visible).Sum(m=>m.Session.Statistics.SelectedCount)+(engine!=null&&draw?engine.Statistics.SelectedCount:0);
    private int AvailableBudget(bool add)=>unified?ViewerSceneBudget.Remaining(sceneBudgetLimit,ParkedReserved,ActiveReserved,add):DynamicQuality.MaxBudget;
    private int RequestedBudget(bool add)=>add?Math.Max(sceneStartupBudget,quality.Budget):quality.Budget;
    private int ModelLoadBudget(bool add)=>ViewerSceneBudget.LoadBudget(RequestedBudget(add),AvailableBudget(add));

    private IEnumerable<(int Id,bool Scene,int Reserved)> PlacementEntries() {
        foreach(var m in parked)yield return (m.Id,m.SceneMode,m.Reserved);
        if(engine!=null)yield return (activeId,sceneMode,ActiveReserved);
    }
    private ViewerPlacementPlan PlanPlacement(bool scene)=>ViewerPlacementPlan.Create(scene,sceneBudgetLimit,PlacementEntries());
    private int PlacementBudget(ViewerPlacementPlan plan)=>ViewerSceneBudget.LoadBudget(sceneStartupBudget,plan.Remaining);
    private void RemoveBackground() {
        int id=PlanPlacement(true).ReplaceId;if(id==0||loading!=null)return;
        if(id==activeId){RemoveActive();return;}
        int index=parked.FindIndex(m=>m.Id==id);if(index<0)return;
        var old=parked[index];parked.RemoveAt(index);DisposeSession(old.Session);
        status="Background removed; objects retained";report($"Background removed #{id}; models={SceneCount}");
    }
    private void CommitPlacement(ViewerRenderSession replacement,int replaceId) {
        // Called on the frame thread only after successful preparation and renderer creation.
        if(engine!=null){if(activeId==replaceId)DisposeSession(engine);else parked.Add(CaptureActive());}
        int index=parked.FindIndex(m=>m.Id==replaceId);
        if(index>=0){var old=parked[index];parked.RemoveAt(index);DisposeSession(old.Session);}
        engine=replacement;
    }

    private SceneEntry CaptureActive()=>new(activeId,activePath!,engine!,quality,capacity,sceneMode,referenceSelection,references,referenceIndex,
        normalization,sourceUp,activeMinimum,activeMaximum,cameraStatus,pose,scale,pitch,yaw,roll,objectScale,step,draw,directGrab,overview,overviewReturn);

    private void RestoreActive(SceneEntry m) {
        activeId=m.Id;activePath=m.Path;engine=m.Session;quality=unified?m.Quality with {RenderScale=nextRenderScale}:m.Quality;capacity=m.Capacity;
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
    // Background camera commands must not select the background or reset a held object.
    private void ApplyBackgroundReference(int id,int index) {
        if(loading!=null)return;
        if(id==activeId){if(sceneMode)ApplyReference(index);return;}
        int slot=parked.FindIndex(m=>m.Id==id&&m.SceneMode);if(slot<0)return;
        var m=parked[slot];if(index<0||index>=m.References.Length)return;
        try {
            var t=ReferencePlacement(m.References[index],m.Normalization,m.SourceUp);
            m.Session.RefreshSelection();
            parked[slot]=m with {ReferenceIndex=index,Pose=t.Pose,Scale=t.Scale,Pitch=0,Yaw=0,Roll=0,Overview=false};
            report($"Background #{id} camera {index+1}/{m.References.Length}: {m.References[index].Name}, scale={t.Scale:G6}");
        }catch(Exception e){report("Background reference alignment failed: "+e.Message);}
    }
    // Run after all UI submissions and before the existing ModelGrab.Step.
    // A fresh pinch can select an inactive object and capture it in this frame.
    private void SelectObjectOnPinch() {
        if(!unified||!xr||loading!=null||grab.IsHeld)return;
        ViewerObjectHit.Score? best=null;
        void Consider(Hand hand,int id,Pose p,float s,float pitch,float yaw,float roll,NVector3 lo,NVector3 hi) {
            var q=p.orientation*Quat.FromAngles(pitch,yaw,roll);
            if(ViewerObjectHit.TryScore(hand.pinchPt,p.position,(System.Numerics.Quaternion)q,s,lo,hi,id,out var score)
                &&(!best.HasValue||ViewerObjectHit.Prefer(score,best.Value)))best=score;
        }
        void ConsiderHand(Handed handed) {
            var hand=Input.Hand(handed);
            if(!hand.IsTracked||!hand.IsPinched||!hand.IsJustPinched||UI.IsInteracting(handed))return;
            if(engine!=null&&ViewerObjectHit.Eligible(sceneMode,draw,directGrab))
                Consider(hand,activeId,pose,scale,pitch,yaw,roll,activeMinimum,activeMaximum);
            foreach(var m in parked)if(ViewerObjectHit.Eligible(m.SceneMode,m.Visible,m.DirectGrab))
                Consider(hand,m.Id,m.Pose,m.Scale,m.Pitch,m.Yaw,m.Roll,m.Minimum,m.Maximum);
        }
        ConsiderHand(Handed.Left);ConsiderHand(Handed.Right);
        if(best is { } hit&&hit.Id!=activeId){
            SelectSceneEntry(hit.Id);confirmRemoveId=0;
            report($"Hand selected object #{activeId}");
        }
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
    // Default new objects to a nearby position without changing the background.
    // An explicit saved Home still wins over this default.
    private void OffsetNewObject(bool adding) {
        if(!adding||sceneMode)return;
        int objects=parked.Count(m=>!m.SceneMode);if(objects==0)return;
        var f=Forward();var right=new Vec3(-f.z,0,f.x);
        float offset=.24f*((objects+1)/2)*(objects%2==1?1:-1);
        pose.position+=right*offset;
    }
    private void DrawActive(SelectionView view) {
        if(engine==null||!draw)return;
        if(CameraMode!=lastMode){lastMode=CameraMode;report("Camera: "+lastMode);}
        engine.SetPrefetchAllowed(sceneMode);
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
                    m.Session.SetPrefetchAllowed(m.SceneMode);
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
