using System.Globalization;
using System.Diagnostics;
using System.Numerics;
using GaussianSplat.Core;
using GaussianSplat.StereoKit;
using StereoKit;

// One capture per process to bound GPU resource lifetime (including full reference meshes).
internal static class ObjectCapture
{
    public static int Run(string[] args,bool sweep=false,bool scene=false) {
        if(scene ? (args.Length!=16||sweep) : (args.Length is <6 or >12))throw new ArgumentException(scene?"--scene-capture MODEL MODE BUDGET RADIUS YAW OUTPUT.ppm BG GUARD PITCH 1 WIDTH HEIGHT SOURCE_X SOURCE_Y SOURCE_Z FIT_SIZE":"--object-capture MODEL MODE BUDGET RADIUS YAW OUTPUT.ppm [black|white] [none|reject20] [pitch] [distance-factor] [width] [height]");
        var path=args[0];
        if(!Enum.TryParse<ObjectSelectionMode>(args[1],true,out var mode)||!Enum.IsDefined(mode)||char.IsDigit(args[1][0]))throw new ArgumentException("Invalid selection mode.");
        int budget=int.Parse(args[2],CultureInfo.InvariantCulture);
        float radius=float.Parse(args[3],CultureInfo.InvariantCulture),yaw=float.Parse(args[4],CultureInfo.InvariantCulture);
        string output=args[5];bool white=args.Length>6&&args[6]=="white";
        if(args.Length>6&&args[6] is not ("white" or "black"))throw new ArgumentException("Expected black or white.");
        bool guard=args.Length<8||args[7]=="reject20";
        if(args.Length>7&&args[7] is not ("none" or "reject20"))throw new ArgumentException("Expected none or reject20.");
        if(budget<1||budget>DynamicGaussianSource.MaxRecords||mode!=ObjectSelectionMode.Full&&budget>DynamicQuality.MaxBudget||!float.IsFinite(radius)||radius<1||radius>3||!float.IsFinite(yaw))throw new ArgumentException("Invalid capture settings.");
        if(!Path.GetExtension(output).Equals(sweep?".csv":".ppm",StringComparison.OrdinalIgnoreCase)||File.Exists(output)||sweep&&File.Exists(output+".frames.csv"))throw new ArgumentException("Expected new .ppm or sweep .csv output.");
        if(sweep&&(mode is ObjectSelectionMode.Dynamic or ObjectSelectionMode.FixedScreenArea or ObjectSelectionMode.Full))throw new ArgumentException("Object sweep supports fixed bounded modes only.");
        float pitch=args.Length>8?float.Parse(args[8],CultureInfo.InvariantCulture):0;
        float distanceFactor=args.Length>9?float.Parse(args[9],CultureInfo.InvariantCulture):1;
        int width=args.Length>10?int.Parse(args[10],CultureInfo.InvariantCulture):1280;
        int height=args.Length>11?int.Parse(args[11],CultureInfo.InvariantCulture):800;
        if(!float.IsFinite(pitch)||MathF.Abs(pitch)>80||!float.IsFinite(distanceFactor)||distanceFactor<.25f||distanceFactor>4||width<320||width>3840||height<240||height>2160)throw new ArgumentException("Invalid diagnostic view.");
        if(sweep&&(yaw!=0||pitch!=0||distanceFactor!=1||white))throw new ArgumentException("Sweep uses its own fixed relative views; require yaw/pitch 0, distance 1, black.");
        if(scene&&mode is not (ObjectSelectionMode.Full or ObjectSelectionMode.Dynamic or ObjectSelectionMode.SurfaceArea))throw new ArgumentException("Scene capture supports Full, Dynamic or fixed SurfaceArea control only.");
        Vector3 sourcePosition=scene?new(float.Parse(args[12],CultureInfo.InvariantCulture),float.Parse(args[13],CultureInfo.InvariantCulture),float.Parse(args[14],CultureInfo.InvariantCulture)):Vector3.Zero;
        float fitSize=scene?float.Parse(args[15],CultureInfo.InvariantCulture):.8f;
        if(!float.IsFinite(sourcePosition.LengthSquared())||!float.IsFinite(fitSize)||fitSize<.1f||fitSize>1000)throw new ArgumentException("Invalid scene camera/size.");
        var load=Stopwatch.StartNew();var source=DynamicGaussianSource.Load(path,fitSize);double loadMs=load.Elapsed.TotalMilliseconds;
        var camera=ObjectExperiment.Camera(source,yaw,width,height);
        if(pitch!=0||distanceFactor!=1){
            var center=(source.Minimum+source.Maximum)*.5f;
            var rotation=Quaternion.CreateFromAxisAngle(camera.Right,pitch*MathF.PI/180);
            var forward=Vector3.Transform(camera.Forward,rotation);
            var down=Vector3.Transform(camera.Down,rotation);
            camera=camera with {Position=center-forward*Vector3.Distance(camera.Position,center)*distanceFactor,Forward=forward,Down=down};
        }
        // Scene positions are explicit decoded source coordinates (RDF for SPZ),
        // not a camera orbit outside the normalized bounding box.
        if(scene)camera=camera with {Position=source.Normalization.Point(sourcePosition),Name="scene-interior"};
        const float sceneNear=.05f;
        var watch=Stopwatch.StartNew();
        ObjectSelectionResult selection;
        if(mode==ObjectSelectionMode.Full){if(source.Count>budget)throw new InvalidOperationException("Full budget is smaller than valid count.");selection=new(ViewerRenderPolicy.FixedIds(source.Count,budget),source.Count,watch.Elapsed.TotalMilliseconds);}
        else if(mode==ObjectSelectionMode.Dynamic){
            SelectionCamera selectionView;
            if(scene){
                if(!Matrix4x4.Invert(camera.CameraToWorld,out var view))throw new InvalidOperationException("Invalid scene camera.");
                selectionView=source.CameraFor(Matrix4x4.Identity,new SelectionView(view,60,width,height,sceneNear,200));
            } else selectionView=ObjectExperiment.SelectionViewFor(source,camera);
            var result=source.Select(selectionView,DynamicQuality.ViewerDefaults(budget) with {Radius=radius});
            if(result.SourceIds.Length==0)throw new InvalidOperationException("No eligible Gaussian in diagnostic view.");
            selection=new(result.SourceIds,result.EligibleCount,watch.Elapsed.TotalMilliseconds);
        } else selection=ObjectExperiment.Select(source,mode,DynamicQuality.ViewerDefaults(budget) with {Radius=radius},yaw);
        watch.Restart();var model=source.CreateObjectModel(selection.Ids,mode);
        Console.WriteLine(FormattableString.Invariant($"ObjectCapture mode={mode} yaw={yaw} source={source.SourceCount} valid={source.Count} N={model.Splats.Length} eligible={selection.Eligible} select_ms={selection.Milliseconds:F2} model_ms={watch.Elapsed.TotalMilliseconds:F2} radius={radius} guard={guard} background={(white?"white":"black")} norm_center={source.Normalization.Center} norm_scale={source.Normalization.Scale:G9} load_ms={loadMs:F2} pitch={pitch:G} distance_factor={distanceFactor:G}"));
        if(scene)Console.WriteLine(FormattableString.Invariant($"SceneCapture source_x={sourcePosition.X:G9} source_y={sourcePosition.Y:G9} source_z={sourcePosition.Z:G9} scene_size={fitSize:G9} near={sceneNear:G9} far=200 inside_bounds={camera.Position.X>=source.Minimum.X&&camera.Position.X<=source.Maximum.X&&camera.Position.Y>=source.Minimum.Y&&camera.Position.Y<=source.Maximum.Y&&camera.Position.Z>=source.Minimum.Z&&camera.Position.Z<=source.Maximum.Z}"));
        if(!SK.Initialize(new SKSettings{appName="Gaussian Object Capture",assetsFolder=Path.Combine(AppContext.BaseDirectory,"Assets"),mode=AppMode.Simulator,flatscreenWidth=camera.Width,flatscreenHeight=camera.Height}))return 2;
        GaussianRenderer? render=null;
        try {
            Renderer.EnableSky=false;Renderer.ClearColor=white?new Color(1,1,1,1):new Color(0,0,0,1);
            var shader=Shader.FromFile("gaussian.hlsl.sks")??Shader.FromFile("gaussian.sks")??throw new InvalidOperationException("Gaussian shader missing");
            watch.Restart();render=new GaussianRenderer(model,shader){AsyncSort=sweep};
            Console.WriteLine(FormattableString.Invariant($"ObjectCaptureSetup renderer_ms={watch.Elapsed.TotalMilliseconds:F2} data_upload_ms={render.LastFrameUploadMilliseconds:F2} managed_bytes={GC.GetTotalMemory(false)}"));
            var quality=new RenderQuality(radius,1f/255f,true,0,0,0,1,guard?new ProjectionGuard(OversizeMode.Reject,.2f):default);
            render.ApplyQuality(quality,camera.Width,camera.Height);
            if(sweep) {
                using var bench=new ViewSweep(render,.8f,2,4,output,width,height,radius,1f/255f,true,false,objectYawOrbit:true);
                while(!bench.Completed&&SK.Step(bench.Step)) { }
                return bench.Completed?0:3;
            }
            ReferenceCapture.Run(render,camera,output,quality,false,scene?sceneNear:.2f);return 0;
        } finally {try{render?.CompleteSort();}finally{SK.Shutdown();}}
    }
}
