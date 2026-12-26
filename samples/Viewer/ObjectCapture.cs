using System.Globalization;
using System.Diagnostics;
using GaussianSplat.Core;
using GaussianSplat.StereoKit;
using StereoKit;

// One capture per process to bound GPU resource lifetime (including full reference meshes).
internal static class ObjectCapture
{
    public static int Run(string[] args) {
        if(args.Length is <6 or >8)throw new ArgumentException("--object-capture MODEL MODE BUDGET RADIUS YAW OUTPUT.ppm [black|white] [none|reject20]");
        var path=args[0];
        if(!Enum.TryParse<ObjectSelectionMode>(args[1],true,out var mode)||!Enum.IsDefined(mode)||char.IsDigit(args[1][0]))throw new ArgumentException("Invalid selection mode.");
        int budget=int.Parse(args[2],CultureInfo.InvariantCulture);
        float radius=float.Parse(args[3],CultureInfo.InvariantCulture),yaw=float.Parse(args[4],CultureInfo.InvariantCulture);
        string output=args[5];bool white=args.Length>6&&args[6]=="white";
        if(args.Length>6&&args[6] is not ("white" or "black"))throw new ArgumentException("Expected black or white.");
        bool guard=args.Length<8||args[7]=="reject20";
        if(args.Length>7&&args[7] is not ("none" or "reject20"))throw new ArgumentException("Expected none or reject20.");
        if(budget<1||budget>DynamicGaussianSource.MaxRecords||mode!=ObjectSelectionMode.Full&&budget>DynamicQuality.MaxBudget||!float.IsFinite(radius)||radius<1||radius>3||!float.IsFinite(yaw))throw new ArgumentException("Invalid capture settings.");
        if(!Path.GetExtension(output).Equals(".ppm",StringComparison.OrdinalIgnoreCase)||File.Exists(output))throw new ArgumentException("Expected new .ppm output.");
        var source=DynamicGaussianSource.Load(path);var camera=ObjectExperiment.Camera(source,yaw);
        var watch=Stopwatch.StartNew();
        ObjectSelectionResult selection;
        if(mode==ObjectSelectionMode.Full){if(source.Count>budget)throw new InvalidOperationException("Full budget is smaller than valid count.");selection=new(ViewerRenderPolicy.FixedIds(source.Count,budget),source.Count,watch.Elapsed.TotalMilliseconds);}
        else selection=ObjectExperiment.Select(source,mode,DynamicQuality.ViewerDefaults(budget) with {Radius=radius},yaw);
        watch.Restart();var model=source.CreateModel(selection.Ids);
        Console.WriteLine(FormattableString.Invariant($"ObjectCapture mode={mode} yaw={yaw} source={source.SourceCount} valid={source.Count} N={model.Splats.Length} eligible={selection.Eligible} select_ms={selection.Milliseconds:F2} model_ms={watch.Elapsed.TotalMilliseconds:F2} radius={radius} guard={guard} background={(white?"white":"black")} norm_center={source.Normalization.Center} norm_scale={source.Normalization.Scale:G9}"));
        if(!SK.Initialize(new SKSettings{appName="Gaussian Object Capture",assetsFolder=Path.Combine(AppContext.BaseDirectory,"Assets"),mode=AppMode.Simulator,flatscreenWidth=camera.Width,flatscreenHeight=camera.Height}))return 2;
        GaussianRenderer? render=null;
        try {
            Renderer.EnableSky=false;Renderer.ClearColor=white?new Color(1,1,1,1):new Color(0,0,0,1);
            var shader=Shader.FromFile("gaussian.hlsl.sks")??Shader.FromFile("gaussian.sks")??throw new InvalidOperationException("Gaussian shader missing");
            render=new GaussianRenderer(model,shader){AsyncSort=false};
            var quality=new RenderQuality(radius,1f/255f,true,0,0,0,1,guard?new ProjectionGuard(OversizeMode.Reject,.2f):default);
            render.ApplyQuality(quality,camera.Width,camera.Height);
            ReferenceCapture.Run(render,camera,output,quality,false);return 0;
        } finally {try{render?.CompleteSort();}finally{SK.Shutdown();}}
    }
}
