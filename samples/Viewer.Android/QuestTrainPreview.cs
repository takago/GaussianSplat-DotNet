using GaussianSplat.Core;
using GaussianSplat.StereoKit;
using StereoKit;
using System.Diagnostics;

namespace GaussianSplat.Quest;

// Isolated diagnostic preview: keep the normal viewer's large frame callback unchanged.
internal sealed class QuestTrainPreview
{
    private static void Report(string text)=>global::Android.Util.Log.Info("GaussianSplatViewer", "Preview fix1: "+text);
    private readonly string path;
    private readonly int count;
    private readonly bool showPanel;
    private readonly Shader shader;
    private readonly Stopwatch clock=Stopwatch.StartNew();
    private readonly ProjectionGuard guard=new(OversizeMode.Reject,.2f);
    private float radius;
    private GaussianRenderer? renderer;
    private Task<Loaded>? loading;
    private Loaded? loaded;
    private Pose modelPose;
    private Pose panelPose;
    private int width,height,frames,steps;
    private double lastReport;
    private bool firstDraw=true;

    private QuestTrainPreview(string path,int count,float radius,bool showPanel,Shader shader) {
        this.path=path;this.count=count;this.radius=radius;this.showPanel=showPanel;this.shader=shader;
    }
    public static void Run(string assetDir,string modelDir,string? requested,int count,Func<bool> stopping,float radius,bool showPanel) {
        if((count!=25000&&count!=50000)||requested!=$"{count}-screen-area.splat")throw new ArgumentException("Invalid train preview model.");
        if(!float.IsFinite(radius)||radius<1||radius>3)throw new ArgumentOutOfRangeException(nameof(radius));
        var path=Path.Combine(modelDir,requested!);
        if(!File.Exists(path)||!File.Exists(Path.ChangeExtension(path,".cameras.json")))throw new FileNotFoundException("Preview model or camera sidecar missing: "+path);
        Report("initialize XR");
        if(!SK.Initialize(new SKSettings { appName="GaussianSplat Viewer",assetsFolder=assetDir,mode=AppMode.XR,
            origin=OriginMode.Local,noFlatscreenFallback=true,renderMultisample=1,renderScaling=1f }))
            throw new InvalidOperationException("OpenXR initialization failed");
        QuestTrainPreview? state=null;
        try {
            Report("XR initialized; load shader");
            var shader=Shader.FromFile("gaussian.hlsl.sks")??throw new InvalidOperationException("Gaussian shader not found");
            Renderer.EnableSky=false;Renderer.ClearColor=new Color(0,0,0,1);
            state=new QuestTrainPreview(path,count,radius,showPanel,shader);
            Report("enter SK.Step loop");
            while(!stopping()&&SK.Step(state.Step)) { }
        } finally {
            try { state?.renderer?.CompleteSort(); }
            finally { Report("shutdown XR");SK.Shutdown(); }
        }
    }
    private void Step() {
        if(steps++==0)Report("first frame callback");
        var info=SK.System;
        int w=info.displayWidth,h=info.displayHeight;
        double now=clock.Elapsed.TotalSeconds;
        if(w<=0||h<=0||steps<3) {
            if(now-lastReport>=2){Report($"waiting for eye dimensions: {w}x{h}, frame={steps}");lastReport=now;}
            return;
        }
        if(loading==null&&renderer==null) {
            Report($"valid eye dimensions {w}x{h}; starting CPU load");
            loading=Task.Run(ReadModel);
            return;
        }
        if(renderer==null) {
            if(!loading!.IsCompleted)return;
            FinishLoad(w,h);
        }
        if(w!=width||h!=height)ApplyProjection(w,h);
        if(showPanel)DrawPanel();
        if(firstDraw)Report("first Gaussian draw begin");
        renderer!.Draw(Matrix.TRS(modelPose.position,modelPose.orientation,loaded!.FitSpan/.8f));
        if(firstDraw){Report("first Gaussian draw returned");firstDraw=false;}
        frames++;
        if(now-lastReport>=2) {
            Report($"FPS {frames/(now-lastReport):F1} sort {renderer.LastSortMilliseconds:F2} ms upload {renderer.LastUploadMilliseconds:F2} ms N={renderer.Count}");
            frames=0;lastReport=now;
        }
    }
    private Loaded ReadModel() {
        Report("CPU load begin");
        var data=QuestModelLoader.Read(path,count,GaussianSampling.Uniform);
        Report($"CPU load complete N={data.Model.Splats.Length}");
        return data;
    }
    private void FinishLoad(int w,int h) {
        Report("get CPU load result");
        loaded=loading!.GetAwaiter().GetResult();
        if(loaded.Model.Splats.Length!=count||loaded.Views==null||loaded.Views.Length==0||!float.IsFinite(loaded.FitSpan)||loaded.FitSpan<=0)
            throw new InvalidDataException("Preview model count, fit span or reference cameras invalid.");
        Report("create GaussianRenderer begin");
        renderer=new GaussianRenderer(loaded.Model,shader,loaded.Linearize){AsyncSort=true};
        Report("create GaussianRenderer complete");
        renderer.SetPanelPriority(showPanel);
        ApplyProjection(w,h);
        Align();
        var head=Input.Head;
        var pos=head.position+head.Forward*.8f+head.orientation*new Vec3(.35f,-.15f,0);
        panelPose=new Pose(pos,Quat.LookAt(pos,head.position));
        lastReport=clock.Elapsed.TotalSeconds;
        Report($"ready N={renderer.Count}, span={loaded.FitSpan:F3}, eye={w}x{h}, head={head.position}, pose={modelPose.position}");
    }
    private void ApplyProjection(int w,int h) {
        Report($"apply projection {w}x{h}, radius={radius:F1}");
        renderer!.ApplyQuality(new(radius,1f/255f,false,0,0,0,1,guard),w,h);
        width=w;height=h;
    }
    private void Align() {
        Report("align reference camera 0");
        var view=loaded!.Views![0];var head=Input.Head;
        var source=Quat.LookAt(new Vec3(0,0,0),view.F,view.U);
        modelPose.orientation=(head.orientation*source.Inverse).Normalized;
        modelPose.position=head.position-modelPose.orientation*(view.P-loaded.FitCenter);
    }
    private void DrawPanel() {
        UI.WindowBegin("Train preview fix1",ref panelPose,new Vec2(.28f,0));
        UI.Label($"N={count:N0} | Radius {radius:F1}");
        if(UI.Button("Reference 0"))Align();
        if(UI.Button("Radius 3 / 2.5 / 2")){radius=radius>2.75f?2.5f:radius>2.25f?2f:3f;ApplyProjection(width,height);}
        if(UI.Button("Exit"))SK.Quit();
        UI.WindowEnd();
    }
}
