using GaussianSplat.Core;
using GaussianSplat.StereoKit;
using StereoKit;
using System.Diagnostics;

namespace GaussianSplat.Quest;

internal static class QuestViewer
{
    private sealed record Loaded(string Path, GaussianModel Model, GltfScene? Scene, GltfPlayer? Player, bool Linearize);
    private static void Report(string message)=>global::Android.Util.Log.Info("GaussianSplatViewer",message);
    private static bool Supported(string path)=>Path.GetExtension(path).ToLowerInvariant() is ".splat" or ".ply" or ".glb";
    private static Loaded Read(string path,int max) {
        if(Path.GetExtension(path).Equals(".glb",StringComparison.OrdinalIgnoreCase)) {
            var scene=GltfScene.Load(path,max);return new(path,scene.Model,scene,scene.CreatePlayer(.8f),scene.ColorSpace=="srgb_rec709_display");
        }
        return new(path,GaussianModel.Load(path,max).Fit(.8f),null,null,true);
    }
    public static void Run(string assetDir,string demoDir,string modelDir,string? requested,int max,Func<bool> stopping) {
        if(stopping())return;
        if(!SK.Initialize(new SKSettings { appName="GaussianSplat Viewer",assetsFolder=assetDir,mode=AppMode.XR,
            origin=OriginMode.Local,noFlatscreenFallback=true,renderMultisample=1,renderScaling=1f }))
            throw new InvalidOperationException("OpenXR initialization failed");
        GaussianRenderer? render=null;
        Task<Loaded>? loading=null;
        try {
            var shader=Shader.FromFile("gaussian.hlsl.sks")??throw new InvalidOperationException("Gaussian shader not found");
            Renderer.EnableSky=false;Renderer.ClearColor=new Color(.12f,.14f,.17f,1);
            string[] files=Array.Empty<string>();int page=0,cap=max,loadedCap=0;
            string? active=null;GltfScene? scene=null;GltfPlayer? player=null;
            string status="Starting";int clip=0;bool playing=true,placed=false;int tab=0;
            float radius=2.5f,cutoff=1f/255f,variance=0,maxSigma=0,minOpacity=0,splatScale=1,objectScale=1,pitch=0,yaw=0,roll=0,distance=1.4f;
            float fps=0;int frames=0;var clock=Stopwatch.StartNew();double last=0,animStart=0;
            var pose=new Pose(new Vec3(0,0,-1.4f),Quat.Identity);
            var panel=new Pose(new Vec3(.4f,0,-.8f),Quat.Identity);
            void Refresh() {
                files=Directory.EnumerateFiles(demoDir).Concat(Directory.EnumerateFiles(modelDir)).Where(Supported).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).ToArray();
                page=0;
            }
            void Place() {
                var h=Input.Head;var c=h.position+h.Forward*distance;
                pose=new Pose(c,Quat.Identity);
                var p=h.position+h.Forward*.8f+new Vec3(.42f,0,0);
                panel=new Pose(p,Quat.LookAt(p,h.position));
            }
            void Projection() {
                if(render==null)return;
                var info=SK.System;int w=info.displayWidth,h=info.displayHeight;
                // Reported single-eye dimensions. Filter remains opt-in until validated on headset.
                render.SetProjection(Math.Max(w,1),Math.Max(h,1),w>0&&h>0?variance:0,w>0&&h>0?maxSigma:0,minOpacity,splatScale);
                render.SetQuality(radius,cutoff,false);
            }
            void StartLoad(string path) {
                if(loading!=null)return;
                render?.CompleteSort();render=null;scene=null;player=null;active=null;
                // Existing SK asset wrappers use finalizers. Never release while a sort is pending.
                GC.Collect();GC.WaitForPendingFinalizers();
                int limit=cap;status="Loading "+Path.GetFileName(path);Report(status+" max="+limit);
                loading=Task.Run(()=>Read(path,limit));loadedCap=limit;
            }
            Refresh();
            string first=files.FirstOrDefault(p=>requested!=null&&Path.GetFileName(p)==requested)??Path.Combine(demoDir,"torus-face-on.glb");
            StartLoad(first);
            Report($"Model directory: {modelDir}; requested MSAA=1; eye size={SK.System.displayWidth}x{SK.System.displayHeight}");
            while(!stopping()&&SK.Step(()=>{
                double now=clock.Elapsed.TotalSeconds;
                if(!placed){Place();placed=true;}
                if(loading?.IsCompleted==true) {
                    try {
                        var data=loading.GetAwaiter().GetResult();scene=data.Scene;player=data.Player;
                        render=new GaussianRenderer(data.Model,shader,data.Linearize,scene:scene,player:player){AsyncSort=scene==null||scene.Clips.Length==0};
                        active=data.Path;clip=0;animStart=now;playing=true;Projection();
                        status=$"{Path.GetFileName(active)} {data.Model.Splats.Length:N0}/{data.Model.SourceCount:N0}";Report(status);
                    }catch(Exception ex){status="Load failed: "+ex.GetType().Name;Report(ex.ToString());render=null;scene=null;player=null;}
                    finally{loading=null;}
                }
                if(render!=null) {
                    if(player!=null&&scene!=null&&scene.Clips.Length>0&&playing){player.Evaluate(clip,now-animStart);render.SetPose(player);}
                    // Small handle rather than model-sized hit box (scanned models can have large bounds).
                    UI.HandleBegin("Model grab",ref pose,new Bounds(new Vec3(0,.48f,0),new Vec3(.18f,.07f,.07f)));UI.HandleEnd();
                }
                UI.WindowBegin("GaussianSplat Viewer",ref panel,new Vec2(.36f,0));
                UI.Label(status);UI.Label($"FPS {fps:F1} | N={(render?.Count??0):N0}");
                UI.Label($"Sort {(render?.LastSortMilliseconds??0):F2} ms | upload {(render?.LastUploadMilliseconds??0):F2} ms");
                if(UI.Button("Recenter model + panel"))Place();
                if(UI.Button($"Page: {new[]{"Models","Transform","Quality"}[tab]} (next)"))tab=(tab+1)%3;
                if(tab==0){
                    if(UI.Button("Refresh model list"))Refresh();
                    UI.Label($"Files: {files.Length}  page {page+1}/{Math.Max(1,(files.Length+3)/4)}");
                    if(UI.Button("Previous page"))page=Math.Max(0,page-1);
                    if(UI.Button("Next page"))page=Math.Min(Math.Max(0,(files.Length-1)/4),page+1);
                    for(int i=page*4;i<Math.Min(files.Length,page*4+4);i++){
                        string label=Path.GetFileName(files[i]);if(label.Length>30)label=label[..27]+"...";
                        if(UI.Button($"{i+1}: {label}")&&loading==null)StartLoad(files[i]);
                    }
                    if(UI.Button($"Load limit: {cap:N0} (cycle)"))cap=cap<50000?50000:cap<100000?100000:cap<300000?300000:25000;
                    if(active!=null&&UI.Button($"Reload at {cap:N0} (loaded {loadedCap:N0})"))StartLoad(active);
                }
                if(tab==1){
                UI.Label($"Model scale {objectScale:F2}");UI.HSlider("Object scale",ref objectScale,.2f,3f,.05f);
                UI.Label($"Distance {distance:F2} m (recenter to apply)");UI.HSlider("Distance",ref distance,.6f,4f,.05f);
                UI.Label($"Pitch {pitch:F0}");UI.HSlider("Pitch",ref pitch,-180,180,5);
                UI.Label($"Yaw {yaw:F0}");UI.HSlider("Yaw",ref yaw,-180,180,5);
                UI.Label($"Roll {roll:F0}");UI.HSlider("Roll",ref roll,-180,180,5);
                if(UI.Button("Rotate 180 around Z"))roll=roll>=0?roll-180:roll+180;
                if(UI.Button("Reset transform")){pitch=yaw=roll=0;objectScale=1;distance=1.4f;Place();}
                if(scene!=null&&scene.Clips.Length>0){
                    if(UI.Button(playing?"Pause animation":"Play animation")){playing=!playing;if(playing)animStart=now;}
                    if(UI.Button($"Clip {clip+1}/{scene.Clips.Length} (next)")){clip=(clip+1)%scene.Clips.Length;animStart=now;playing=true;}
                }
                }
                var old=(radius,cutoff,variance,maxSigma,minOpacity,splatScale);
                if(tab==2){
                UI.Label($"Radius {radius:F2} sigma");UI.HSlider("Radius",ref radius,1,3,.1f);
                UI.Label($"Pixel variance {variance:F2} (experimental)");UI.HSlider("Variance",ref variance,0,2,.05f);
                UI.Label($"Max sigma {maxSigma:F0} px (0=off)");UI.HSlider("Max sigma",ref maxSigma,0,256,4);
                UI.Label($"Minimum opacity {minOpacity:F2}");UI.HSlider("Opacity",ref minOpacity,0,.5f,.01f);
                UI.Label($"Splat scale {splatScale:F2}");UI.HSlider("Splat scale",ref splatScale,.25f,2,.05f);
                UI.Label($"Alpha cutoff {cutoff:F3}");UI.HSlider("Cutoff",ref cutoff,1f/255f,.1f,.002f);
                if(UI.Button("Quality: high")){radius=3;cutoff=1f/255f;variance=0;maxSigma=0;minOpacity=0;splatScale=1;}
                if(UI.Button("Quality: balanced")){radius=2.5f;cutoff=1f/255f;variance=0;maxSigma=0;minOpacity=0;splatScale=1;}
                if(UI.Button("Quality: fast")){radius=2;cutoff=1f/255f;variance=0;maxSigma=0;minOpacity=0;splatScale=1;}
                }
                if(UI.Button("Exit"))SK.Quit();
                UI.WindowEnd();
                if(old!=(radius,cutoff,variance,maxSigma,minOpacity,splatScale))Projection();
                render?.Draw(Matrix.TRS(pose.position,pose.orientation*Quat.FromAngles(pitch,yaw,roll),objectScale));
                frames++;if(now-last>=2){fps=(float)(frames/(now-last));Report($"FPS {fps:F1} sort {(render?.LastSortMilliseconds??0):F2} ms upload {(render?.LastUploadMilliseconds??0):F2} ms N={render?.Count??0}");last=now;frames=0;}
            })) { }
        }finally{try{render?.CompleteSort();}finally{SK.Shutdown();}}
    }
}
