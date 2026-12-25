using GaussianSplat.Core;
using GaussianSplat.StereoKit;
using StereoKit;
using System.Diagnostics;

namespace GaussianSplat.Quest;

internal static class QuestViewer
{
    private static void Report(string message)=>global::Android.Util.Log.Info("GaussianSplatViewer",message);
    public static void Run(string assetDir,string demoDir,string modelDir,string? requested,int max,Func<bool> stopping,bool trainPreview=false,float previewRadius=3f,bool previewPanel=false) {
        if(stopping())return;
        if(trainPreview) {
            if((max!=25000&&max!=50000)||requested!=$"{max}-screen-area.splat")throw new ArgumentException("Train preview requires the matching 25000 or 50000 screen-area model.");
            if(!float.IsFinite(previewRadius)||previewRadius<1||previewRadius>3)throw new ArgumentOutOfRangeException(nameof(previewRadius));
            var path=Path.Combine(modelDir,requested!);
            if(!File.Exists(path)||!File.Exists(Path.ChangeExtension(path,".cameras.json")))throw new FileNotFoundException("Train preview requires both SPLAT and camera sidecar: "+path);
        }
        if(!SK.Initialize(new SKSettings { appName="GaussianSplat Viewer",assetsFolder=assetDir,mode=AppMode.XR,
            origin=OriginMode.Local,noFlatscreenFallback=true,renderMultisample=1,renderScaling=1f }))
            throw new InvalidOperationException("OpenXR initialization failed");
        GaussianRenderer? render=null;
        Task<Loaded>? loading=null;
        try {
            var shader=Shader.FromFile("gaussian.hlsl.sks")??throw new InvalidOperationException("Gaussian shader not found");
            Renderer.EnableSky=false;Renderer.ClearColor=trainPreview?new Color(0,0,0,1):new Color(.12f,.14f,.17f,1);
            string[] files=Array.Empty<string>();int page=0,cap=max,loadedCap=0;
            string? active=null;GltfScene? scene=null;GltfPlayer? player=null;
            string status="Starting";int clip=0;bool playing=true,placed=false;
            float radius=trainPreview?previewRadius:2.5f,cutoff=1f/255f,variance=0,maxSigma=0,minOpacity=0,splatScale=1,objectScale=1,pitch=0,yaw=0,roll=0,distance=1.4f;
            var guard=trainPreview?new ProjectionGuard(OversizeMode.Reject,.2f):new ProjectionGuard();
            float fps=0;int frames=0;var clock=Stopwatch.StartNew();double last=0,animStart=0;
            var pose=new Pose(new Vec3(0,0,-1.4f),Quat.Identity);
            var panel=new Pose(new Vec3(.4f,0,-.8f),Quat.Identity);
            var modelsPanel=panel;var movePanel=panel;var rotationPanel=panel;var qualityPanel=panel;var projectionPanel=panel;
            bool showModels=!trainPreview,showMove=false,showRotation=false,showQuality=false,showProjection=false;
            // Quest panel priority v1.
            bool panelPriority=!trainPreview||previewPanel,showModel=true;
            GaussianSampling sampling=GaussianSampling.Uniform,loadedSampling=GaussianSampling.Uniform;
            Vec3 fitCenter=default;float fitSpan=0;int trainView=0; (Vec3 P,Vec3 F,Vec3 U)[] referenceViews=Array.Empty<(Vec3,Vec3,Vec3)>();
            var grab=new ModelGrab();bool directGrab=true;
            // Scene mode v2: separate world transform; keep the normalized model.
            bool sceneMode=trainPreview;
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
                projectionPanel=PanelAt(-.48f,-.27f,.72f);
            }
            bool HasReferenceViews()=>active!=null&&referenceViews.Length>0&&float.IsFinite(fitSpan)&&fitSpan>0;
            void ApplyReferenceView() {
                if(!HasReferenceViews())return;
                if(!sceneMode)SetSceneMode(true);
                grab.Reset();pitch=yaw=roll=0;
                var c=referenceViews[trainView];var h=Input.Head;
                // Map source camera (-Z forward, +Y up after basis conversion)
                // onto the real HMD. Transform the scene, not the tracked camera.
                var source=Quat.LookAt(new Vec3(0,0,0),c.F,c.U);
                pose.orientation=(h.orientation*source.Inverse).Normalized;
                pose.position=h.position-pose.orientation*((c.P-fitCenter)*(sceneExtent/fitSpan));
                Report($"Reference camera {trainView}: span {fitSpan:F3}, extent {sceneExtent:F3}");
            }
            void Refresh() {
                files=Directory.EnumerateFiles(demoDir).Concat(Directory.EnumerateFiles(modelDir)).Where(QuestModelLoader.Supported).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).ToArray();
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
                render.ApplyQuality(new(radius,cutoff,false,w>0&&h>0?variance:0,w>0&&h>0?maxSigma:0,minOpacity,splatScale,w>0&&h>0?guard:default),Math.Max(w,1),Math.Max(h,1));
            }
            void StartLoad(string path) {
                if(loading!=null)return;
                grab.Reset();
                render?.CompleteSort();render=null;scene=null;player=null;active=null;
                // Existing SK asset wrappers use finalizers. Never release while a sort is pending.
                GC.Collect();GC.WaitForPendingFinalizers();
                int limit=cap;status="Loading "+Path.GetFileName(path);Report(status+" max="+limit);
                var sample=sampling;fitSpan=0;
                loading=Task.Run(()=>QuestModelLoader.Read(path,limit,sample));loadedCap=limit;loadedSampling=sample;
            }
            Refresh();
            string first=files.FirstOrDefault(p=>requested!=null&&Path.GetFileName(p)==requested)??Path.Combine(demoDir,"torus-face-on.glb");
            if(trainPreview&&Path.GetFileName(first)!=requested)throw new InvalidOperationException("Requested preview model not found.");
            if(trainPreview)Report($"Train preview: {requested}, max={max}, radius={radius:F2}, reject fraction=.2, view=0, 1 m/source unit, panels={previewPanel}");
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
                        active=data.Path;fitCenter=data.FitCenter;fitSpan=data.FitSpan;trainView=0;referenceViews=data.Views??Array.Empty<(Vec3,Vec3,Vec3)>();
                        clip=0;animStart=now;playing=true;Projection();
                        if(trainPreview) {
                            if(!HasReferenceViews())throw new InvalidDataException("Train preview needs valid reference camera and model extent.");
                            if(data.Model.Splats.Length!=max)throw new InvalidDataException($"Expected {max} selected Gaussians, got {data.Model.Splats.Length}.");
                            // Fit coordinates are (source-center)*.8/span. Undo fit scale
                            // in Draw and align source camera zero to the tracked head.
                            sceneExtent=fitSpan;
                            ApplyReferenceView();
                            var info=SK.System;
                            Report($"Train preview ready: N={data.Model.Splats.Length}, eye={info.displayWidth}x{info.displayHeight}, sigma={guard.ResolveSigma(maxSigma,Math.Max(1,info.displayWidth),Math.Max(1,info.displayHeight)):F1}px, head={Input.Head.position}, model pose={pose.position}");
                        } else if(sceneMode&&HasReferenceViews())ApplyReferenceView();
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
                var old=(radius,cutoff,variance,maxSigma,minOpacity,splatScale,guard);
                // Hide normal UI for a clean preview; show a small diagnostic panel on request or failure.
                if(trainPreview) {
                    if(previewPanel||render==null) {
                        UI.WindowBegin("Train preview",ref panel,new Vec2(.28f,0));
                        UI.Label(status);UI.Label($"FPS {fps:F1} | N={(render?.Count??0):N0}");
                        UI.Label($"Radius {radius:F1} | Reject 20%");
                        if(render!=null&&UI.Button("Reference 0")){trainView=0;sceneExtent=fitSpan;ApplyReferenceView();}
                        if(render!=null&&UI.Button("Radius 3 / 2.5 / 2"))radius=radius>2.75f?2.5f:radius>2.25f?2f:3f;
                        if(UI.Button("Exit"))SK.Quit();
                        UI.WindowEnd();
                    }
                } else {
                UI.WindowBegin("GaussianSplat",ref panel,new Vec2(.32f,0));
                UI.Label(status);UI.Label($"FPS {fps:F1} | N={(render?.Count??0):N0}");
                UI.Label($"Sort {(render?.LastSortMilliseconds??0):F2} ms | upload {(render?.LastUploadMilliseconds??0):F2} ms");
                if(UI.Button("Recenter panels"))PlacePanels();
                if(UI.Button(panelPriority?"Panels in front: ON":"Panels in front: OFF")) {
                    panelPriority=!panelPriority;render?.SetPanelPriority(panelPriority);
                }
                if(UI.Button(showModel?"Model visible: ON":"Model visible: OFF")) {showModel=!showModel;grab.Reset();}
                if(UI.Button(sceneMode?"Mode: Scene (switch)":"Mode: Object (switch)")){
                    SetSceneMode(!sceneMode);if(sceneMode&&HasReferenceViews())ApplyReferenceView();
                }
                UI.Label(sceneMode?"Scene: use Move panel":directGrab?$"Pinch model: {grab.Status}":"Grab: handle mode");
                if(UI.Button(showModels?"Models ON":"Models OFF")){showModels=!showModels;if(showModels)modelsPanel=PanelAt(-.49f,.18f,.72f);}
                UI.SameLine();if(UI.Button(showMove?"Move ON":"Move OFF")){showMove=!showMove;if(showMove)movePanel=PanelAt(-.82f,-.10f,.40f);}
                if(UI.Button(showRotation?"Rot ON":"Rot OFF")){showRotation=!showRotation;if(showRotation)rotationPanel=PanelAt(.82f,-.10f,.40f);}
                UI.SameLine();if(UI.Button(showQuality?"Quality ON":"Quality OFF")){showQuality=!showQuality;if(showQuality)qualityPanel=PanelAt(.48f,-.27f,.72f);}
                if(UI.Button(showProjection?"Projection ON":"Projection OFF")){showProjection=!showProjection;if(showProjection)projectionPanel=PanelAt(-.48f,-.27f,.72f);}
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
                    if(UI.Button($"Sampling: {sampling}"))sampling=sampling switch { GaussianSampling.Uniform=>GaussianSampling.Opacity, GaussianSampling.Opacity=>GaussianSampling.Prefix, GaussianSampling.Prefix=>GaussianSampling.Importance, _=>GaussianSampling.Uniform };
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
                    if(HasReferenceViews()) {
                        UI.Label($"Camera reference {trainView+1}/{referenceViews.Length}");
                        if(UI.Button("Apply reference"))ApplyReferenceView();
                        if(UI.Button("Reference scale: 1 m/unit")){sceneExtent=Math.Clamp(fitSpan,1f,10000f);ApplyReferenceView();}
                        if(UI.Button("Previous view")){trainView=(trainView+referenceViews.Length-1)%referenceViews.Length;ApplyReferenceView();}
                        UI.SameLine();if(UI.Button("Next view")){trainView=(trainView+1)%referenceViews.Length;ApplyReferenceView();}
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
                UI.Label($"Minimum opacity {minOpacity:F2}");UI.HSlider("Opacity",ref minOpacity,0,.5f,.01f);
                UI.Label($"Splat scale {splatScale:F2}");UI.HSlider("Splat scale",ref splatScale,.25f,2,.05f);
                UI.Label($"Alpha cutoff {cutoff:F3}");UI.HSlider("Cutoff",ref cutoff,1f/255f,.1f,.002f);
                if(UI.Button("Quality: high")){radius=3;cutoff=1f/255f;variance=0;maxSigma=0;minOpacity=0;splatScale=1;guard=default;}
                if(UI.Button("Quality: balanced")){radius=2.5f;cutoff=1f/255f;variance=0;maxSigma=0;minOpacity=0;splatScale=1;guard=default;}
                if(UI.Button("Quality: fast")){radius=2;cutoff=1f/255f;variance=0;maxSigma=0;minOpacity=0;splatScale=1;guard=default;}
                UI.WindowEnd();
                }
                if(showProjection){
                    UI.WindowBegin("Projection (experimental)",ref projectionPanel,new Vec2(.32f,0));
                    var info=SK.System;
                    float resolved=info.displayWidth>0&&info.displayHeight>0?guard.ResolveSigma(maxSigma,info.displayWidth,info.displayHeight):0;
                    UI.Label($"Sigma limit {resolved:F0} px (0=off)");
                    if(UI.Button("Scene: reject 20%")){radius=2.5f;cutoff=1f/255f;variance=0;minOpacity=0;splatScale=1;maxSigma=0;guard=new(OversizeMode.Reject,.2f);}
                    if(UI.Button("Scene: clamp 20%")){radius=2.5f;cutoff=1f/255f;variance=0;minOpacity=0;splatScale=1;maxSigma=0;guard=new(OversizeMode.Clamp,.2f);}
                    if(UI.Button("Legacy projection")){maxSigma=0;guard=default;}
                    if(UI.Button($"Oversize: {guard.Mode}"))guard=guard with {Mode=guard.Mode==OversizeMode.Reject?OversizeMode.Clamp:OversizeMode.Reject};
                    float fraction=guard.SigmaFraction;
                    UI.Label($"Relative sigma {fraction:P0} of short edge");
                    if(UI.HSlider("Relative sigma",ref fraction,0,.5f,.025f)){maxSigma=0;guard=guard with {SigmaFraction=fraction};}
                    UI.Label($"Fixed sigma {maxSigma:F0} px");
                    if(UI.HSlider("Fixed sigma",ref maxSigma,0,1024,8))guard=guard with {SigmaFraction=0};
                    if(UI.Button($"Center guard: {guard.CenterMargin:F1}"))guard=guard with {CenterMargin=guard.CenterMargin>0?0:1.2f};
                    if(UI.Button($"Eye guard: {guard.NearSigma:F1} sigma"))guard=guard with {NearSigma=guard.NearSigma>0?0:1f};
                    UI.WindowEnd();
                }
                } // normal interactive panels
                // Let the UI claim pinches first; slider edits invalidate the gesture baseline.
                if(beforeTransform!=(objectScale,pitch,yaw,roll))grab.Reset();
                if(showModel&&!sceneMode&&directGrab&&render!=null&&!stopping())grab.Step(ref pose,ref objectScale,Quat.FromAngles(pitch,yaw,roll));
                if(old!=(radius,cutoff,variance,maxSigma,minOpacity,splatScale,guard)) {
                    Projection();Report($"Quality radius={radius:F2} maxSigma={maxSigma:F0} guard={guard}");
                }
                // Object coordinates were fitted to .8 m; a Scene span of 8 m uses 10x.
                float drawScale=sceneMode?sceneExtent/.8f:objectScale;
                if(showModel)render?.Draw(Matrix.TRS(pose.position,pose.orientation*Quat.FromAngles(pitch,yaw,roll),drawScale));
                frames++;if(now-last>=2){fps=(float)(frames/(now-last));Report($"FPS {fps:F1} sort {(render?.LastSortMilliseconds??0):F2} ms upload {(render?.LastUploadMilliseconds??0):F2} ms N={render?.Count??0}");last=now;frames=0;}
            })) { }
        }finally{try{render?.CompleteSort();}finally{SK.Shutdown();}}
    }
}
