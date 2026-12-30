using GaussianSplat.Core;
using GaussianSplat.StereoKit;
using StereoKit;
using System.Diagnostics;
using Vector3 = System.Numerics.Vector3;
using Matrix4x4 = System.Numerics.Matrix4x4;

namespace GaussianSplat.Quest;

// Opt-in only. Keep normal viewer and fixed preview callbacks unchanged.
internal sealed class QuestLivePreview
{
    private static void Report(string text) => global::Android.Util.Log.Info("GaussianSplatViewer", "Live preview: "+text);
    private sealed record Dataset(SplatSelectionSource Source, ReferenceCamera Reference, ScreenAreaIndex? Index, Selection Initial);
    private sealed record Selection(ReferenceCamera Camera, int[] Ids, GaussianModel? Model, double Milliseconds, double Keep, int Version, int Budget, GaussianRenderer.PreparedFrame? Prepared, double PrepareMilliseconds);
    private readonly string path;
    private int budget;
    private float radius;
    private readonly int capacity;
    private readonly float renderScale;
    private readonly bool grid, stable, panel;
    private bool update, draw, freezeSort, tight, fast, forceSelection;
    private float period, costPenalty;
    private bool projectFast;
    private Color[]? workerPixels;
    private double prepareMs;
    private int selectionVersion, discarded, appliedBudget;
    private long reportSorts, reportUploads;
    private double drawCpuSum;
    private int drawCalls;
    private bool resetWindow;
    private readonly Shader shader;
    private readonly CancellationTokenSource cancel = new();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly List<double> intervals = new(512);
    private Task<Dataset>? loading;
    private Task<Selection>? selecting;
    private Dataset? data;
    private GaussianRenderer? renderer;
    private int[] ids = [];
    private ReferenceCamera? lastRequest;
    private Pose panelPose;
    private Matrix modelToWorld;
    private Matrix4x4 worldToModel;
    private ReferenceCamera? appliedCamera;
    private double requestAgeMs;
    private int steps, width, height, updates, skipped;
    private double lastFrame, lastReport, lastLaunch, selectMs, keep=1, commitMs;
    private string stats = "Loading";
    private bool firstDraw = true;

    private QuestLivePreview(string path,int budget,float radius,bool grid,bool stable,bool update,bool panel,Shader shader,float renderScale,bool draw,bool freezeSort,bool tight,bool fast,float period,float costPenalty,bool projectFast)
    { this.path=path;this.budget=budget;this.radius=radius;this.grid=grid;this.stable=stable;this.update=update;this.panel=panel;this.shader=shader;
      this.capacity=panel?50000:budget;this.renderScale=renderScale;this.draw=draw;this.freezeSort=freezeSort;this.tight=tight;this.fast=fast;this.period=period;this.costPenalty=costPenalty;this.projectFast=projectFast; }
    private static Vec3 V(Vector3 v)=>new(v.X,v.Y,v.Z);
    private static Vector3 V(Vec3 v)=>new(v.x,v.y,v.z);

    public static void Run(string assetDir,string modelDir,string? requested,int budget,Func<bool> stopping,float radius,bool panel,bool grid,bool stable,bool update,
        float renderScale,bool draw,bool freezeSort,bool tight,bool fast,float period,float costPenalty,bool projectFast)
    {
        if(requested!="train.splat" || budget is not (25000 or 50000) || !float.IsFinite(radius) || radius<1 || radius>3)
            throw new ArgumentException("Live preview requires train.splat, 25000/50000 budget and radius 1..3.");
        if(!float.IsFinite(renderScale)||renderScale<.5f||renderScale>1f||!float.IsFinite(period)||period<.2f||period>3f)
            throw new ArgumentException("Render scale must be .5..1; selection interval .2..3 seconds.");
        if(!float.IsFinite(costPenalty)||costPenalty<0||costPenalty>4)throw new ArgumentOutOfRangeException(nameof(costPenalty));
        var path=Path.Combine(modelDir,requested);
        if(!File.Exists(path)||!File.Exists(Path.ChangeExtension(path,".cameras.json"))) throw new FileNotFoundException("Full model or camera sidecar missing: "+path);
        if(!SK.Initialize(new SKSettings {appName="GaussianSplat Viewer",assetsFolder=assetDir,mode=AppMode.XR,origin=OriginMode.Local,noFlatscreenFallback=true,renderMultisample=1,renderScaling=renderScale}))
            throw new InvalidOperationException("OpenXR initialization failed");
        QuestLivePreview? state=null;
        try
        {
            var shader=Shader.FromFile("gaussian.hlsl.sks")??throw new InvalidOperationException("Gaussian shader missing");
            Renderer.EnableSky=false;Renderer.ClearColor=new Color(0,0,0,1);
            state=new(path,budget,radius,grid,stable,update,panel,shader,renderScale,draw,freezeSort,tight,fast,period,costPenalty,projectFast);
            Report($"v0.1.4 XR initialized grid={grid} stable={stable} update={update} radius={radius} budget={budget} scale={renderScale:F2} draw={draw} freeze_sort={freezeSort} tight={tight} static_path={fast} interval_s={period:F2} panel={panel} cost_penalty={costPenalty:F2} project_fast={projectFast}");
            while(!stopping()&&SK.Step(state.Step)) { }
        }
        finally
        {
            try { state?.Stop(); }
            finally { Report("shutdown XR"); SK.Shutdown(); }
        }
    }
    private void Stop()
    {
        cancel.Cancel();
        try { loading?.GetAwaiter().GetResult(); } catch(Exception e) { Report("load shutdown: "+e.Message); }
        try { selecting?.GetAwaiter().GetResult(); } catch(Exception e) { Report("selection shutdown: "+e.Message); }
        try { renderer?.CompleteSort(); } finally { cancel.Dispose(); }
    }
    private Dataset Read()
    {
        var timer=Stopwatch.StartNew();
        var source=SplatSelectionSource.Load(path,keepRecords:false,cancellationToken:cancel.Token);
        var reference=ReferenceCamera.Load(Path.ChangeExtension(path,".cameras.json"))[0];
        double load=timer.Elapsed.TotalMilliseconds;timer.Restart();
        var index=grid?new ScreenAreaIndex(source.Splats,token:cancel.Token):null;
        Report($"CPU load {load:F1} ms index {timer.Elapsed.TotalMilliseconds:F1} ms cells={index?.CellCount??0} source={source.Count}");
        var initial=Select(source,reference,index,reference,[],budget,radius,0,false,costPenalty,false);
        if(initial.Model==null) throw new InvalidDataException("Initial view has no eligible splats.");
        return new(source,reference,index,initial);
    }
    private Selection Select(SplatSelectionSource source,ReferenceCamera origin,ScreenAreaIndex? index,ReferenceCamera camera,int[] prior,int requestedBudget,float requestedRadius,int version,bool allowStability,float requestedPenalty,bool prepare)
    {
        var timer=Stopwatch.StartNew();
        // No margin/retention on the initial reference view, for parity with the offline file.
        bool stabilize=allowStability&&stable&&prior.Length>0;
        var result=ScreenAreaSelector.Select(source.Splats,camera,requestedBudget,requestedRadius,.2,cancel.Token,index,prior,stabilize ? .15 : 0,stabilize ? .15 : 0,requestedPenalty);
        int[] next=result.SourceIds;
        int common=0,a=0,b=0;
        while(a<prior.Length&&b<next.Length) { if(prior[a]==next[b]){common++;a++;b++;}else if(prior[a]<next[b])a++;else b++; }
        bool changed=next.Length>0&&!prior.AsSpan().SequenceEqual(next);
        var model=changed?source.CreateModel(next,origin.Position):null;
        double selectionMs=timer.Elapsed.TotalMilliseconds;
        timer.Restart();
        GaussianRenderer.PreparedFrame? prepared=null;
        // A single worker owns this staging buffer. The next worker starts only
        // after the current result has been committed/discarded on the XR thread.
        if(prepare&&model!=null) {
            prepared=GaussianRenderer.PrepareFrame(model,capacity,true,workerPixels,cancel.Token);
            workerPixels=prepared.Pixels;
        }
        return new(camera,next,model,selectionMs,prior.Length==0?1:(double)common/prior.Length,version,requestedBudget,prepared,prepared==null?0:timer.Elapsed.TotalMilliseconds);
    }
    private void Step()
    {
        var info=SK.System;int w=info.displayWidth,h=info.displayHeight;steps++;
        if(w<=0||h<=0||steps<3) { lastFrame=0;return; }
        if(loading==null) { Report($"valid eye dimensions {w}x{h}; starting CPU load");loading=Task.Run(Read);return; }
        if(renderer==null)
        {
            if(!loading.IsCompleted)return;
            data=loading.GetAwaiter().GetResult();
            renderer=new GaussianRenderer(data.Initial.Model!,shader,true,capacity){AsyncSort=true};
            // Check the new shader is actually present, even for baseline=false.
            // No draw occurs between these writes.
            renderer.SetStaticShaderPath(true);
            if(!fast)renderer.SetStaticShaderPath(false);
            renderer.SetFastProjection(projectFast);
            ids=data.Initial.Ids;selectMs=data.Initial.Milliseconds;appliedBudget=data.Initial.Budget;
            Align();renderer.SetPanelPriority(panel);ApplyProjection(w,h);
            var head=Input.Head;var pos=head.position+head.Forward*.8f+head.orientation*new Vec3(.35f,-.15f,0);
            panelPose=new Pose(pos,Quat.LookAt(pos,head.position));lastReport=clock.Elapsed.TotalSeconds;
            Report($"ready count={ids.Length} initial_select_ms={selectMs:F2}; selection uses reference intrinsics, not actual eye projections");
        }
        double now=clock.Elapsed.TotalSeconds;
        if(lastFrame>0)intervals.Add((now-lastFrame)*1000);lastFrame=now;
        if(w!=width||h!=height)ApplyProjection(w,h);
        if(panel)DrawPanel();
        Update(now);
        if(draw) {
            if(firstDraw)Report("first Gaussian draw begin");
            long start=Stopwatch.GetTimestamp();renderer.Draw(modelToWorld,freezeSort);
            drawCpuSum+=Stopwatch.GetElapsedTime(start).TotalMilliseconds;drawCalls++;
            if(firstDraw){Report("first Gaussian draw returned");firstDraw=false;}
        }
        if(resetWindow) {
            resetWindow=false;stats="Measuring new settings";intervals.Clear();lastFrame=0;lastReport=now;drawCpuSum=0;drawCalls=0;
            reportSorts=renderer.CompletedSorts;reportUploads=renderer.IndexUploads;return;
        }
        if(now-lastReport>=2)
        {
            if(intervals.Count>0)
            {
                double fps=1000/intervals.Average();intervals.Sort();
                double P(double p)=>intervals[Math.Clamp((int)Math.Ceiling(p*intervals.Count)-1,0,intervals.Count-1)];
                stats=$"FPS {fps:F1} | P95 {P(.95):F1} ms | P99 {P(.99):F1} ms";
                var current=Camera();
                float viewError=appliedCamera==null?0:LiveViewTransform.AngleDegrees(current.Forward,appliedCamera.Forward);
                Report($"v0.1.4 {stats} max_ms={intervals[^1]:F2} N={renderer.Count} budget={budget} capacity={capacity} radius={radius:F2} scale={renderScale:F2} display={w}x{h} draw={draw} freeze_sort={freezeSort} update={update} tight={tight} static_path={fast} project_fast={projectFast} cost_penalty={costPenalty:F2} prepare_ms={prepareMs:F2} interval_s={period:F2} draw_cpu_ms={(drawCalls>0?drawCpuSum/drawCalls:0):F2} sort_delta={renderer.CompletedSorts-reportSorts} index_delta={renderer.IndexUploads-reportUploads} discarded={discarded} select_ms={selectMs:F2} keep={keep:F3} commit_ms={commitMs:F2} sort_ms={renderer.LastSortMilliseconds:F2} index_ms={renderer.LastUploadMilliseconds:F2} updates={updates} skipped={skipped} view_error_deg={viewError:F1} request_age_ms={requestAgeMs:F1} selecting={selecting!=null} texture_bytes_est={((capacity+255)/256)*1024L*16} managed_bytes={GC.GetTotalMemory(false)}");
            }
            intervals.Clear();lastReport=now;drawCpuSum=0;drawCalls=0;reportSorts=renderer.CompletedSorts;reportUploads=renderer.IndexUploads;
        }
    }
    private void ApplyProjection(int w,int h)
    {
        renderer!.ApplyQuality(new(radius,1f/255f,tight,0,0,0,1,new ProjectionGuard(OversizeMode.Reject,.2f)),w,h);
        width=w;height=h;
    }
    private void Align()
    {
        var reference=data!.Reference;var head=Input.Head;
        // Construct the basis explicitly: OpenCV right/down/forward -> XR right/up/-Z.
        // Derive selection's inverse from the exact matrix submitted to the renderer.
        modelToWorld=new Matrix(LiveViewTransform.Align(reference,V(head.position),head.orientation));
        var o=modelToWorld.Transform(new Vec3(0,0,0));
        var x=modelToWorld.Transform(new Vec3(1,0,0))-o;
        var y=modelToWorld.Transform(new Vec3(0,1,0))-o;
        var z=modelToWorld.Transform(new Vec3(0,0,1))-o;
        var actual=new Matrix4x4(x.x,x.y,x.z,0,y.x,y.y,y.z,0,z.x,z.y,z.z,0,o.x,o.y,o.z,1);
        if(!Matrix4x4.Invert(actual,out worldToModel))throw new InvalidOperationException("Invalid live draw transform");
        var aligned=Camera();
        Report($"alignment forward_error_deg={LiveViewTransform.AngleDegrees(aligned.Forward,reference.Forward):F3} right_error_deg={LiveViewTransform.AngleDegrees(aligned.Right,reference.Right):F3} down_error_deg={LiveViewTransform.AngleDegrees(aligned.Down,reference.Down):F3} position_error={Vector3.Distance(aligned.Position,reference.Position):F6}");
        appliedCamera=reference;lastRequest=reference;
        lastLaunch=clock.Elapsed.TotalSeconds;
    }
    private ReferenceCamera Camera()
    {
        var head=Input.Head;
        return LiveViewTransform.Camera(data!.Reference,worldToModel,V(head.position),
            V(head.orientation*new Vec3(1,0,0)),V(head.orientation*new Vec3(0,-1,0)),V(head.Forward));
    }
    private void Update(double now)
    {
        if(selecting?.IsCompleted==true && renderer!.CanSetFrameWithoutWaiting)
        {
            var done=selecting;selecting=null;
            Selection result;
            try { result=done.GetAwaiter().GetResult(); }
            catch(Exception e) { Report("selection failed; retaining current frame: "+e.Message);return; }
            if(result.Version!=selectionVersion) { discarded++; }
            else {
                selectMs=result.Milliseconds;prepareMs=result.PrepareMilliseconds;keep=result.Keep;requestAgeMs=(now-lastLaunch)*1000;
                if(result.Ids.Length>0) { appliedCamera=result.Camera;appliedBudget=result.Budget; }
                if(result.Model!=null)
                {
                    var timer=Stopwatch.StartNew();
                    if(result.Prepared!=null)renderer.SetPreparedFrame(result.Prepared);else renderer.SetFrame(result.Model);
                    commitMs=timer.Elapsed.TotalMilliseconds;
                    ids=result.Ids;updates++;
                }
                else skipped++;
            }
        }
        // Fixed mode still accepts an explicit count change from the panel.
        // No work at all is launched in the empty-scene diagnostic mode.
        if(!draw || selecting!=null || (!update&&!forceSelection) || (!forceSelection&&now-lastLaunch<period))return;
        var camera=update?Camera():(appliedCamera??data!.Reference);
        if(!forceSelection&&lastRequest!=null&&Vector3.DistanceSquared(camera.Position,lastRequest.Position)<.01f&&
            Vector3.Dot(camera.Forward,lastRequest.Forward)>.9961947f&&Vector3.Dot(camera.Right,lastRequest.Right)>.9961947f)return;
        bool explicitRequest=forceSelection;forceSelection=false;
        lastRequest=camera;lastLaunch=now;
        var d=data!;var prior=ids;
        int requestedBudget=budget,version=selectionVersion;float requestedRadius=radius,requestedPenalty=costPenalty;
        selecting=Task.Run(()=>Select(d.Source,d.Reference,d.Index,camera,prior,requestedBudget,requestedRadius,version,!explicitRequest,requestedPenalty,true));
    }
    private void ChangeSelection(bool request)
    {
        selectionVersion++;forceSelection=request;resetWindow=true;
    }
    private void DrawPanel()
    {
        UI.WindowBegin("Live performance",ref panelPose,new Vec2(.34f,0));
        UI.Label($"N={renderer!.Count:N0} / {budget:N0} | Scale {renderScale:P0}");UI.Label(stats);
        UI.Label($"Select {selectMs:F1} ms | Commit {commitMs:F1} ms");
        UI.Label($"Sort {renderer.LastSortMilliseconds:F1} ms | Keep {keep:P0}");
        if(appliedCamera!=null)UI.Label($"View error {LiveViewTransform.AngleDegrees(Camera().Forward,appliedCamera.Forward):F1} deg | Age {requestAgeMs:F0} ms");
        if(UI.Button($"Draw: {(draw?"ON":"OFF")}")) { draw=!draw;ChangeSelection(update||budget!=appliedBudget); }
        if(UI.Button($"Live selection: {(update?"ON":"OFF")}")) { update=!update;ChangeSelection(update||budget!=appliedBudget); }
        if(UI.Button($"Sort: {(freezeSort?"FROZEN":"ON")}")) { freezeSort=!freezeSort;resetWindow=true; }
        if(UI.Button($"Budget: {budget:N0} (switch)")) { budget=budget==50000?25000:50000;ChangeSelection(true); }
        UI.Label($"Radius {radius:F2} sigma");
        if(UI.HSlider("Radius",ref radius,1f,3f,.25f)) { ApplyProjection(width,height);if(update||budget!=appliedBudget)ChangeSelection(true);else resetWindow=true; }
        if(UI.Button($"Tight bounds: {(tight?"ON":"OFF")}")) { tight=!tight;ApplyProjection(width,height);resetWindow=true; }
        if(UI.Button($"Static shader: {(fast?"ON":"OFF")}")) { fast=!fast;renderer.SetStaticShaderPath(fast);resetWindow=true; }
        if(UI.Button($"Fast projection: {(projectFast?"ON":"OFF")}")) { projectFast=!projectFast;renderer.SetFastProjection(projectFast);resetWindow=true; }
        if(UI.Button($"Cost penalty: {costPenalty:F0}")) { costPenalty=costPenalty==0?1:costPenalty==1?4:0;ChangeSelection(true); }
        if(UI.Button($"Select interval: {period:F2}s")) { period=period<.4f?.5f:period<.9f?1f:.2f;resetWindow=true; }
        if(UI.Button("Exit"))SK.Quit();
        UI.WindowEnd();
    }
}
