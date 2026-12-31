using GaussianSplat.Core;
using GaussianSplat.Core.Remote;
using GaussianSplat.StereoKit;
using StereoKit;
using System.Diagnostics;
using N=System.Numerics;

// Desktop Simulator or PC OpenXR. The Android Viewer APK does not host this sample yet.
if(args.Length<4 || args.Length>6 || args[0] is not ("local" or "hub")) {
    Console.Error.WriteLine("Summoning local MODEL|hub UUID CIRCLE.glb ASSETS [BUDGET] [--xr]");return 2;
}
bool xr=args.Skip(4).Contains("--xr");
string[] budgetArgs=args.Skip(4).Where(a=>a!="--xr").ToArray();
if(budgetArgs.Length>1 || (budgetArgs.Length==1 && !int.TryParse(budgetArgs[0],out _))) return 2;
int budget=budgetArgs.Length==0?50_000:int.Parse(budgetArgs[0]);
if(budget<1 || budget>FixedObjectLoader.MaxRenderRecords) return 2;
if(!SK.Initialize(new SKSettings {appName="Gaussian Summoning",assetsFolder=Path.GetFullPath(args[3]),mode=xr?AppMode.XR:AppMode.Simulator}))return 1;
using var cancel=new CancellationTokenSource();
Task<(GltfScene scene,GltfPlayer player)>? work=null;
GaussianRenderer? circle=null,target=null;
try {
    var shader=Shader.FromFile("gaussian.hlsl.sks")??Shader.FromFile("gaussian.sks")??throw new InvalidOperationException("Run make build.");
    var cs=GltfScene.Load(args[2],50_000);var cp=cs.CreatePlayer(1.55f);cp.Evaluate(cs.Clips.Length>0?0:-1,0);
    circle=new GaussianRenderer(cs.Model,shader,cs.ColorSpace=="srgb_rec709_display",scene:cs,player:cp){AsyncSort=false};
    string status="Loading Object...";
    work=Task.Run(async ()=> {
        string path=args[1]; int? expected=null;
        if(args[0]=="hub") {
            var profile=ServerProfile.FromHubEnvironment("Summoning");
            if(profile.TransportWarning() is string warning)Console.Error.WriteLine(warning);
            string cache=Environment.GetEnvironmentVariable("GS_HUB_CACHE")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".cache","gaussiansplat-samples");
            using var remote=new RemoteClient(profile,cache);
            var info=await remote.TestConnectionAsync(cancel.Token); Volatile.Write(ref status,info);
            var manifest=await remote.DetailAsync("object",Guid.Parse(args[1]),cancel.Token);
            var file=await remote.DownloadAsync(manifest,ct:cancel.Token);path=file.Path;expected=file.Manifest.GaussianCount;
        }
        bool glb=ViewerRenderPolicy.IsGlb(path);
        var scene=glb?GltfScene.Load(path,budget):FixedObjectLoader.ToScene(FixedObjectLoader.Load(path,budget,token:cancel.Token));
        if(expected.HasValue && scene.Model.SourceCount!=expected.Value)throw new InvalidDataException("Decoded model count differs from manifest.");
        var player=scene.CreatePlayer(glb?1f:0);player.Evaluate(scene.Clips.Length>0?0:-1,0);
        cancel.Token.ThrowIfCancellationRequested();return(scene,player);
    },cancel.Token);
    var clock=Stopwatch.StartNew(); double start=0, animationStart=0; bool placed=false,rising=false,complete=false;
    Pose panel=default,pose=default; Vec3 anchor=default;float scale=1,minY=0,maxY=0;
    var grab=new ModelGrab();GltfPlayer? player=null; int w=0,h=0;
    while(SK.Step(()=> {
        var info=SK.System;if(info.displayWidth<=0||info.displayHeight<=0)return;
        if(!placed){var head=Input.Head;anchor=head.position+head.Forward*1.6f+new Vec3(0,-.5f,0);panel=new Pose(head.position+head.Forward*.65f,head.orientation);placed=true;}
        if(target==null && work.IsCompleted) {
            var prepared=work.GetAwaiter().GetResult();player=prepared.player;
            target=new GaussianRenderer(prepared.scene.Model,shader,prepared.scene.ColorSpace=="srgb_rec709_display",scene:prepared.scene,player:player){AsyncSort=false};
            target.SetProjection(info.displayWidth,info.displayHeight);
            var bounds=player.Bounds();minY=bounds.Min.Y;maxY=bounds.Max.Y;grab.SetBounds(bounds.Min,bounds.Max);
            start=clock.Elapsed.TotalSeconds;rising=true;status=$"Summoning {target.Count:N0}/{prepared.scene.Model.SourceCount:N0}";
        }
        if(w!=info.displayWidth||h!=info.displayHeight){w=info.displayWidth;h=info.displayHeight;circle.SetProjection(w,h);target?.SetProjection(w,h);}
        // The target may have arrived after display dimensions were initialized.
        if(rising && target!=null && player!=null) {
            var f=GaussianSummoning.Evaluate(clock.Elapsed.TotalSeconds-start,minY,maxY);
            pose=new Pose(anchor+new Vec3(0,f.OffsetY,0),Quat.Identity);scale=1;
            target.SetAppearance(f.Clip?new GaussianAppearance(1,new N.Vector4(0,1,0,-anchor.y)):GaussianAppearance.Normal);
            target.Draw(Matrix.TRS(pose.position,pose.orientation,scale));
            circle.SetAppearance(new GaussianAppearance(f.CircleOpacity));
            if(f.Complete){rising=false;complete=true;animationStart=clock.Elapsed.TotalSeconds;status="Ready: grab or replay";}
        } else if(complete && target!=null && player!=null) {
            if(player.Scene.Clips.Length>0){player.Evaluate(0,clock.Elapsed.TotalSeconds-animationStart);target.SetPose(player);}
            grab.Step(ref pose,ref scale,Quat.Identity);target.Draw(Matrix.TRS(pose.position,pose.orientation,scale));
        }
        if(!complete || rising) {
            if(cs.Clips.Length>0){cp.Evaluate(0,clock.Elapsed.TotalSeconds);circle.SetPose(cp);}
            circle.Draw(Matrix.TRS(anchor,Quat.Identity,1));
        }
        UI.WindowBegin("Summoning",ref panel,new Vec2(.32f,0));UI.Label(Volatile.Read(ref status));
        if(target==null && UI.Button("Cancel load"))cancel.Cancel();
        if(complete && !rising && player!=null && target!=null && UI.Button("Replay")) {
            player.Evaluate(player.Scene.Clips.Length>0?0:-1,0);target.SetPose(player);
            var b=player.Bounds();minY=b.Min.Y;maxY=b.Max.Y;grab.Reset();
            start=clock.Elapsed.TotalSeconds;rising=true;complete=false;circle.SetAppearance(GaussianAppearance.Normal);status="Summoning...";
        }
        UI.WindowEnd();
    })) {}
    return cancel.IsCancellationRequested?130:0;
} catch(OperationCanceledException){return 130;}
catch(Exception e){Console.Error.WriteLine("Summoning failed: "+e.GetType().Name+". Check model, shader and Hub settings.");return 1;}
finally {
    cancel.Cancel();try{work?.GetAwaiter().GetResult();}catch{}
    try{target?.CompleteSort();circle?.CompleteSort();}finally{SK.Shutdown();}
}
