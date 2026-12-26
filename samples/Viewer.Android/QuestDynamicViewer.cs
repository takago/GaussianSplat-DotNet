using GaussianSplat.Core;
using GaussianSplat.StereoKit;
using StereoKit;

namespace GaussianSplat.Quest;

internal static class QuestDynamicViewer
{
    private static void Report(string text)=>global::Android.Util.Log.Info("GaussianSplatViewer",text);
    public static void Run(string assets,string models,string settings,string? requested,int? budget,float? radius,float? renderScale,Func<bool> stopping) {
        if(stopping())return;
        DynamicQuality quality=new();
        if(File.Exists(settings))try{quality=DynamicQuality.Load(settings);}catch(Exception e){Report("Settings ignored: "+e.Message);}
        quality=quality with {Budget=budget??quality.Budget,Radius=radius??quality.Radius,RenderScale=renderScale??quality.RenderScale};quality.Validate();
        string? path=null;
        if(requested!=null){if(Path.GetFileName(requested)!=requested||Path.GetExtension(requested).ToLowerInvariant() is not (".splat" or ".ply" or ".glb"))throw new ArgumentException("Model must be a SPLAT, PLY or GLB filename");path=Path.Combine(models,requested);}
        // Request before SK.Initialize; unavailable extensions leave VR usable.
        QuestPassthrough.Request(Report);
        if(!SK.Initialize(new SKSettings{appName="GaussianSplat Viewer",assetsFolder=assets,mode=AppMode.XR,origin=OriginMode.Local,noFlatscreenFallback=true,renderMultisample=1,renderScaling=quality.RenderScale}))throw new InvalidOperationException("OpenXR initialization failed");
        try {
            Renderer.EnableSky=false;Renderer.ClearColor=new Color(.12f,.14f,.17f,1);Renderer.SetClip(.05f,200);
            var shader=Shader.FromFile("gaussian.hlsl.sks")??throw new InvalidOperationException("Gaussian shader missing");
            Report("Unified Quest viewer: Auto / Fixed / Dynamic / Animated");
            using var viewer=new DynamicViewer(shader,quality,settings,path,models,true,Report,unified:true);
            using var passthrough=new QuestPassthrough(Report);
            viewer.DrawHostControls=passthrough.DrawControls;
            void Frame(){viewer.Step();passthrough.Submit();}
            while(!stopping()&&SK.Step(Frame)){}
        }finally{Report("Dynamic shutdown XR");SK.Shutdown();}
    }
}
