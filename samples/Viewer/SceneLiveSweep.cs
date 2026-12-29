using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using GaussianSplat.Core;
using GaussianSplat.StereoKit;
using StereoKit;

// Real asynchronous Update/Draw; synthetic head pose drives prediction, not moving model pose.
// Remap the display transform to the simulator head each frame. No screenshot work in timing.
internal static class SceneLiveSweep
{
    public static int Run(string[] args) {
        if(args.Length is not (8 or 10))throw new ArgumentException("--scene-live-sweep MODEL A|B|C|D|Weight2|Weight4|Weight8|CenterFirst50|CenterFirst75|CenterFirst90|RoundedRect|AdaptiveRoundedRect BUDGET OUTPUT.csv WIDTH HEIGHT SECONDS room|train [CAMERAS INDEX]");
        string mode=args[1],kind=args[7];
        int budget=int.Parse(args[2],CultureInfo.InvariantCulture),width=int.Parse(args[4],CultureInfo.InvariantCulture),height=int.Parse(args[5],CultureInfo.InvariantCulture);
        double seconds=double.Parse(args[6],CultureInfo.InvariantCulture);
        if(kind is not ("room" or "train")|| (kind=="train"&&args.Length!=10)||
            width<320||width>3840||height<240||height>2160||!double.IsFinite(seconds)||seconds<4||seconds>120)throw new ArgumentException("Invalid live sweep settings.");
        var selection=mode switch {"A"=>SceneSelectionMode.ScreenArea,"B" or "C" or "D"=>SceneSelectionMode.CenterTileCoverageFineWeight2,_=>SceneSelectionModes.Parse(mode)};
        var q=DynamicQuality.ViewerDefaults(budget,1) with {SceneSelection=selection,
            PrefetchEnabled=mode is not ("B" or "C"),Retention=mode=="B"?0:.15f,Margin=mode=="B"?0:.15f};q.Validate();
        Console.WriteLine($"LiveSweepStart mode={mode} scene_selection={selection} model={args[0]}");Console.Out.Flush();
        string output=Path.GetFullPath(args[3]);if(File.Exists(output))throw new IOException("Output exists: "+output);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        var source=DynamicGaussianSource.Load(args[0],8);
        ReferenceCamera? reference=null;
        if(args.Length==10) {
            var cameras=ReferenceCamera.Load(args[8]);var c=cameras[int.Parse(args[9],CultureInfo.InvariantCulture)];
            reference=c with {Width=width,Height=height,Fx=c.Fx*width/c.Width,Fy=c.Fy*height/c.Height};
        }
        var anchor=reference??new ReferenceCamera("room-origin",width,height,height*.5f/MathF.Tan(MathF.PI/6),height*.5f/MathF.Tan(MathF.PI/6),Vector3.Zero,Vector3.UnitX,-Vector3.UnitY,-Vector3.UnitZ);
        var position=source.Normalization.Point(anchor.Position);
        var rotation=Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(anchor.CameraToWorld));
        float fov=2*MathF.Atan(height*.5f/anchor.Fy)*180/MathF.PI;
        float near=reference==null?.05f:.2f*source.Normalization.Scale,far=reference==null?200:200*source.Normalization.Scale;
        if(!SK.Initialize(new SKSettings{appName="Gaussian Scene Live Sweep",assetsFolder=Path.Combine(AppContext.BaseDirectory,"Assets"),mode=AppMode.Simulator,flatscreenWidth=width,flatscreenHeight=height}))return 2;
        try {
            Renderer.EnableSky=false;Renderer.ClearColor=new Color(.12f,.14f,.17f,1);Renderer.SetClip(near,far);Renderer.SetFOV(fov);
            var shader=Shader.FromFile("gaussian.hlsl.sks")??Shader.FromFile("gaussian.sks")??throw new InvalidOperationException("Gaussian shader missing");
            using var render=new DynamicGaussianRenderer(source,shader,q,selectionReference:reference){PredictionReporter=Console.WriteLine,DetailedPredictionDiagnostics=false};
            using var csv=new StreamWriter(output,false);using var process=Process.GetCurrentProcess();
            csv.WriteLine("phase,elapsed_s,frame_ms,selected,eligible,select_ms,prepare_ms,commit_ms,sort_ms,request_age_ms,first_draw_ms,keep,updates,discarded,empty,holding,selecting,view_error_deg,position_error,managed_bytes,allocated_bytes,gc0,gc1,gc2,rss_bytes,data_upload_ms,index_upload_ms");
            var clock=Stopwatch.StartNew();double last=0;string? prevPhase=null;bool done=false;long rss=0;double nextRss=0;
            string? Phase(double t)=>t<0?"warmup":t<seconds?"slow_yaw":t<2*seconds?"fast_yaw":t<3*seconds?"translation":t<4*seconds?"reverse_stop":t<5*seconds?"stationary":null;
            double warmup=4;
            while(!done&&SK.Step(()=>{
                double now=clock.Elapsed.TotalSeconds,t=now-warmup;string? phase=Phase(t);
                var stats=render.Statistics;
                if(stats.Error!=null)throw new InvalidOperationException(stats.Error);
                if(now>=nextRss){process.Refresh();rss=process.WorkingSet64;nextRss=now+1;}
                // Previous frame interval belongs to previous submitted phase; skip transitions.
                if(phase!=null&&phase==prevPhase&&phase!="warmup")csv.WriteLine(FormattableString.Invariant($"{phase},{t:F4},{(now-last)*1000:F4},{stats.SelectedCount},{stats.EligibleCount},{stats.SelectMilliseconds:F4},{stats.PrepareMilliseconds:F4},{stats.CommitMilliseconds:F4},{stats.SortMilliseconds:F4},{stats.RequestAgeMilliseconds:F4},{stats.FirstDrawSubmitAgeMilliseconds:F4},{stats.Retention:F6},{stats.Updates},{stats.Discarded},{stats.EmptyResults},{(stats.HoldingPrevious?1:0)},{(stats.Selecting?1:0)},{stats.ViewErrorDegrees:F4},{stats.ViewPositionErrorSourceUnits:F6},{GC.GetTotalMemory(false)},{GC.GetTotalAllocatedBytes(false)},{GC.CollectionCount(0)},{GC.CollectionCount(1)},{GC.CollectionCount(2)},{rss},{render.LastDataUploadMilliseconds:F4},{render.LastIndexUploadMilliseconds:F4}"));
                if(phase==null){done=true;return;}
                double u=Math.Clamp((t%seconds)/seconds,0,1);
                float yaw=phase switch {"slow_yaw"=>(float)(45*Math.Sin(2*Math.PI*u)),"fast_yaw"=>(float)(35*Math.Sin(4*Math.PI*u)),"reverse_stop"=>(float)(u<.5?30*Math.Sin(4*Math.PI*u):0),_=>0};
                float move=phase=="translation"?(float)(.5*Math.Sin(Math.PI*u)):0;
                var eye=position+anchor.Right*(move*source.Normalization.Scale);
                var orientation=Quaternion.Normalize(rotation*Quaternion.CreateFromAxisAngle(Vector3.UnitY,yaw*MathF.PI/180));
                var world=Matrix4x4.CreateFromQuaternion(orientation)*Matrix4x4.CreateTranslation(eye);
                if(!Matrix4x4.Invert(world,out var view))throw new InvalidOperationException("Invalid synthetic pose");
                var actual=Input.Head;
                var actualWorld=DynamicGaussianRenderer.Numerics(Matrix.TRS(actual.position,actual.orientation,1));
                render.Update(new Matrix(Matrix4x4.Identity),new SelectionView(view,fov,width,height,near,far));
                render.Draw(new Matrix(view*actualWorld));
                prevPhase=phase;last=now;
            })){}
            csv.Flush();process.Refresh();Console.WriteLine(FormattableString.Invariant($"LiveSweep mode={mode} kind={kind} source={source.Count} updates={render.Statistics.Updates} peak_rss_bytes={process.PeakWorkingSet64} allocated_bytes={GC.GetTotalAllocatedBytes(false)}"));
            return done&&render.Statistics.HasAppliedSelection&&render.Statistics.Error==null?0:3;
        }finally{SK.Shutdown();}
    }
}
