using GaussianSplat.Core;
using GaussianSplat.Core.Remote;
using GaussianSplat.StereoKit;
using StereoKit;
using System.Diagnostics;
using N=System.Numerics;

// Desktop Simulator or PC OpenXR. The Android Viewer APK does not host this sample yet.
if(args.Length==0) { Usage(); return 2; }
string mode=args[0];
int required=mode switch {"local" or "hub" or "resume"=>4,"text"=>7,"image"=>6,_=>-1};
if(required<0 || args.Length<required || args.Length>required+2) { Usage();return 2; }
string[] options=args.Skip(required).ToArray();
bool xr=options.Contains("--xr");
string[] budgetArgs=options.Where(a=>a!="--xr").ToArray();
if(options.Count(a=>a=="--xr")>1 || budgetArgs.Length>1 || (budgetArgs.Length==1 && !int.TryParse(budgetArgs[0],out _))) return 2;
int budget=budgetArgs.Length==0?50_000:int.Parse(budgetArgs[0]);
if(budget<1 || budget>FixedObjectLoader.MaxRenderRecords) return 2;
string circlePath=args[required-2],assetsPath=args[required-1];
Guid remoteId=Guid.Empty;
if(mode!="local" && (!Guid.TryParse(args[1],out remoteId)||remoteId==Guid.Empty)) { Usage();return 2; }
if(!SK.Initialize(new SKSettings {appName="Gaussian Summoning",assetsFolder=Path.GetFullPath(assetsPath),mode=xr?AppMode.XR:AppMode.Simulator}))return 1;
using var cancel=new CancellationTokenSource();
Task<(GltfScene scene,GltfPlayer player)>? work=null;
GaussianRenderer? circle=null,target=null;
try {
    var shader=Shader.FromFile("gaussian.hlsl.sks")??Shader.FromFile("gaussian.sks")??throw new InvalidOperationException("Run make build.");
    var cs=GltfScene.Load(circlePath,50_000);var cp=cs.CreatePlayer(1.55f);cp.Evaluate(cs.Clips.Length>0?0:-1,0);
    circle=new GaussianRenderer(cs.Model,shader,cs.ColorSpace=="srgb_rec709_display",scene:cs,player:cp){AsyncSort=false};
    string status="Loading Object..."; string jobLabel="";
    void Report(string s) { Volatile.Write(ref status,s); Console.WriteLine(s); }
    work=Task.Run(async ()=> {
        string path=args[1]; int? expected=null;
        if(mode!="local") {
            var profile=ServerProfile.FromHubEnvironment("Summoning",mode is "text" or "image" or "resume");
            if(profile.TransportWarning() is string warning)Console.Error.WriteLine(warning);
            string cache=Environment.GetEnvironmentVariable("GS_HUB_CACHE")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".cache","gaussiansplat-samples");
            using var remote=new RemoteClient(profile,cache);
            Report(await remote.TestConnectionAsync(cancel.Token));
            var objects=new HubObjects(remote);
            RemoteDownload file;
            if(mode=="hub") file=await objects.DownloadAsync(remoteId,cancel.Token);
            else {
                var jobs=objects.Jobs;
                Guid job=remoteId; string? format=null;
                if(mode=="text" || mode=="image") {
                    string model=mode=="text"?args[2]:"idol";
                    var choice=await jobs.ResolveAsync(remoteId,model,cancel.Token,Report);
                    if(!choice.Supported || !choice.Available || choice.Kind!="object") throw new InvalidDataException("Expected available Object generator.");
                    string name=HubGeneration.MakeName(args[mode=="text"?3:2],Environment.GetEnvironmentVariable("GS_HUB_APPEND_TIMESTAMP")!="0");
                    format=choice.Format;
                    if(mode=="text") {
                        Report(choice.Mock?"Submitting mock generation...":"Submitting text generation...");
                        job=await jobs.Submit(choice,name,args[4],cancel.Token);
                    } else {
                        string photo=args[3];
                        string media=Path.GetExtension(photo).ToLowerInvariant() switch {".png"=>"image/png",".jpg" or ".jpeg"=>"image/jpeg",_=>throw new ArgumentException("Choose JPEG or PNG.")};
                        byte[] image;
                        using(var stream=File.OpenRead(photo)) {
                            if(stream.Length<=0 || stream.Length>32*1024*1024)throw new InvalidDataException("Invalid image size.");
                            image=new byte[(int)stream.Length]; await stream.ReadExactlyAsync(image,cancel.Token);
                            if(stream.ReadByte()!=-1)throw new InvalidDataException("Image changed during reading.");
                        }
                        Report(choice.Mock?"Submitting mock generation...":"Submitting image generation...");
                        job=await jobs.SubmitImage(choice,name,image,media,cancel.Token);
                    }
                }
                Volatile.Write(ref jobLabel,$"Job ID: {job:D}"); Console.WriteLine($"Job ID: {job:D}");
                file=await objects.WaitAsync(job,Report,cancel.Token,p=>Volatile.Write(ref status,$"Downloading {p.Received:N0}/{p.Total:N0}"),format);
            }
            path=file.Path;expected=file.Manifest.GaussianCount; Report("Verified Object; decoding...");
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
        var jobText=Volatile.Read(ref jobLabel); if(jobText.Length>0) UI.Label(jobText);
        if(target==null && UI.Button("Cancel local wait"))cancel.Cancel();
        if(complete && !rising && player!=null && target!=null && UI.Button("Replay")) {
            player.Evaluate(player.Scene.Clips.Length>0?0:-1,0);target.SetPose(player);
            var b=player.Bounds();minY=b.Min.Y;maxY=b.Max.Y;grab.Reset();
            start=clock.Elapsed.TotalSeconds;rising=true;complete=false;circle.SetAppearance(GaussianAppearance.Normal);status="Summoning...";
        }
        UI.WindowEnd();
    })) {}
    return cancel.IsCancellationRequested?130:0;
} catch(OperationCanceledException){return 130;}
catch(Exception e){Console.Error.WriteLine("Summoning failed: "+HubGeneration.DescribeFailure(e)+" Check model, shader and Hub settings.");return 1;}
finally {
    cancel.Cancel();try{work?.GetAwaiter().GetResult();}catch{}
    try{target?.CompleteSort();circle?.CompleteSort();}finally{SK.Shutdown();}
}

static void Usage() {
    Console.Error.WriteLine("Summoning local MODEL CIRCLE.glb ASSETS [BUDGET] [--xr]\n"+
        "Summoning hub OBJECT_UUID CIRCLE.glb ASSETS [BUDGET] [--xr]\n"+
        "Summoning text SERVICE_UUID MODEL NAME PROMPT CIRCLE.glb ASSETS [BUDGET] [--xr]\n"+
        "Summoning image SERVICE_UUID NAME PHOTO.jpg CIRCLE.glb ASSETS [BUDGET] [--xr]\n"+
        "Summoning resume JOB_UUID CIRCLE.glb ASSETS [BUDGET] [--xr]");
}
