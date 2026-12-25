using GaussianSplat.Core;
using GaussianSplat.StereoKit;
using StereoKit;
using System.Diagnostics;

namespace GaussianSplat.Quest;

internal static class QuestViewer
{
    // Separate panels and train reference views v1.
    private sealed record Loaded(string Path, GaussianModel Model, GltfScene? Scene, GltfPlayer? Player, bool Linearize, Vec3 FitCenter=default, float FitSpan=0);
    // Camera positions and forward/up vectors from antimatter15/splat main.js,
    // MIT licensed, https://github.com/antimatter15/splat/blob/main/main.js
    // The camera basis in the source is OpenCV (+Z forward, +Y down).
    private static readonly (Vec3 P,Vec3 F,Vec3 U)[] TrainViews = {
        (new(-3.008989f,-.110865f,-3.752764f),new(.477066f,-.057587f,.876979f),new(-.069260f,-.997211f,-.027805f)),
        (new(-2.519978f,-.097047f,-3.624773f),new(-.057519f,-.093555f,.993951f),new(.011929f,-.995593f,-.093020f)),
        (new(-.773753f,-.336427f,-2.935897f),new(-.006961f,-.082209f,.996591f),new(-.013742f,-.996513f,-.082299f)),
        (new(1.219822f,-.219669f,-2.318316f),new(.389880f,.145717f,.909264f),new(-.001201f,-.987320f,.158741f)),
        (new(1.742388f,-.138482f,-2.056637f),new(-.965471f,-.057008f,.254198f),new(.083702f,-.991908f,.095457f)),
        (new(3.656731f,-.164710f,-1.345809f),new(-.971752f,-.005638f,.235936f),new(.029683f,-.994696f,.098487f)),
        (new(3.901355f,-.259750f,-.810615f),new(-.740635f,.029271f,.671270f),new(.015718f,-.998022f,.060862f)),
        (new(4.742995f,-.055917f,.950037f),new(-.985296f,-.007985f,-.170667f),new(-.012071f,-.993158f,.116157f)),
        (new(4.346763f,.081682f,1.087622f),new(-.998990f,-.044917f,.001273f),new(.044793f,-.993168f,.107753f)),
        (new(3.264984f,.078975f,1.011720f),new(-.987297f,-.158332f,-.013260f),new(.156589f,-.983768f,.087635f)),
    };
    private static void Report(string message)=>global::Android.Util.Log.Info("GaussianSplatViewer",message);
    private static bool Supported(string path)=>Path.GetExtension(path).ToLowerInvariant() is ".splat" or ".ply" or ".glb";
    private static Loaded Read(string path,int max,GaussianSampling sampling) {
        if(Path.GetExtension(path).Equals(".glb",StringComparison.OrdinalIgnoreCase)) {
            var scene=GltfScene.Load(path,max);return new(path,scene.Model,scene,scene.CreatePlayer(.8f),scene.ColorSpace=="srgb_rec709_display");
        }
        var raw=GaussianModel.Load(path,max,sampling);
        var lo=raw.Splats[0].Center;var hi=lo;
        foreach(var g in raw.Splats){lo=System.Numerics.Vector3.Min(lo,g.Center);hi=System.Numerics.Vector3.Max(hi,g.Center);}
        var mid=lo*.5f+hi*.5f;var ext=hi-lo;
        float span=Math.Max(ext.X,Math.Max(ext.Y,ext.Z));
        // Match GaussianModel.Fit(.8f), including its degenerate-extent fallback.
        if(span<1e-7f)span=Math.Max(1e-7f,Math.Max(raw.Splats[0].AxisX.Length(),Math.Max(raw.Splats[0].AxisY.Length(),raw.Splats[0].AxisZ.Length()))*6);
        return new(path,raw.Fit(.8f),null,null,true,new Vec3(mid.X,mid.Y,mid.Z),span);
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
            string status="Starting";int clip=0;bool playing=true,placed=false;
            float radius=2.5f,cutoff=1f/255f,variance=0,maxSigma=0,minOpacity=0,splatScale=1,objectScale=1,pitch=0,yaw=0,roll=0,distance=1.4f;
            float fps=0;int frames=0;var clock=Stopwatch.StartNew();double last=0,animStart=0;
            var pose=new Pose(new Vec3(0,0,-1.4f),Quat.Identity);
            var panel=new Pose(new Vec3(.4f,0,-.8f),Quat.Identity);
            var modelsPanel=panel;var movePanel=panel;var rotationPanel=panel;var qualityPanel=panel;
            bool showModels=true,showMove=false,showRotation=false,showQuality=false;
            // Quest panel priority v1.
            bool panelPriority=true,showModel=true;
            GaussianSampling sampling=GaussianSampling.Uniform,loadedSampling=GaussianSampling.Uniform;
            Vec3 fitCenter=default;float fitSpan=0;int trainView=0;
            var grab=new ModelGrab();bool directGrab=true;
            // Scene mode v2: separate world transform; keep the normalized model.
            bool sceneMode=false;
            float sceneExtent=8f,sceneDistance=4f,sceneDown=1f,sceneStep=.5f;
            Pose savedObjectPose=pose;
            float savedPitch=0,savedYaw=0,savedRoll=0;
            Vec3 SceneForward() {
                var f=Input.Head.Forward;f=new Vec3(f.x,0,f.z);
                return f.Length>.001f?f/f.Length:new Vec3(0,0,-1);
            }
            void PlaceScene(float forward,float down) {
                grab.Reset();
                pose.position=Input.Head.position+SceneForward()*forward-new Vec3(0,down,0);
            }
            void SetSceneMode(bool enable) {
                if(enable==sceneMode)return;
                grab.Reset();
                if(enable) {
                    savedObjectPose=pose;savedPitch=pitch;savedYaw=yaw;savedRoll=roll;
                    sceneMode=true;pitch=yaw=roll=0;
                    pose.orientation=Quat.Identity;
                    PlaceScene(sceneDistance,sceneDown);
                } else {
                    sceneMode=false;pose=savedObjectPose;
                    pitch=savedPitch;yaw=savedYaw;roll=savedRoll;
                }
                Report(sceneMode?"Mode: Scene":"Mode: Object");
            }
            // Panels stay world-anchored and can be dragged individually.
            Pose PanelAt(float side,float height,float front) {
                var h=Input.Head;var f=SceneForward();var r=new Vec3(-f.z,0,f.x);
                var pos=h.position+f*front+r*side+new Vec3(0,height,0);
                return new Pose(pos,Quat.LookAt(pos,h.position));
            }
            void PlacePanels() {
                panel=PanelAt(.48f,.18f,.72f);
                modelsPanel=PanelAt(-.49f,.18f,.72f);
                movePanel=PanelAt(-.82f,-.10f,.40f);
                rotationPanel=PanelAt(.82f,-.10f,.40f);
                qualityPanel=PanelAt(.48f,-.27f,.72f);
            }
            bool HasTrainViews()=>active!=null&&Path.GetFileName(active).Equals("train.splat",StringComparison.OrdinalIgnoreCase)&&float.IsFinite(fitSpan)&&fitSpan>0;
            void ApplyTrainView() {
                if(!HasTrainViews())return;
                if(!sceneMode)SetSceneMode(true);
                grab.Reset();pitch=yaw=roll=0;
                var c=TrainViews[trainView];var h=Input.Head;
                // Map source camera (-Z forward, +Y up after basis conversion)
                // onto the real HMD. Transform the scene, not the tracked camera.
                var source=Quat.LookAt(new Vec3(0,0,0),c.F,c.U);
                pose.orientation=(h.orientation*source.Inverse).Normalized;
                pose.position=h.position-pose.orientation*((c.P-fitCenter)*(sceneExtent/fitSpan));
                Report($"Train reference camera {trainView}: span {fitSpan:F3}, extent {sceneExtent:F3}");
            }
            void Refresh() {
                files=Directory.EnumerateFiles(demoDir).Concat(Directory.EnumerateFiles(modelDir)).Where(Supported).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).ToArray();
                page=0;
            }
            void Place() {
                grab.Reset();
                var h=Input.Head;
                if(sceneMode) PlaceScene(sceneDistance,sceneDown);
                else pose=new Pose(h.position+h.Forward*distance,Quat.Identity);
                PlacePanels();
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
                grab.Reset();
                render?.CompleteSort();render=null;scene=null;player=null;active=null;
                // Existing SK asset wrappers use finalizers. Never release while a sort is pending.
                GC.Collect();GC.WaitForPendingFinalizers();
                int limit=cap;status="Loading "+Path.GetFileName(path);Report(status+" max="+limit);
                var sample=sampling;fitSpan=0;
                loading=Task.Run(()=>Read(path,limit,sample));loadedCap=limit;loadedSampling=sample;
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
                        render.SetPanelPriority(panelPriority);
                        if(player!=null) {
                            var (lo,hi)=player.Bounds();grab.SetBounds(lo,hi);
                        } else {
                            var lo=data.Model.Splats[0].Center;var hi=lo;
                            foreach(var g in data.Model.Splats) {lo=System.Numerics.Vector3.Min(lo,g.Center);hi=System.Numerics.Vector3.Max(hi,g.Center);}
                            grab.SetBounds(lo,hi);
                        }
                        active=data.Path;fitCenter=data.FitCenter;fitSpan=data.FitSpan;trainView=0;
                        clip=0;animStart=now;playing=true;Projection();
                        if(sceneMode&&HasTrainViews())ApplyTrainView();
                        status=$"{Path.GetFileName(active)} {data.Model.Splats.Length:N0}/{data.Model.SourceCount:N0}";Report(status);
                    }catch(Exception ex){status="Load failed: "+ex.GetType().Name;Report(ex.ToString());render=null;scene=null;player=null;}
                    finally{loading=null;}
                }
                if(render!=null) {
                    if(player!=null&&scene!=null&&scene.Clips.Length>0&&playing){player.Evaluate(clip,now-animStart);render.SetPose(player);}
                    // Keep the original small handle as an opt-out fallback.
                    if(showModel&&!sceneMode&&!directGrab){UI.HandleBegin("Model grab",ref pose,new Bounds(new Vec3(0,.48f,0),new Vec3(.18f,.07f,.07f)),true);UI.HandleEnd();}
                }
                var beforeTransform=(objectScale,pitch,yaw,roll);
                var old=(radius,cutoff,variance,maxSigma,minOpacity,splatScale);
                UI.WindowBegin("GaussianSplat",ref panel,new Vec2(.32f,0));
                UI.Label(status);UI.Label($"FPS {fps:F1} | N={(render?.Count??0):N0}");
                UI.Label($"Sort {(render?.LastSortMilliseconds??0):F2} ms | upload {(render?.LastUploadMilliseconds??0):F2} ms");
                if(UI.Button("Recenter panels"))PlacePanels();
                if(UI.Button(panelPriority?"Panels in front: ON":"Panels in front: OFF")) {
                    panelPriority=!panelPriority;render?.SetPanelPriority(panelPriority);
                }
                if(UI.Button(showModel?"Model visible: ON":"Model visible: OFF")) {showModel=!showModel;grab.Reset();}
                if(UI.Button(sceneMode?"Mode: Scene (switch)":"Mode: Object (switch)")){
                    SetSceneMode(!sceneMode);if(sceneMode&&HasTrainViews())ApplyTrainView();
                }
                UI.Label(sceneMode?"Scene: use Move panel":directGrab?$"Pinch model: {grab.Status}":"Grab: handle mode");
                if(UI.Button(showModels?"Models ON":"Models OFF")){showModels=!showModels;if(showModels)modelsPanel=PanelAt(-.49f,.18f,.72f);}
                UI.SameLine();if(UI.Button(showMove?"Move ON":"Move OFF")){showMove=!showMove;if(showMove)movePanel=PanelAt(-.82f,-.10f,.40f);}
                if(UI.Button(showRotation?"Rot ON":"Rot OFF")){showRotation=!showRotation;if(showRotation)rotationPanel=PanelAt(.82f,-.10f,.40f);}
                UI.SameLine();if(UI.Button(showQuality?"Quality ON":"Quality OFF")){showQuality=!showQuality;if(showQuality)qualityPanel=PanelAt(.48f,-.27f,.72f);}
                if(UI.Button("Exit"))SK.Quit();
                UI.WindowEnd();
                if(showModels){
                    UI.WindowBegin("Models",ref modelsPanel,new Vec2(.30f,0));
                    if(UI.Button("Refresh model list"))Refresh();
                    UI.Label($"Files: {files.Length}  page {page+1}/{Math.Max(1,(files.Length+3)/4)}");
                    if(UI.Button("Previous page"))page=Math.Max(0,page-1);
                    if(UI.Button("Next page"))page=Math.Min(Math.Max(0,(files.Length-1)/4),page+1);
                    for(int i=page*4;i<Math.Min(files.Length,page*4+4);i++){
                        string label=Path.GetFileName(files[i]);if(label.Length>30)label=label[..27]+"...";
                        if(UI.Button($"{i+1}: {label}")&&loading==null)StartLoad(files[i]);
                    }
                    if(UI.Button($"Load limit: {cap:N0} (cycle)"))cap=cap<50000?50000:cap<100000?100000:cap<300000?300000:25000;
                    if(UI.Button($"Sampling: {sampling}"))sampling=sampling==GaussianSampling.Uniform?GaussianSampling.Opacity:GaussianSampling.Uniform;
                    if(active!=null&&UI.Button($"Reload {cap:N0}"))StartLoad(active);
                    if(active!=null)UI.Label($"Loaded: {loadedCap:N0} / {loadedSampling}");
                    UI.WindowEnd();
                }
                if(showMove){
                UI.WindowBegin(sceneMode?"Scene navigation":"Object position",ref movePanel,new Vec2(.30f,0));
                if(sceneMode) {
                    UI.Label($"Scene span ~{sceneExtent:F1} m");
                    float oldExtent=sceneExtent;
                    if(UI.HSlider("Scene extent",ref sceneExtent,1f,Math.Max(40f,sceneExtent>40f?MathF.Ceiling(sceneExtent/10f)*10f:40f),.5f)) {
                        var eye=Input.Head.position;
                        pose.position=eye+(pose.position-eye)*(sceneExtent/oldExtent);
                    }
                    if(HasTrainViews()) {
                        UI.Label($"Train reference {trainView+1}/{TrainViews.Length}");
                        if(UI.Button("Apply reference"))ApplyTrainView();
                        if(UI.Button("Reference scale: 1 m/unit")){sceneExtent=Math.Clamp(fitSpan,1f,10000f);ApplyTrainView();}
                        if(UI.Button("Previous view")){trainView=(trainView+TrainViews.Length-1)%TrainViews.Length;ApplyTrainView();}
                        UI.SameLine();if(UI.Button("Next view")){trainView=(trainView+1)%TrainViews.Length;ApplyTrainView();}
                    }
                    var sh=Input.Head;var offset=pose.position-sh.position;
                    float actual=offset.Length;
                    float d=Math.Clamp(float.IsFinite(actual)?actual:sceneDistance,0f,40f);
                    UI.Label($"Center distance {actual:F2} m");
                    if(UI.HSlider("Scene center distance",ref d,0f,40f,.1f)) {
                        pose.position=sh.position+(actual>.0001f?offset/actual:SceneForward())*d;
                    }
                    if(UI.Button("Overview")) {
                        sceneExtent=8f;sceneDistance=6f;sceneDown=1f;
                        PlaceScene(sceneDistance,sceneDown);
                    }
                    UI.SameLine();
                    if(UI.Button("Walk in")) {
                        sceneExtent=8f;sceneDistance=.5f;sceneDown=1f;
                        PlaceScene(sceneDistance,sceneDown);
                    }
                    UI.Label($"Navigation step {sceneStep:F2} m");
                    UI.HSlider("Scene step",ref sceneStep,.1f,2f,.1f);
                    var f=SceneForward();var right=new Vec3(-f.z,0,f.x);
                    // Move the virtual world opposite the desired viewer movement.
                    if(UI.Button("Forward"))pose.position-=f*sceneStep;
                    UI.SameLine();if(UI.Button("Back"))pose.position+=f*sceneStep;
                    if(UI.Button("Left"))pose.position+=right*sceneStep;
                    UI.SameLine();if(UI.Button("Right"))pose.position-=right*sceneStep;
                    if(UI.Button("Up"))pose.position-=new Vec3(0,sceneStep,0);
                    UI.SameLine();if(UI.Button("Down"))pose.position+=new Vec3(0,sceneStep,0);

                } else {
                if(UI.Button(directGrab?"Direct grab: ON":"Direct grab: OFF")){directGrab=!directGrab;grab.Reset();}
                if(UI.Button("Bring model within reach")) {
                    grab.Reset();var h=Input.Head;
                    const float reachDistance=.6f;
                    float oldDistance=(pose.position-h.position).Length,oldScale=objectScale;
                    objectScale=GrabMath.ScaleForReach(objectScale,oldDistance,reachDistance);
                    pose.position=h.position+h.Forward*reachDistance;
                    Report($"Reach: distance {oldDistance:F2} -> {reachDistance:F2} m; scale {oldScale:F3} -> {objectScale:F3}");
                }
                UI.Label($"Model scale {objectScale:F2}");UI.HSlider("Object scale",ref objectScale,.2f,3f,.05f);
                // Live distance control: preserve the current head-to-model direction.
                var distanceHead=Input.Head;
                var distanceOffset=pose.position-distanceHead.position;
                float actualDistance=distanceOffset.Length;
                float sliderDistance=Math.Clamp(float.IsFinite(actualDistance)?actualDistance:distance,.6f,4f);
                UI.Label($"Distance {actualDistance:F2} m (live)");
                if(UI.HSlider("Distance",ref sliderDistance,.6f,4f,.05f)) {
                    grab.Reset();
                    var distanceDirection=float.IsFinite(actualDistance)&&actualDistance>.0001f
                        ? distanceOffset/actualDistance : distanceHead.Forward;
                    pose.position=distanceHead.position+distanceDirection*sliderDistance;
                    distance=sliderDistance;
                }
                }
                if(UI.Button("Reset position")) {
                    grab.Reset();
                    if(sceneMode){sceneExtent=8f;sceneDistance=4f;sceneDown=1f;sceneStep=.5f;PlaceScene(sceneDistance,sceneDown);}
                    else{objectScale=1;distance=1.4f;var h=Input.Head;pose.position=h.position+h.Forward*distance;}
                }
                UI.WindowEnd();
                }
                if(showRotation){
                UI.WindowBegin("Rotation",ref rotationPanel,new Vec2(.30f,0));
                UI.Label($"Pitch {pitch:F0}");UI.HSlider("Pitch",ref pitch,-180,180,5);
                UI.Label($"Yaw {yaw:F0}");UI.HSlider("Yaw",ref yaw,-180,180,5);
                UI.Label($"Roll {roll:F0}");UI.HSlider("Roll",ref roll,-180,180,5);
                if(UI.Button("Rotate 180 around Z"))roll=roll>=0?roll-180:roll+180;
                if(UI.Button("Reset rotation")) {grab.Reset();pitch=yaw=roll=0;pose.orientation=Quat.Identity;}
                if(scene!=null&&scene.Clips.Length>0){
                    if(UI.Button(playing?"Pause animation":"Play animation")){playing=!playing;if(playing)animStart=now;}
                    if(UI.Button($"Clip {clip+1}/{scene.Clips.Length} (next)")){clip=(clip+1)%scene.Clips.Length;animStart=now;playing=true;}
                }
                UI.WindowEnd();
                }
                if(showQuality){
                UI.WindowBegin("Quality",ref qualityPanel,new Vec2(.30f,0));
                UI.Label($"Radius {radius:F2} sigma");UI.HSlider("Radius",ref radius,1,3,.1f);
                UI.Label($"Pixel variance {variance:F2} (experimental)");UI.HSlider("Variance",ref variance,0,2,.05f);
                UI.Label($"Max sigma {maxSigma:F0} px (0=off)");UI.HSlider("Max sigma",ref maxSigma,0,256,4);
                UI.Label($"Minimum opacity {minOpacity:F2}");UI.HSlider("Opacity",ref minOpacity,0,.5f,.01f);
                UI.Label($"Splat scale {splatScale:F2}");UI.HSlider("Splat scale",ref splatScale,.25f,2,.05f);
                UI.Label($"Alpha cutoff {cutoff:F3}");UI.HSlider("Cutoff",ref cutoff,1f/255f,.1f,.002f);
                if(UI.Button("Quality: high")){radius=3;cutoff=1f/255f;variance=0;maxSigma=0;minOpacity=0;splatScale=1;}
                if(UI.Button("Quality: balanced")){radius=2.5f;cutoff=1f/255f;variance=0;maxSigma=0;minOpacity=0;splatScale=1;}
                if(UI.Button("Quality: fast")){radius=2;cutoff=1f/255f;variance=0;maxSigma=0;minOpacity=0;splatScale=1;}
                UI.WindowEnd();
                }
                // Let the UI claim pinches first; slider edits invalidate the gesture baseline.
                if(beforeTransform!=(objectScale,pitch,yaw,roll))grab.Reset();
                if(showModel&&!sceneMode&&directGrab&&render!=null&&!stopping())grab.Step(ref pose,ref objectScale,Quat.FromAngles(pitch,yaw,roll));
                if(old!=(radius,cutoff,variance,maxSigma,minOpacity,splatScale))Projection();
                // Object coordinates were fitted to .8 m; a Scene span of 8 m uses 10x.
                float drawScale=sceneMode?sceneExtent/.8f:objectScale;
                if(showModel)render?.Draw(Matrix.TRS(pose.position,pose.orientation*Quat.FromAngles(pitch,yaw,roll),drawScale));
                frames++;if(now-last>=2){fps=(float)(frames/(now-last));Report($"FPS {fps:F1} sort {(render?.LastSortMilliseconds??0):F2} ms upload {(render?.LastUploadMilliseconds??0):F2} ms N={render?.Count??0}");last=now;frames=0;}
            })) { }
        }finally{try{render?.CompleteSort();}finally{SK.Shutdown();}}
    }
}
