using GaussianSplat.Core;
using GaussianSplat.StereoKit;
using StereoKit;
using System.Globalization;
using System.Diagnostics;

try {
    if(args.Length>0&&args[0]=="--scene-live-sweep")return SceneLiveSweep.Run(args[1..]);
    if(args.Length>0&&args[0]=="--scene-capture")return ObjectCapture.Run(args[1..],scene:true);
    if(args.Length>0&&args[0]=="--object-capture")return ObjectCapture.Run(args[1..]);
    if(args.Length>0&&args[0]=="--object-sweep")return ObjectCapture.Run(args[1..],true);
    if(args.Contains("--dynamic")||args.Contains("--server-viewer"))return DynamicDesktop.Run(args);
    string? path=null,camerasPath=null,capturePath=null; int cameraIndex=0; bool cpuCull=false,sceneView=false; int max=100_000,clipIndex=0; float size=.8f; double rate=1; bool xr=false,flip=false,spin=false,raw=false,sync=false,still=false,inspect=false,once=false;
    string? sweepPath=null; double warmup=2,measure=4; int width=1280,height=800,msaa=0; float radius=3f,alphaCutoff=1f/255f; bool tightBounds=false,noDraw=false;
    float variance=-1,fitTrim=0,maxSigmaPx=0,minOpacity=0,splatScale=1; var guard=new ProjectionGuard(); bool controls=false; GaussianSampling sampling=GaussianSampling.Uniform;
    for(int i=0;i<args.Length;i++) switch(args[i]) {
        case "--help": Console.WriteLine("Viewer [model.glb|model.gltf|model.ply|model.splat|model.spz] [--clip N] [--static] [--once] [--rate X] [--inspect] [--max N] [--size meters] [--flip-y] [--xr] [--spin] [--raw-colors] [--sync-sort] [--sweep CSV] [--warmup SEC] [--measure SEC] [--width PX] [--height PX] [--radius 1..3] [--variance 0..4] [--max-sigma-px PX | --max-sigma-fraction F] [--oversize reject|clamp] [--center-margin 0|1..4] [--near-sigma 0..3] [--min-opacity 0..1] [--splat-scale X] [--fit-trim 0..0.24] [--sampling uniform|opacity|prefix|importance] [--controls] [--alpha-cutoff X] [--tight-bounds] [--no-draw (sweep only)] [--msaa 1|2|4|8 (XR only)] [--cameras FILE --camera-index N --capture FILE.ppm [--cpu-cull] | --scene-view --cameras FILE --camera-index N]"); return 0;
        case "--scene-view":sceneView=true;break;
        case "--cameras":camerasPath=args[++i];break;
        case "--camera-index":cameraIndex=int.Parse(args[++i],CultureInfo.InvariantCulture);break;
        case "--capture":capturePath=args[++i];break;
        case "--cpu-cull":cpuCull=true;break;
        case "--sweep":sweepPath=args[++i];break;
        case "--warmup":warmup=double.Parse(args[++i],CultureInfo.InvariantCulture);break;
        case "--measure":measure=double.Parse(args[++i],CultureInfo.InvariantCulture);break;
        case "--width":width=int.Parse(args[++i],CultureInfo.InvariantCulture);break;
        case "--height":height=int.Parse(args[++i],CultureInfo.InvariantCulture);break;
        case "--variance":variance=float.Parse(args[++i],CultureInfo.InvariantCulture);break;
        case "--max-sigma-px":maxSigmaPx=float.Parse(args[++i],CultureInfo.InvariantCulture);break;
        case "--max-sigma-fraction":guard=guard with {SigmaFraction=float.Parse(args[++i],CultureInfo.InvariantCulture)};break;
        case "--oversize":guard=guard with {Mode=args[++i] switch {"reject"=>OversizeMode.Reject,"clamp"=>OversizeMode.Clamp,_=>throw new ArgumentException("Expected reject or clamp")}};break;
        case "--center-margin":guard=guard with {CenterMargin=float.Parse(args[++i],CultureInfo.InvariantCulture)};break;
        case "--near-sigma":guard=guard with {NearSigma=float.Parse(args[++i],CultureInfo.InvariantCulture)};break;
        case "--min-opacity":minOpacity=float.Parse(args[++i],CultureInfo.InvariantCulture);break;
        case "--splat-scale":splatScale=float.Parse(args[++i],CultureInfo.InvariantCulture);break;
        case "--fit-trim":fitTrim=float.Parse(args[++i],CultureInfo.InvariantCulture);break;
        case "--sampling":sampling=args[++i] switch { "uniform"=>GaussianSampling.Uniform,"opacity"=>GaussianSampling.Opacity,"prefix"=>GaussianSampling.Prefix,"importance"=>GaussianSampling.Importance,_=>throw new ArgumentException("Unknown sampling method")};break;
        case "--controls":controls=true;break;
        case "--radius":radius=float.Parse(args[++i],CultureInfo.InvariantCulture);break;
        case "--alpha-cutoff":alphaCutoff=float.Parse(args[++i],CultureInfo.InvariantCulture);break;
        case "--tight-bounds":tightBounds=true;break;
        case "--no-draw":noDraw=true;break;
        case "--msaa":msaa=int.Parse(args[++i],CultureInfo.InvariantCulture);if(msaa is not (1 or 2 or 4 or 8))throw new ArgumentException("MSAA must be 1, 2, 4 or 8.");break;
        case "--max": max=int.Parse(args[++i],CultureInfo.InvariantCulture);break;
        case "--size":size=float.Parse(args[++i],CultureInfo.InvariantCulture);break;
        case "--clip":clipIndex=int.Parse(args[++i],CultureInfo.InvariantCulture);break;
        case "--rate":rate=double.Parse(args[++i],CultureInfo.InvariantCulture);break;
        case "--xr":xr=true;break;case "--flip-y":flip=true;break;case "--spin":spin=true;break;case "--raw-colors":raw=true;break;case "--sync-sort":sync=true;break;case "--static":still=true;break;case "--inspect":inspect=true;break;case "--once":once=true;break;
        default:if(path!=null||args[i].StartsWith('-'))throw new ArgumentException("Unknown argument: "+args[i]);path=args[i];break;
    }
    if(max<1||max>GaussianRenderer.MaxGaussians||!float.IsFinite(size)||size<=0||!double.IsFinite(rate)||rate<=0)throw new ArgumentException("Invalid max, size or rate.");
    if(width<320||width>7680||height<240||height>4320||!double.IsFinite(warmup)||warmup<1||warmup>60||!double.IsFinite(measure)||measure<1||measure>120)throw new ArgumentException("Invalid sweep settings.");
    if(sweepPath!=null&&(xr||inspect||spin))throw new ArgumentException("Sweep is desktop only; do not use --xr, --inspect or --spin.");
    if(msaa!=0&&!xr)throw new ArgumentException("StereoKit 0.3.11 desktop target is hard-coded to 8x MSAA; --msaa is XR only.");
    if(noDraw&&sweepPath==null)throw new ArgumentException("--no-draw requires --sweep.");
    if(!float.IsFinite(radius)||radius<1||radius>3||!float.IsFinite(alphaCutoff)||alphaCutoff<=0||alphaCutoff>.25f)throw new ArgumentException("Radius must be 1..3; alpha cutoff must be >0 and <=0.25.");
    bool external=path!=null&&(Path.GetExtension(path).ToLowerInvariant() is ".splat" or ".ply" or ".spz");
    ReferenceCamera? reference=null;
    if(sceneView||camerasPath!=null||capturePath!=null||cpuCull||cameraIndex!=0) {
        if(sceneView) {
            if(camerasPath==null||capturePath!=null||!external||xr||sweepPath!=null||cpuCull||spin||flip||fitTrim!=0||inspect)
                throw new ArgumentException("Scene preview requires PLY/SPLAT/SPZ and --cameras FILE; no capture, XR, sweep, CPU culling, spin, flip, trim or inspect.");
        } else if(camerasPath==null||capturePath==null||!external||xr||sweepPath!=null||controls||spin||flip||fitTrim!=0||inspect||!Path.GetExtension(capturePath).Equals(".ppm",StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Reference capture requires PLY/SPLAT/SPZ, --cameras FILE --capture FILE.ppm; no XR, sweep, controls, spin, flip, trim or inspect.");
        var cameras=ReferenceCamera.Load(camerasPath);if((uint)cameraIndex>=(uint)cameras.Length)throw new ArgumentOutOfRangeException(nameof(cameraIndex));reference=cameras[cameraIndex];
        if(reference.Width>7680||reference.Height>4320)throw new ArgumentException("Reference output exceeds 7680x4320.");
        width=reference.Width;height=reference.Height;still=true;if(!sceneView)sync=true;
    }
    // Preserve test3's synthetic sweep settings; use classic 0.3 pixel^2 filter for desktop external-model viewing.
    if(variance==-1)variance=external && !xr && sweepPath==null && reference==null ? .3f : 0f;
    if(!float.IsFinite(variance)||variance<0||variance>4||!float.IsFinite(fitTrim)||fitTrim<0||fitTrim>=.25f||!float.IsFinite(maxSigmaPx)||maxSigmaPx<0||!float.IsFinite(minOpacity)||minOpacity<0||minOpacity>1||!float.IsFinite(splatScale)||splatScale<=0||splatScale>4)throw new ArgumentException("Invalid projection or fit settings.");
    if((sampling!=GaussianSampling.Uniform||fitTrim!=0)&&!external)throw new ArgumentException("--sampling and --fit-trim apply only to PLY/SPLAT/SPZ.");
    _=guard.ResolveSigma(maxSigmaPx,width,height);
    if(xr&&(variance!=0||maxSigmaPx!=0||guard!=default||controls))throw new ArgumentException("Pixel-space projection options and controls are desktop-only in test4.");
    if(controls&&sweepPath!=null)throw new ArgumentException("Interactive controls cannot be used in sweeps.");
    if(sweepPath!=null)still=true;
    var watch=Stopwatch.StartNew();GltfScene? scene=null;GltfPlayer? player=null;
    if(path!=null&&(Path.GetExtension(path).ToLowerInvariant() is ".glb" or ".gltf")) {scene=GltfScene.Load(path,max);player=scene.CreatePlayer(size,flip);}
    var rawModel=scene?.Model??(path==null?GaussianModel.Demo(Math.Min(max,5000)):GaussianModel.Load(path,max,sampling));
    var model=scene!=null||reference!=null?rawModel:rawModel.Fit(size,flip,fitTrim);
    bool animated=!still&&scene!=null&&scene.Clips.Length>0;
    if(animated&&(clipIndex<0||clipIndex>=scene!.Clips.Length))throw new ArgumentOutOfRangeException("--clip");
    Console.WriteLine($"Loaded {model.Splats.Length:N0}/{model.SourceCount:N0} Gaussians in {watch.Elapsed.TotalSeconds:F2}s");
    if(scene!=null){Console.WriteLine($"Nodes={scene.Nodes.Length}; colorSpace={scene.ColorSpace}; source SH degree={scene.MaxShDegree}; rendered SH degree=0");for(int i=0;i<scene.Clips.Length;i++)Console.WriteLine($"Clip {i}: {scene.Clips[i].Name} ({scene.Clips[i].Duration:F2}s)");}
    if(external){
        var lengths=model.Splats.Select(g=>Math.Max(g.AxisX.Length(),Math.Max(g.AxisY.Length(),g.AxisZ.Length()))).ToArray();Array.Sort(lengths);
        float Q(double p)=>lengths[(int)((lengths.Length-1)*p)];
        Console.WriteLine(FormattableString.Invariant($"Sampling={sampling}; fit trim={fitTrim}; model-space max-axis sigma: p50={Q(.5):G5} p95={Q(.95):G5} p99={Q(.99):G5} max={lengths[^1]:G5}"));
    }
    if(inspect)return 0;
    if(!SK.Initialize(new SKSettings{appName="GaussianSplat Viewer",assetsFolder=Path.Combine(AppContext.BaseDirectory,"Assets"),mode=xr?AppMode.XR:AppMode.Simulator,flatscreenWidth=width,flatscreenHeight=height,renderMultisample=msaa}))return 2;
    GaussianRenderer? render=null;
    try {
        var shader=Shader.FromFile("gaussian.hlsl.sks")??Shader.FromFile("gaussian.sks");if(shader==null)throw new InvalidOperationException("Gaussian shader not found. Run make build.");
        Renderer.EnableSky=false;Renderer.ClearColor=new Color(.12f,.14f,.17f,1);
        bool linear=!raw&&(scene==null||scene.ColorSpace=="srgb_rec709_display");
        render=new GaussianRenderer(model,shader,linear,scene:scene,player:player){AsyncSort=!sync&&!animated};
        render.ApplyQuality(new(radius,alphaCutoff,tightBounds,variance,maxSigmaPx,minOpacity,splatScale,guard),width,height);
        Console.WriteLine(FormattableString.Invariant($"Projection: variance={variance} px^2, max sigma={guard.ResolveSigma(maxSigmaPx,width,height)} px (0=off), mode={guard.Mode}, fraction={guard.SigmaFraction}, center margin={guard.CenterMargin}, near sigma={guard.NearSigma}, min opacity={minOpacity}, scale={splatScale}"));
        Console.WriteLine(FormattableString.Invariant($"Quality: radius={radius} sigma, alpha cutoff={alphaCutoff:G9}, tight bounds={tightBounds}, no draw={noDraw}; MSAA request={(xr?(msaa==0?"default":msaa.ToString()):"desktop fixed 8x")}"));
        if(sceneView)Renderer.ClearColor=new Color(0,0,0,1);
        if(reference!=null&&!sceneView){
            Renderer.ClearColor=new Color(0,0,0,1);
            ReferenceCapture.Run(render,reference,capturePath!,new(radius,alphaCutoff,tightBounds,variance,maxSigmaPx,minOpacity,splatScale,guard),cpuCull);
            return 0;
        }
        if(sweepPath!=null){
            using var sweep=new ViewSweep(render,size,warmup,measure,sweepPath,width,height,radius,alphaCutoff,tightBounds,noDraw);
            while(!sweep.Completed && SK.Step(sweep.Step)) { }
            if(!sweep.Completed){Console.Error.WriteLine("Sweep interrupted: partial CSV retained.");return 3;}
            return 0;
        }
        var head=Input.Head;var center=head.position+head.Forward*Math.Max(1.4f,size*1.8f);var pose=new Pose(center,Quat.Identity);
        var panelPos=head.position+head.Forward*.75f+new Vec3(.32f,.12f,0);
        var panel=new Pose(panelPos,Quat.LookAt(panelPos,head.position));
        float yaw=0;long frames=0;double last=0,prev=-1;bool scenePlaced=false;watch.Restart();
        SK.Run(()=>{
            double now=watch.Elapsed.TotalSeconds;
            if(animated){double time=now*rate;if(once)time=Math.Min(time,scene!.Clips[clipIndex].Duration);if(time!=prev){player!.Evaluate(clipIndex,time,!once);render.SetPose(player);prev=time;}}
            if(spin)yaw+=Time.Stepf*20;
            if(sceneView) {
                // Match the source camera pose to the simulator head at startup.
                // Raw source units remain intact; navigation then uses the simulator camera.
                if(!scenePlaced) {
                    var c=reference!;var h=Input.Head;
                    static Vec3 V(System.Numerics.Vector3 v)=>new(v.X,v.Y,v.Z);
                    var source=Quat.LookAt(new Vec3(0,0,0),V(c.Forward),V(c.Up));
                    pose.orientation=(h.orientation*source.Inverse).Normalized;
                    pose.position=h.position-pose.orientation*V(c.Position);
                    scenePlaced=true;
                    Console.WriteLine($"Scene preview: camera {cameraIndex} ({c.Name}), raw coordinates, 1 m/source unit; simulator FOV may differ from reference capture.");
                }
            } else {UI.HandleBegin("GaussianSplat model",ref pose,render.Bounds);UI.HandleEnd();}
            if(controls){
                var old=(radius,variance,maxSigmaPx,minOpacity,splatScale,alphaCutoff,guard);
                UI.WindowBegin("Gaussian quality",ref panel,new Vec2(.30f,0));
                UI.Label($"Radius {radius:F2} sigma");UI.HSlider("Radius",ref radius,1,3,.1f);
                UI.Label($"Pixel variance {variance:F2}");UI.HSlider("Variance",ref variance,0,2,.05f);
                UI.Label($"Max sigma {guard.ResolveSigma(maxSigmaPx,width,height):F0} px (0=off)");
                if(UI.HSlider("Max sigma",ref maxSigmaPx,0,1024,4))guard=guard with {SigmaFraction=0};
                if(UI.Button($"Oversize: {guard.Mode}"))guard=guard with {Mode=guard.Mode==OversizeMode.Reject?OversizeMode.Clamp:OversizeMode.Reject};
                if(UI.Button("Scene: reject 20%")){maxSigmaPx=0;guard=new(OversizeMode.Reject,.2f);}
                if(UI.Button("Scene: clamp 20%")){maxSigmaPx=0;guard=new(OversizeMode.Clamp,.2f);}
                if(UI.Button($"Center guard: {guard.CenterMargin:F1}"))guard=guard with {CenterMargin=guard.CenterMargin>0?0:1.2f};
                if(UI.Button($"Eye guard: {guard.NearSigma:F1} sigma"))guard=guard with {NearSigma=guard.NearSigma>0?0:1f};
                UI.Label($"Minimum opacity {minOpacity:F2}");UI.HSlider("Opacity",ref minOpacity,0,.5f,.01f);
                UI.Label($"Scale {splatScale:F2}");UI.HSlider("Scale",ref splatScale,.25f,2,.05f);
                UI.Label($"Alpha cutoff {alphaCutoff:F3}");UI.HSlider("Cutoff",ref alphaCutoff,1f/255f,.1f,.002f);
                if(UI.Button("Reset")){radius=3;variance=.3f;maxSigmaPx=0;minOpacity=0;splatScale=1;alphaCutoff=1f/255f;guard=default;}
                UI.WindowEnd();
                if(old!=(radius,variance,maxSigmaPx,minOpacity,splatScale,alphaCutoff,guard)){render.ApplyQuality(new(radius,alphaCutoff,tightBounds,variance,maxSigmaPx,minOpacity,splatScale,guard),width,height);
                    Console.WriteLine(FormattableString.Invariant($"Quality changed: radius={radius:F2}, variance={variance:F2}, maxSigmaPx={maxSigmaPx:F0}, minOpacity={minOpacity:F2}, scale={splatScale:F2}, cutoff={alphaCutoff:G9}, guard={guard}"));}
            }
            render.Draw(Matrix.TRS(pose.position,pose.orientation*Quat.FromAngles(0,yaw,0),1));frames++;
            if(now-last>=2){Console.WriteLine($"FPS {frames/(now-last):F1} | sort {render.LastSortMilliseconds:F2} ms | index upload {render.LastUploadMilliseconds:F2} ms | last pose/data upload {render.LastFrameUploadMilliseconds:F2} ms | N={render.Count:N0}");frames=0;last=now;}
        });
    }finally{try{render?.CompleteSort();}finally{SK.Shutdown();}}
    return 0;
}catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
