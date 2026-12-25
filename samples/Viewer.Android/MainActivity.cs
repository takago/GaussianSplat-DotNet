using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Widget;
using StereoKit;

namespace GaussianSplat.Quest;

[Activity(Name="jp.takago.gaussiansplat.viewer.MainActivity", Label="GaussianSplat Viewer", MainLauncher=true,
    Exported=true, LaunchMode=LaunchMode.SingleTask, ConfigurationChanges=ConfigChanges.Orientation|ConfigChanges.ScreenSize|ConfigChanges.KeyboardHidden,
    Theme="@android:style/Theme.Material.NoActionBar.Fullscreen")]
[IntentFilter(new[]{Intent.ActionMain},Categories=new[]{Intent.CategoryLauncher,"com.oculus.intent.category.VR"})]
public sealed class MainActivity : Activity
{
    Thread? renderThread;
    int stopping;
    protected override void OnCreate(Bundle? state) {
        base.OnCreate(state);
        string root=FilesDir!.AbsolutePath;
        string assetDir=Path.Combine(root,"assets"), demoDir=Path.Combine(root,"demos");
        string modelDir=Path.Combine(GetExternalFilesDir(null)?.AbsolutePath??root,"models");
        string? requested=Intent?.GetStringExtra("model");
        int max=Math.Clamp(Intent?.GetIntExtra("max_gaussians",50000)??50000,1000,300000);
        SK.AndroidActivity=this;
        renderThread=new Thread(()=>{
            try {
                Directory.CreateDirectory(assetDir); Directory.CreateDirectory(demoDir); Directory.CreateDirectory(modelDir);
                void Copy(string name,string dir) {
                    string dest=Path.Combine(dir,name), temp=dest+".tmp";
                    using(var src=Assets!.Open(name)) using(var dst=File.Create(temp)) src.CopyTo(dst);
                    File.Move(temp,dest,true);
                }
                Copy("gaussian.hlsl.sks",assetDir);
                foreach(var name in new[]{"torus-face-on.glb","torus-pitch.glb","robot-animated.glb"}) Copy(name,demoDir);
                QuestViewer.Run(assetDir,demoDir,modelDir,requested,max,()=>Volatile.Read(ref stopping)!=0);
            } catch(Exception ex) {
                global::Android.Util.Log.Error("GaussianSplatViewer",ex.ToString());
                RunOnUiThread(()=>Toast.MakeText(this,"GaussianSplat: see adb logcat",ToastLength.Long)?.Show());
            } finally { RunOnUiThread(()=>{if(!IsFinishing)Finish();}); }
        }) { Name="GaussianSplat XR" };
        renderThread.Start();
    }
    protected override void OnDestroy() { Interlocked.Exchange(ref stopping,1); base.OnDestroy(); }
}
