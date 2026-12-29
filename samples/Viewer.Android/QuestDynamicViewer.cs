using GaussianSplat.Core;
using GaussianSplat.StereoKit;
using StereoKit;

namespace GaussianSplat.Quest;

internal static class QuestDynamicViewer
{
    private static void Report(string text)=>global::Android.Util.Log.Info("GaussianSplatViewer",text);
    public static void Run(string assets,string demos,string models,string settings,string? requested,int? budget,float? radius,float? renderScale,Func<bool> stopping,bool? selectionCandidate=null,string? sceneSelection=null) {
        if(stopping())return;
        // Quest-only defaults; a valid saved preset and explicit extras take precedence.
        DynamicQuality quality=DynamicQuality.ViewerDefaults(renderScale:.70f);
        if(File.Exists(settings))try{quality=DynamicQuality.Load(settings);}catch(Exception e){Report("Settings ignored: "+e.Message);}
        quality=quality with {Budget=budget??quality.Budget,Radius=radius??quality.Radius,RenderScale=renderScale??quality.RenderScale};if(selectionCandidate.HasValue)quality=quality with {AdaptiveObjectSelection=selectionCandidate.Value,SceneSelection=selectionCandidate.Value?SceneSelectionMode.CenterTileCoverageFineWeight2:SceneSelectionMode.ScreenArea};if(sceneSelection!=null)quality=quality with {SceneSelection=SceneSelectionModes.Parse(sceneSelection)};quality.Validate();
        string[] bundledSamples=[Path.Combine(demos,"magic-circle.glb"),Path.Combine(demos,"magic-circle-namuamidabutsu.glb")];
        string? path=null;
        if(requested!=null){
            path=ViewerModelCatalog.ResolveStartup(models,requested);
            if(!File.Exists(path))path=bundledSamples.FirstOrDefault(p=>Path.GetFileName(p)==requested&&File.Exists(p))??path;
        }
        // Request before SK.Initialize; unavailable extensions leave VR usable.
        QuestPassthrough.Request(Report);
        if(!SK.Initialize(new SKSettings{appName="GaussianSplat Viewer",assetsFolder=assets,mode=AppMode.XR,origin=OriginMode.Local,noFlatscreenFallback=true,renderMultisample=1,renderScaling=quality.RenderScale}))throw new InvalidOperationException("OpenXR initialization failed");
        try {
            Renderer.EnableSky=false;Renderer.ClearColor=new Color(.12f,.14f,.17f,1);Renderer.SetClip(.05f,200);
            var shader=Shader.FromFile("gaussian.hlsl.sks")??throw new InvalidOperationException("Gaussian shader missing");
            Report("Unified Quest viewer: Auto / Fixed / Dynamic / Animated");
            Report(FormattableString.Invariant($"Startup quality: scene_selection={quality.SceneSelection} adaptive_object={quality.AdaptiveObjectSelection} budget={quality.Budget} radius={quality.Radius:F2} scale={quality.RenderScale:F2} kernel={quality.SelectionKernelName} heap={(quality.DedicatedSelectionHeap?"fixed":"standard")} prefetch={quality.PrefetchEnabled} method={(quality.DirectionalPrefetch?"directional":"dual")} model={requested??"(none)"}"));
            var model=global::Android.OS.Build.Model;var device=global::Android.OS.Build.Device;
            var profile=ViewerObjectQuality.Detect(model,device);
            Report($"Quest device model={model} device={device} profile={profile}");
            using var viewer=new DynamicViewer(shader,quality,settings,path,models,true,Report,unified:true,deviceProfile:profile,explicitObjectBudget:budget,bundledSamples:bundledSamples);
            using var passthrough=new QuestPassthrough(Report);
            viewer.DrawHostControls=passthrough.DrawControls;
            void Frame(){viewer.Step();passthrough.Submit();}
            while(!stopping()&&SK.Step(Frame)){}
        }finally{Report("Dynamic shutdown XR");SK.Shutdown();}
    }
}
