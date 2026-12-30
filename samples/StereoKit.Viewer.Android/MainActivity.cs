using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Widget;

namespace GaussianSplat.Quest;

[Activity(Name="jp.takago.gaussiansplat.viewer.MainActivity", Label="GaussianSplat Viewer", MainLauncher=true,
    Exported=true, LaunchMode=LaunchMode.SingleTask, ConfigurationChanges=ConfigChanges.Orientation|ConfigChanges.ScreenSize|ConfigChanges.KeyboardHidden,
    Theme="@android:style/Theme.Material.NoActionBar.Fullscreen")]
[IntentFilter(new[]{Intent.ActionMain},Categories=new[]{Intent.CategoryLauncher,"com.oculus.intent.category.VR"})]
public sealed class MainActivity : Activity
{
    AndroidXrProcess? xr;
    protected override void OnCreate(Bundle? state) {
        base.OnCreate(state);
        AndroidXrProcess.Trace(this,"OnCreate");
        string root=FilesDir!.AbsolutePath;
        string assetDir=Path.Combine(root,"assets"), demoDir=Path.Combine(root,"demos");
        string modelDir=Path.Combine(GetExternalFilesDir(null)?.AbsolutePath??root,"models");
        string? requested=Intent?.GetStringExtra("model");
        int max=Math.Clamp(Intent?.GetIntExtra("max_gaussians",50000)??50000,1000,300000);
        bool trainPreview=Intent?.GetBooleanExtra("train_preview",false)??false;
        bool previewPanel=Intent?.GetBooleanExtra("preview_panel",false)??false;
        float previewRadius=Intent?.GetFloatExtra("preview_radius",3f)??3f;
        bool dynamicViewer=Intent?.GetBooleanExtra("dynamic_viewer",false)??false;
        // No extras (Quest launcher) now means the unified viewer. Keep explicit
        // old/benchmark paths, including callers that used dynamic_viewer=false.
        bool legacyViewer=(Intent?.GetBooleanExtra("legacy_viewer",false)??false)||
            (Intent?.HasExtra("dynamic_viewer")==true&&!dynamicViewer);
        int? dynamicBudget=Intent?.HasExtra("max_gaussians")==true?Intent.GetIntExtra("max_gaussians",50000):null;
        float? dynamicRadius=Intent?.HasExtra("preview_radius")==true?previewRadius:null;
        float? dynamicScale=Intent?.HasExtra("live_scale")==true?Intent.GetFloatExtra("live_scale",.70f):null;
        bool? selectionCandidate=Intent?.HasExtra("selection_candidate")==true?Intent.GetBooleanExtra("selection_candidate",false):null;
        string? sceneSelection=Intent?.GetStringExtra("scene_selection");
        bool livePreview=Intent?.GetBooleanExtra("live_preview",false)??false;
        bool liveGrid=Intent?.GetBooleanExtra("live_grid",false)??false;
        bool liveStable=Intent?.GetBooleanExtra("live_stable",true)??true;
        bool liveUpdate=Intent?.GetBooleanExtra("live_update",true)??true;
        float liveScale=Intent?.GetFloatExtra("live_scale",1f)??1f;
        bool liveDraw=Intent?.GetBooleanExtra("live_draw",true)??true;
        bool liveFreezeSort=Intent?.GetBooleanExtra("live_freeze_sort",false)??false;
        bool liveTight=Intent?.GetBooleanExtra("live_tight",false)??false;
        bool liveFast=Intent?.GetBooleanExtra("live_fast",false)??false;
        float liveCost=Intent?.GetFloatExtra("live_cost",0f)??0f;
        bool liveProjectFast=Intent?.GetBooleanExtra("live_project_fast",false)??false;
        float livePeriod=Intent?.GetFloatExtra("live_period",.2f)??.2f;
        xr=AndroidXrProcess.Start(this,shouldStop=>{
            Directory.CreateDirectory(assetDir); Directory.CreateDirectory(demoDir); Directory.CreateDirectory(modelDir);
            void Copy(string name,string dir) {
                string dest=Path.Combine(dir,name), temp=dest+".tmp";
                try {
                    using(var src=Assets!.Open(name)) using(var dst=File.Create(temp)) src.CopyTo(dst);
                    File.Move(temp,dest,true);
                } finally { if(File.Exists(temp))File.Delete(temp); }
            }
            Copy("gaussian.hlsl.sks",assetDir);
            foreach(var name in new[]{"torus-face-on.glb","torus-pitch.glb","robot-animated.glb","magic-circle.glb","magic-circle-namuamidabutsu.glb"}) Copy(name,demoDir);
            if(shouldStop())return;
            if(dynamicViewer||(!livePreview&&!trainPreview&&!legacyViewer))QuestDynamicViewer.Run(assetDir,demoDir,modelDir,Path.Combine(root,"dynamic-quality.json"),requested,dynamicBudget,dynamicRadius,dynamicScale,shouldStop,selectionCandidate,sceneSelection);
            else if(livePreview)QuestLivePreview.Run(assetDir,modelDir,requested,max,shouldStop,previewRadius,previewPanel,liveGrid,liveStable,liveUpdate,liveScale,liveDraw,liveFreezeSort,liveTight,liveFast,livePeriod,liveCost,liveProjectFast);
            else QuestViewer.Run(assetDir,demoDir,modelDir,requested,max,shouldStop,trainPreview,previewRadius,previewPanel);
        },()=>Toast.MakeText(this,"GaussianSplat: see adb logcat",ToastLength.Long)?.Show());
    }
    protected override void OnResume(){base.OnResume();AndroidXrProcess.Trace(this,"OnResume");}
    // A system menu or headset removal may pause XR temporarily. Do not recycle on pause.
    protected override void OnPause(){AndroidXrProcess.Trace(this,"OnPause");base.OnPause();}
    protected override void OnDestroy(){AndroidXrProcess.Trace(this,"OnDestroy");xr?.RequestStop();base.OnDestroy();}
}
