using GaussianSplat.Core;
using GaussianSplat.StereoKit;
using StereoKit;
using System.Globalization;

internal static class DynamicDesktop
{
    public static int Run(string[] args) {
        string? path=null,models=null;bool unified=args.Contains("--server-viewer");string settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GaussianSplat-DotNet","dynamic.json");
        int width=1280,height=800;float size=.8f,trim=0,fov=60;bool flip=false,xr=false;bool? candidate=null;SceneSelectionMode? sceneOverride=null;
        int? budget=null;float? radius=null,cost=null,period=null,renderScale=null;
        for(int i=0;i<args.Length;i++) {
            string Next()=>args[++i];float F()=>float.Parse(Next(),CultureInfo.InvariantCulture);int I()=>int.Parse(Next(),CultureInfo.InvariantCulture);
            switch(args[i]) {
                case "--dynamic":case "--controls":case "--server-viewer":break;
                case "--candidate-selection":candidate=true;break;case "--legacy-selection":candidate=false;break;
                case "--scene-selection":sceneOverride=SceneSelectionModes.Parse(Next());break;
                case "--models":models=Next();break;
                case "--max":budget=I();break;case "--radius":radius=F();break;case "--cost":cost=F();break;case "--interval":period=F();break;case "--render-scale":renderScale=F();break;
                case "--settings":settings=Next();break;case "--width":width=I();break;case "--height":height=I();break;case "--size":size=F();break;case "--fit-trim":trim=F();break;case "--fov":fov=F();break;
                case "--flip-y":flip=true;break;case "--xr":xr=true;break;
                case "--help":Console.WriteLine("Viewer MODEL.splat|MODEL.ply|MODEL.spz --dynamic [--max N] [--radius R] [--cost C] [--interval SEC] [--settings FILE] [--width W --height H --fov DEG] [--size M --fit-trim F --flip-y] [--candidate-selection | --legacy-selection] [--scene-selection MODE] [--xr --render-scale F]");return 0;
                default:if(path!=null||args[i].StartsWith('-'))throw new ArgumentException("Unknown dynamic argument: "+args[i]);path=args[i];break;
            }
        }
        if((!unified&&path==null)||(path!=null&&!File.Exists(path)))throw new FileNotFoundException("Specify a SPLAT, PLY or SPZ model",path);
        if(width<320||height<240||width>7680||height>4320||!float.IsFinite(size)||size<=0||!float.IsFinite(trim)||trim<0||trim>=.25f||!float.IsFinite(fov)||fov<20||fov>120)throw new ArgumentException("Invalid dynamic viewer dimensions/fit/FOV");
        if(unified){models??=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(settings))!,"models");Directory.CreateDirectory(models);}
        var q=File.Exists(settings)?DynamicQuality.Load(settings):DynamicQuality.ViewerDefaults(renderScale:xr ? .70f : 1);
        q=q with {Budget=budget??q.Budget,Radius=radius??q.Radius,CostPenalty=cost??q.CostPenalty,IntervalSeconds=period??q.IntervalSeconds,RenderScale=renderScale??q.RenderScale};if(candidate.HasValue)q=q with {AdaptiveObjectSelection=candidate.Value,SceneSelection=candidate.Value?SceneSelectionMode.CenterTileCoverageFineWeight2:SceneSelectionMode.ScreenArea};if(sceneOverride.HasValue)q=q with {SceneSelection=sceneOverride.Value};q.Validate();
        Console.WriteLine($"Selection: Scene={q.SceneSelection}, AdaptiveObject={q.AdaptiveObjectSelection}");
        if(!SK.Initialize(new SKSettings{appName="GaussianSplat Dynamic Viewer",assetsFolder=Path.Combine(AppContext.BaseDirectory,"Assets"),mode=xr?AppMode.XR:AppMode.Simulator,flatscreenWidth=width,flatscreenHeight=height,renderMultisample=xr?1:0,renderScaling=xr?q.RenderScale:1}))return 2;
        try {
            Renderer.EnableSky=false;Renderer.ClearColor=new Color(.12f,.14f,.17f,1);Renderer.SetClip(.05f,200);if(!xr)Renderer.SetFOV(fov);
            var shader=Shader.FromFile("gaussian.hlsl.sks")??Shader.FromFile("gaussian.sks")??throw new InvalidOperationException("Gaussian shader missing");
            string[] bundledSamples=unified ? [Path.Combine(AppContext.BaseDirectory,"BundledSamples","magic-circle.glb"),Path.Combine(AppContext.BaseDirectory,"BundledSamples","magic-circle-namuamidabutsu.glb")] : [];
            using var viewer=new DynamicViewer(shader,q,settings,path,models??Path.GetDirectoryName(Path.GetFullPath(path!)),xr,Console.WriteLine,unified,size,flip,trim,fov,explicitObjectBudget:budget,bundledSamples:bundledSamples);
            while(SK.Step(viewer.Step)){}return 0;
        }finally{SK.Shutdown();}
    }
}
