using GaussianAIWorld;
using GaussianSplat.Core.Remote;
using StereoKit;
using N=System.Numerics;

if(args.Length<3){Console.Error.WriteLine("AIWorld ROBOT.glb CIRCLE.glb ASSETS [--xr] [--hub] [--service=UUID] [--model=auto|idol|gaussianart-static|gaussianart-animated] [--summon=CONTENT_UUID]");return 2;}
bool hub=args.Contains("--hub");
bool canGenerate=hub&&!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GS_API_KEY"));
var summonArg=args.FirstOrDefault(x=>x.StartsWith("--summon="));
Guid initialContent=summonArg==null?Guid.Empty:Guid.Parse(summonArg[9..]);
if(initialContent!=Guid.Empty&&!hub){Console.Error.WriteLine("--summon requires --hub.");return 2;}
var serviceArg=args.FirstOrDefault(x=>x.StartsWith("--service="));
Guid service=serviceArg==null?Guid.Empty:Guid.Parse(serviceArg[10..]);
string model=args.FirstOrDefault(x=>x.StartsWith("--model="))?[8..]??(service==Guid.Empty?"auto":"idol");
if(!SK.Initialize(new SKSettings{appName="Gaussian AI World",assetsFolder=Path.GetFullPath(args[2]),mode=args.Contains("--xr")?AppMode.XR:AppMode.Simulator}))return 1;
using var cancel=new CancellationTokenSource();RemoteClient? remote=null;WorldBackend? backend=null;WorldDialogue? dialogue=null;
var tasks=new List<Task>();
try{
    var registry=new WorldRegistry(4);
    IWorldContent content=new LocalWorldContent(Path.GetFullPath(args[0]));
    if(hub){remote=new RemoteClient(ServerProfile.FromHubEnvironment("AI World",service!=Guid.Empty),Environment.GetEnvironmentVariable("GS_HUB_CACHE")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".cache","gaussiansplat-samples"));content=new HubWorldContent(remote,service,model,Console.WriteLine);}
    var shader=Shader.FromFile("gaussian.hlsl.sks")??Shader.FromFile("gaussian.sks")??throw new InvalidOperationException("Run make build.");
    backend=new WorldBackend(registry,shader,args[1],50000,!hub);
    var world=new WorldOperations(registry,content,backend);
    string status="Ready",query="",prompt="A red dragon",chat="",answer="",chatStatus=""; Task<string>? chatting=null; CancellationTokenSource? chatCancel=null;
    try{dialogue=WorldDialogue.FromEnvironment(new WorldTools(world,canGenerate,Console.WriteLine));}catch(Exception e){chatStatus=e.Message;}ContentObject[] results=Array.Empty<ContentObject>();
    Guid selected=Guid.Empty;Pose panel=default;bool placed=false;N.Vector3 heading=N.Vector3.UnitZ;float ground=0;
    void Run(Func<Task> action){try{tasks.Add(action());}catch(Exception e){status=e.Message;}}
    UserFrame Capture(){var h=Input.Head;var f=h.Forward;var v=new N.Vector3(f.x,0,-f.z);if(v.LengthSquared()>1e-6f)heading=N.Vector3.Normalize(v);var origin=new N.Vector3(h.position.x,ground,-h.position.z);return new UserFrame(origin,heading);}
    N.Vector3 Spawn(){int i=world.ListObjects().Length;return Capture().Resolve(new N.Vector3((i%2==0?-.55f:.55f),.7f,1.8f+i/2*.8f));}
    while(SK.Step(()=>{
        var info=SK.System;if(info.displayWidth<=0||info.displayHeight<=0)return;
        if(!placed){var h=Input.Head;ground=h.position.y-1.6f;panel=new Pose(h.position+h.Forward*.65f,h.orientation);placed=true;if(initialContent!=Guid.Empty)Run(()=>world.SummonAsync(initialContent,"Recovered Object",Spawn(),1,cancel.Token));}
        backend.Step(info.displayWidth,info.displayHeight);
        foreach(var task in tasks.ToArray())if(task.IsCompleted){if(task.IsFaulted){var error=task.Exception!.InnerException!;status=error is WorldStageException?error.Message:error.GetType().Name;Console.WriteLine(status);}else if(task.IsCanceled)status="Cancelled";else status="Operation completed";tasks.Remove(task);}
        UI.WindowBegin("Gaussian AI World dev5",ref panel,new Vec2(.40f,0));UI.Label(status);
        if(chatting!=null&&chatting.IsCompleted){answer=chatting.IsCanceled?"Cancelled; inspect world state.":chatting.IsFaulted?chatting.Exception!.GetBaseException().Message:chatting.Result;chatting=null;chatCancel?.Dispose();chatCancel=null;}
        if(dialogue!=null){UI.Label("LLM dialogue");UI.Input("chat",ref chat,new Vec2(.35f,0));
            if(chatting==null){if(UI.Button("Send")&&!string.IsNullOrWhiteSpace(chat)){chatCancel=CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);var input=chat;chat="";chatting=dialogue.SendAsync(input,Capture(),x=>Volatile.Write(ref chatStatus,x),id=>Console.WriteLine("Job ID: "+id),chatCancel.Token);tasks.Add(chatting);}}
            else if(UI.Button("Cancel dialogue"))chatCancel?.Cancel();
            UI.Label(Volatile.Read(ref chatStatus));UI.Label(answer.Length>800?answer.Substring(0,800):answer);
        }else UI.Label("LLM disabled. Set GS_LLM_URL / GS_LLM_MODEL. "+chatStatus);
        if(!hub){if(UI.Button("Summon local robot"))Run(()=>world.SummonAsync(LocalWorldContent.RobotId,"Robot",Spawn(),1,cancel.Token));}
        else{
            // Empty query lists first page.
            UI.Input("Hub search",ref query,new Vec2(.35f,0));
            if(UI.Button("Search Hub Objects"))Run(async()=>{Volatile.Write(ref results,await world.SearchAsync(query,0,cancel.Token));});
            foreach(var item in Volatile.Read(ref results).Take(8))if(UI.Button(item.Name+"##"+item.Id))Run(()=>world.SummonAsync(item.Id,item.Name,Spawn(),1,cancel.Token));
            if(canGenerate){UI.Label("Manual generator: "+(model=="auto"?"idol":model));UI.Input("Generation prompt",ref prompt,new Vec2(.35f,0));}
            if(canGenerate&&UI.Button("Generate Object"))Run(()=>world.GenerateAndSummonAsync("Object",prompt,Spawn(),id=>Console.WriteLine("Job ID: "+id),1,cancel.Token));
        }
        foreach(var item in world.ListObjects())if(UI.Button(item.Name+" "+item.InstanceId.ToString("N")[..8]+" "+item.State))selected=item.InstanceId;
        var current=world.ListObjects().FirstOrDefault(x=>x.InstanceId==selected);
        if(current!=null){
            if(UI.Button("Left"))world.Move(selected,current.Position-new N.Vector3(.2f,0,0));UI.SameLine();if(UI.Button("Right"))world.Move(selected,current.Position+new N.Vector3(.2f,0,0));
            if(UI.Button("Up"))world.Move(selected,current.Position+new N.Vector3(0,.2f,0));UI.SameLine();if(UI.Button("Down"))world.Move(selected,current.Position-new N.Vector3(0,.2f,0));
            if(UI.Button("Rotate"))world.Rotate(selected,new N.Vector3(0,(current.RotationDegrees.Y+30)%360,0));
            if(UI.Button("Smaller"))world.Scale(selected,Math.Max(.01f,current.Scale*.8f));UI.SameLine();if(UI.Button("Larger"))world.Scale(selected,Math.Min(100,current.Scale*1.25f));
            if(UI.Button("Remove"))Run(()=>world.RemoveAsync(selected));
        }
        UI.WindowEnd();
    })){}
    return 0;
}finally{cancel.Cancel();backend?.Stop();try{Task.WhenAll(tasks).GetAwaiter().GetResult();}catch{}dialogue?.Dispose();remote?.Dispose();SK.Shutdown();}
