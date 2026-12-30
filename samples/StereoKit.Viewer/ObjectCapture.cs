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
        if(scene ? (args.Length is not (16 or 18)||sweep) : (args.Length is <6 or >12))throw new ArgumentException(scene?"--scene-capture MODEL MODE BUDGET RADIUS YAW OUTPUT.ppm BG GUARD PITCH 1 WIDTH HEIGHT SOURCE_X SOURCE_Y SOURCE_Z FIT_SIZE [CAMERAS_JSON INDEX]":"--object-capture MODEL MODE BUDGET RADIUS YAW OUTPUT.ppm [black|white] [none|reject20] [pitch] [distance-factor] [width] [height]");
        var path=args[0];
        if(string.IsNullOrEmpty(args[1])||char.IsDigit(args[1][0]))throw new ArgumentException("Invalid selection mode.");
        string selectionName=args[1];int mergePercent=0;SceneMergePolicy mergePolicy=SceneMergePolicy.Legacy;
        if(scene&&selectionName.StartsWith("Merge",StringComparison.Ordinal)) {
            if(selectionName.Length<8||!int.TryParse(selectionName.AsSpan(5,2),out mergePercent)||mergePercent is not (75 or 50 or 25))throw new ArgumentException("Invalid merge mode.");
            string suffix=selectionName[7..];
            if(suffix.StartsWith("Overlap",StringComparison.Ordinal)){mergePolicy=SceneMergePolicy.Overlap;suffix=suffix[7..];}
            else if(suffix.StartsWith("Wide",StringComparison.Ordinal)){mergePolicy=SceneMergePolicy.Wide;suffix=suffix[4..];}
            selectionName=suffix switch {"Full"=>"Full","Dynamic"=>"Dynamic","Tile"=>"CenterTileCoverageFineWeight2",_=>throw new ArgumentException("Invalid merge selection.")};
        }
        bool sceneExperiment=scene&&Enum.TryParse<SceneCoverageMode>(selectionName,false,out var parsedSceneMode)&&Enum.IsDefined(parsedSceneMode)&&selectionName==parsedSceneMode.ToString();
        // Separate enums: experimental Scene modes cannot be selected via Object settings.
        SceneCoverageMode sceneMode=sceneExperiment?Enum.Parse<SceneCoverageMode>(selectionName):SceneCoverageMode.Dynamic;
        ObjectSelectionMode mode;
        if(sceneExperiment)mode=ObjectSelectionMode.Dynamic;
        else if(!Enum.TryParse<ObjectSelectionMode>(selectionName,true,out mode)||!Enum.IsDefined(mode))throw new ArgumentException("Invalid selection mode.");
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
        int originalValid=source.Count;
        if(mergePercent!=0) {
            source=source.MergeSceneExperiment(mergePercent,out var merge,policy:mergePolicy);
            Console.WriteLine(FormattableString.Invariant($"SceneMerge input={merge.Input} output={merge.Output} target={merge.Target} passes={merge.Passes} alpha_clamped={merge.AlphaClamped} merge_ms={merge.Milliseconds:F2} sha256={merge.Sha256} policy={merge.Policy} probes={merge.Probes} probe_limited={merge.ProbeLimited} early_stopped={(merge.EarlyStopped?1:0)}")+string.Concat(Enum.GetValues<SceneMergeRejection>().Select(r=>FormattableString.Invariant($" reject_{r.ToString().ToLowerInvariant()}={merge.Rejections![(int)r]}"))));
            if(mode==ObjectSelectionMode.Full)budget=source.Count;
        }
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
        float sceneNear=.05f, sceneFar=200f;
        ReferenceCamera? sourceReference=null; int referenceIndex=-1;
        if(scene&&args.Length==18) {
            if(yaw!=0||pitch!=0||distanceFactor!=1)throw new ArgumentException("Reference camera requires zero yaw/pitch and distance factor 1.");
            var cameras=ReferenceCamera.Load(args[16]);
            referenceIndex=int.Parse(args[17],CultureInfo.InvariantCulture);
            if((uint)referenceIndex>=(uint)cameras.Length)throw new ArgumentOutOfRangeException(nameof(referenceIndex));
            var original=cameras[referenceIndex];
            sourceReference=original with {Width=width,Height=height,Fx=original.Fx*width/original.Width,Fy=original.Fy*height/original.Height};
            sourcePosition=original.Position;
            camera=sourceReference with {Position=source.Normalization.Point(sourcePosition),Name="scene-reference-"+referenceIndex};
            // Preserve the established train reference clip distances in source units.
            sceneNear=.2f*source.Normalization.Scale;sceneFar=200f*source.Normalization.Scale;
        }
        var watch=Stopwatch.StartNew();
        ObjectSelectionResult selection;
        SelectionCamera? sceneSelectionView=null;
        if(mode==ObjectSelectionMode.Full){if(source.Count>budget)throw new InvalidOperationException("Full budget is smaller than valid count.");selection=new(ViewerRenderPolicy.FixedIds(source.Count,budget),source.Count,watch.Elapsed.TotalMilliseconds);}
        else if(mode==ObjectSelectionMode.Dynamic){
            SelectionCamera selectionView;
            if(sourceReference!=null)selectionView=new SelectionCamera(sourceReference,.2,200,.1f);
            else if(scene){
                if(!Matrix4x4.Invert(camera.CameraToWorld,out var view))throw new InvalidOperationException("Invalid scene camera.");
                selectionView=source.CameraFor(Matrix4x4.Identity,new SelectionView(view,60,width,height,sceneNear,200));
            } else selectionView=ObjectExperiment.SelectionViewFor(source,camera);
            if(sceneExperiment)sceneSelectionView=selectionView;
            var q=DynamicQuality.ViewerDefaults(budget) with {Radius=radius};
            var result=sceneExperiment?source.SelectSceneExperiment(selectionView,q,sceneMode):source.Select(selectionView,q);
            if(result.SourceIds.Length==0)throw new InvalidOperationException("No eligible Gaussian in diagnostic view.");
            selection=new(result.SourceIds,result.EligibleCount,watch.Elapsed.TotalMilliseconds);
        } else selection=ObjectExperiment.Select(source,mode,DynamicQuality.ViewerDefaults(budget) with {Radius=radius},yaw);
        // Hash source IDs outside selection/model timing (supported hosts are little endian).
        if(scene)Console.WriteLine("SceneSelectionHash sha256="+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(selection.Ids.AsSpan()))).ToLowerInvariant());
        watch.Restart();SceneScaleStats scaleStats=default;
        var model=sceneExperiment?source.CreateSceneExperimentModel(selection.Ids,selection.Eligible,sceneMode,sceneSelectionView!.Value,guard,out scaleStats):source.CreateObjectModel(selection.Ids,mode);
        if(sceneExperiment)Console.WriteLine(FormattableString.Invariant($"SceneScale expanded={scaleStats.Expanded} guard_limited={scaleStats.GuardLimited} mean_scale={scaleStats.MeanScale:G9} max_scale={scaleStats.MaxScale:G9} area_ratio={scaleStats.AreaRatio:G9} analysis_ms={scaleStats.AnalysisMilliseconds:F2} apply_ms={scaleStats.ApplyMilliseconds:F2} cache_hit={(scaleStats.CacheHit?1:0)} projected_area_ratio={scaleStats.ProjectedAreaRatio:G9}"));
        Console.WriteLine(FormattableString.Invariant($"ObjectCapture mode={(mergePercent!=0?args[1]:sceneExperiment?sceneMode.ToString():mode.ToString())} yaw={yaw} source={source.SourceCount} valid={originalValid} N={model.Splats.Length} eligible={selection.Eligible} select_ms={selection.Milliseconds:F2} model_ms={watch.Elapsed.TotalMilliseconds:F2} radius={radius} guard={guard} background={(white?"white":"black")} norm_center={source.Normalization.Center} norm_scale={source.Normalization.Scale:G9} load_ms={loadMs:F2} pitch={pitch:G} distance_factor={distanceFactor:G}"));
        if(scene)Console.WriteLine(FormattableString.Invariant($"SceneCapture source_x={sourcePosition.X:G9} source_y={sourcePosition.Y:G9} source_z={sourcePosition.Z:G9} scene_size={fitSize:G9} near={sceneNear:G9} far={sceneFar:G9} inside_bounds={camera.Position.X>=source.Minimum.X&&camera.Position.X<=source.Maximum.X&&camera.Position.Y>=source.Minimum.Y&&camera.Position.Y<=source.Maximum.Y&&camera.Position.Z>=source.Minimum.Z&&camera.Position.Z<=source.Maximum.Z}"));
        if(sourceReference!=null)Console.WriteLine(FormattableString.Invariant($"SceneReference index={referenceIndex} fx={camera.Fx:G9} fy={camera.Fy:G9}"));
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
            ReferenceCapture.Run(render,camera,output,quality,false,scene?sceneNear:.2f,scene?sceneFar:200f);return 0;
        } finally {try{render?.CompleteSort();}finally{SK.Shutdown();}}
    }
}
