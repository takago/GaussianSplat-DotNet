using GaussianAIWorld;
using GaussianSplat.Core.Remote;
using StereoKit;
using N=System.Numerics;

const string usage="AIWorld [ROBOT.glb CIRCLE.glb ASSETS] [--xr] [--hub] [--no-effects] [--service=UUID] [--model=auto|idol|gaussianart-static|gaussianart-animated] [--summon=CONTENT_UUID]";
if(args.Contains("--help")){Console.WriteLine(usage);return 0;}
StartupAssets assets;
try{assets=StartupAssets.Resolve(args,AppContext.BaseDirectory,Directory.GetCurrentDirectory());}
catch(Exception e) when(e is ArgumentException or IOException){Console.Error.WriteLine(e.Message);Console.Error.WriteLine(usage);return 2;}
var settingsPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".config","gaussian-ai-world","settings.json");
WorldSettings preferences; string loadStatus="";
try{preferences=WorldSettings.Load(settingsPath);}catch(Exception e){preferences=new WorldSettings();loadStatus="Settings load: "+e.GetType().Name;}
var hubSettings=preferences.Hub;
bool hub=args.Contains("--hub")||!string.IsNullOrWhiteSpace(hubSettings.Url);
bool canGenerate=hub&&!string.IsNullOrEmpty(hubSettings.ApiKey);
var summonArg=args.FirstOrDefault(x=>x.StartsWith("--summon="));
Guid initialContent=summonArg==null?Guid.Empty:Guid.Parse(summonArg[9..]);
if(initialContent!=Guid.Empty&&!hub){Console.Error.WriteLine("--summon requires --hub.");return 2;}
var serviceArg=args.FirstOrDefault(x=>x.StartsWith("--service="));
Guid service=serviceArg==null?(Guid.TryParse(hubSettings.Service,out var savedService)?savedService:Guid.Empty):Guid.Parse(serviceArg[10..]);
string model=args.FirstOrDefault(x=>x.StartsWith("--model="))?[8..]??(serviceArg!=null?"idol":hubSettings.Generator);
hubSettings.Generator=model;hubSettings.Service=service==Guid.Empty?"":service.ToString();
if(!SK.Initialize(new SKSettings{appName="Gaussian AI World",assetsFolder=assets.Shaders,mode=args.Contains("--xr")?AppMode.XR:AppMode.Simulator}))return 1;
using var cancel=new CancellationTokenSource();RemoteClient? remote=null;WorldBackend? backend=null;WorldDialogue? dialogue=null;
var tasks=new List<Task>();
#if AIWORLD_VOICE
VoiceWorldSession? voiceSession=null;
Task? voiceStopping=null;
#endif
try{
    // Create the font on the StereoKit frame thread, once, not once per label/frame.
    var preferredFont=Environment.GetEnvironmentVariable("GS_AI_WORLD_FONT");
    TextStyle? japaneseStyle=null;
    try{
        var fontPaths=JapaneseFontPaths.Candidates(preferredFont,AppContext.BaseDirectory,assets.Shaders,
            Directory.GetCurrentDirectory(),JapaneseFontPaths.SystemPaths);
        foreach(var path in fontPaths){
            var font=Font.FromFile(path);
            if(font==null)continue;
            japaneseStyle=TextStyle.FromFont(font,.012f,new Color(1,1,1,1));
            Console.WriteLine("AI World UI font: "+path);
            break;
        }
    }catch(Exception e){Console.Error.WriteLine("AI World font: "+e.GetType().Name);}
    if(!japaneseStyle.HasValue)Console.Error.WriteLine("Japanese UI font not loaded. Install fonts-ipafont-gothic or set GS_AI_WORLD_FONT.");
    var registry=new WorldRegistry(4);
    string hubProgress="";
    IWorldContent content=new LocalWorldContent(assets.Robot);
    var cache=Environment.GetEnvironmentVariable("GS_HUB_CACHE")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".cache","gaussiansplat-samples");
    if(hub){try{var profile=hubSettings.Profile();remote=new RemoteClient(profile,cache);content=new HubWorldContent(remote,service,model,x=>{Volatile.Write(ref hubProgress,x);Console.WriteLine(x);});}catch(Exception e){remote?.Dispose();remote=null;hub=false;canGenerate=false;loadStatus="Hub settings: "+e.GetType().Name;}}

    var shader=Shader.FromFile("gaussian.hlsl.sks")??Shader.FromFile("gaussian.sks")??throw new InvalidOperationException("Run make build.");
    backend=new WorldBackend(registry,shader,assets.Circle,50000,!hub,!args.Contains("--no-effects"));
    var world=new WorldOperations(registry,content,backend);
    var tools=new WorldTools(world,canGenerate,Console.WriteLine);
    var settings=preferences.Llm;
    var voiceSettings=preferences.Voice; bool showVoice=false; string voiceStatus="";var transcript=new DialogueTranscript();int historyIndex=-1;int historyPage=0;
    bool showSettings=false,showHubSettings=false;Pose chatPanel=default;string connectionStatus=loadStatus,hubConnectionStatus=loadStatus;Task<string>? probing=null,hubProbe=null;

    string status="Ready",query="",prompt="A red dragon",chat="",answer="",chatStatus=""; Task<string>? chatting=null; CancellationTokenSource? chatCancel=null;
    try{if(!string.IsNullOrWhiteSpace(settings.Url))dialogue=settings.Connect(tools);}catch(Exception e){chatStatus=e.GetType().Name;}ContentObject[] results=Array.Empty<ContentObject>();
    Guid selected=Guid.Empty;Pose panel=default;bool placed=false;N.Vector3 heading=N.Vector3.UnitZ;float ground=0;
    void Run(Func<Task> action){try{tasks.Add(action());}catch(Exception e){status=e.Message;}}
    UserFrame Capture(){var h=Input.Head;var f=h.Forward;var v=new N.Vector3(f.x,0,-f.z);if(v.LengthSquared()>1e-6f)heading=N.Vector3.Normalize(v);var origin=new N.Vector3(h.position.x,ground,-h.position.z);return new UserFrame(origin,heading);}
    N.Vector3 Spawn(){int i=world.ListObjects().Length;return Capture().Resolve(new N.Vector3((i%2==0?-.55f:.55f),.7f,1.8f+i/2*.8f));}
    async Task<string> TestDraft(){using var probe=settings.Connect(tools);return await probe.TestConnectionAsync(cancel.Token);}
    void SaveSettings(){if(!string.IsNullOrWhiteSpace(hubSettings.Url))_=hubSettings.Profile();preferences.Save(settingsPath);}
    while(SK.Step(()=>{
        var info=SK.System;if(info.displayWidth<=0||info.displayHeight<=0)return;
        if(!placed){var h=Input.Head;ground=h.position.y-1.6f;panel=new Pose(h.position+h.Forward*.65f,h.orientation);chatPanel=new Pose(h.position+h.Forward*.65f+h.orientation*new Vec3(-.43f,0,0),h.orientation);placed=true;if(initialContent!=Guid.Empty&&hub)Run(()=>world.SummonAsync(initialContent,"Recovered Object",Spawn(),1,cancel.Token));}
        backend.Step(info.displayWidth,info.displayHeight);
        foreach(var task in tasks.ToArray())if(task.IsCompleted){if(task.IsFaulted){var error=task.Exception!.InnerException!;status=error is WorldStageException?error.Message:error.GetType().Name;Console.WriteLine(status);}else if(task.IsCanceled)status="Cancelled";else status="Operation completed";tasks.Remove(task);}
        if(japaneseStyle.HasValue)UI.PushTextStyle(japaneseStyle.Value);
        try{
        UI.WindowBegin("AI World Dialogue",ref chatPanel,new Vec2(.40f,0));
        if(japaneseStyle.HasValue)UI.Label("日本語表示：こんにちは，召喚．");
        if(chatting!=null&&chatting.IsCompleted){answer=chatting.IsCanceled?"Cancelled; inspect world state.":chatting.IsFaulted?chatting.Exception!.GetBaseException().Message:chatting.Result;transcript.Add("AI",answer);historyIndex=transcript.Count-1;historyPage=0;chatting=null;chatCancel?.Dispose();chatCancel=null;}
        bool voiceActive=false;
#if AIWORLD_VOICE
        voiceActive=voiceSession!=null||(voiceStopping!=null&&!voiceStopping.IsCompleted);
        if(voiceSession!=null){
            try{voiceSession.Tick(Capture(),Input.Head.position);
                if(voiceSession.Connection.IsFaulted||voiceSession.Connection.IsCanceled||voiceSession.Disconnected){voiceStatus=voiceSession.Connection.Exception?.GetBaseException().GetType().Name??voiceSession.Status;voiceStopping=voiceSession.Stop();tasks.Add(voiceStopping);voiceSession=null;}
            }catch(Exception e){voiceStatus=e.GetType().Name;voiceStopping=voiceSession?.Stop();if(voiceStopping!=null)tasks.Add(voiceStopping);voiceSession=null;}
        }
#endif
        if(dialogue!=null&&!voiceActive){UI.Label("LLM dialogue");UI.Input("chat",ref chat,new Vec2(.35f,0));
            if(chatting==null){if(UI.Button("Send")&&!string.IsNullOrWhiteSpace(chat)){chatCancel=CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);var input=chat;transcript.Add("You",input);historyIndex=transcript.Count-1;historyPage=0;chat="";chatting=dialogue.SendAsync(input,Capture(),x=>Volatile.Write(ref chatStatus,x),id=>Console.WriteLine("Job ID: "+id),chatCancel.Token);tasks.Add(chatting);}}
            else if(UI.Button("Cancel dialogue"))chatCancel?.Cancel();
            UI.Label(Volatile.Read(ref chatStatus));
        }else UI.Label(voiceActive?"Text dialogue paused during voice session.":"LLM disabled. Open settings. "+chatStatus);
        if(UI.Button("Voice settings"))showVoice=!showVoice;
        if(showVoice&&!voiceActive){
            UI.Label("Realtime WSS URL");var previousVoiceUrl=voiceSettings.Url;UI.Input("voice-url",ref voiceSettings.Url,new Vec2(.35f,0));if(previousVoiceUrl!=voiceSettings.Url)voiceSettings.ApiKey="";
            UI.Label("Realtime model");UI.Input("voice-model",ref voiceSettings.Model,new Vec2(.35f,0));
            UI.Label("Realtime API key");UI.Input("voice-key",ref voiceSettings.ApiKey,new Vec2(.35f,0),TextContext.Password);
            UI.Label("Voice (optional)");UI.Input("voice-name",ref voiceSettings.Voice,new Vec2(.35f,0));
            UI.Label("Transcription language");UI.Input("voice-lang",ref voiceSettings.Language,new Vec2(.35f,0));
            UI.Label("Transcription model");UI.Input("voice-stt",ref voiceSettings.TranscriptionModel,new Vec2(.35f,0));
            if(UI.Button("Verify voice TLS: "+(voiceSettings.VerifyTls?"ON":"OFF (unsafe)")))voiceSettings.VerifyTls=!voiceSettings.VerifyTls;
            if(UI.Button("Gateway extensions: "+(voiceSettings.GatewayExtensions?"ON":"OFF")))voiceSettings.GatewayExtensions=!voiceSettings.GatewayExtensions;
            if(UI.Button("Save voice settings + key")){try{SaveSettings();voiceStatus="Saved privately";}catch(Exception e){voiceStatus=e.GetType().Name;}}
        }
#if AIWORLD_VOICE
        if(!voiceActive&&chatting==null&&UI.Button("Start voice (microphone ON)")){
            try{voiceSession=new VoiceWorldSession(voiceSettings,tools,Capture());voiceStatus="Connecting";voiceActive=true;}catch(Exception e){voiceStatus=e.GetType().Name;}
        }
        if(voiceSession!=null){
            UI.Label("Voice: "+voiceSession.Status);
            if(UI.Button(voiceSession.Muted?"Unmute microphone":"Mute microphone"))voiceSession.Muted=!voiceSession.Muted;
            if(UI.Button("Interrupt voice"))voiceSession.Interrupt();
            if(!voiceSession.GenerationAvailable&&voiceSession.Idle&&UI.Button("Allow next generation"))voiceSession.Arm();
            UI.Label("Generation grant: "+(voiceSession.GenerationAvailable?"one available":"used"));
            string Tail(string value)=>value.Length>240?value.Substring(value.Length-240):value;
            UI.Text("Voice You: "+Tail(voiceSession.UserText),TextAlign.TopLeft);UI.Text("Voice AI: "+Tail(voiceSession.AssistantText),TextAlign.TopLeft);
            if(UI.Button("Stop voice")){voiceStopping=voiceSession.Stop();tasks.Add(voiceStopping);voiceSession=null;voiceStatus="Stopped; check Hub jobs if interrupted.";}
        }
#else
        if(showVoice)UI.Label("Voice adapter not built. See README for AIWorldVoice=true.");
#endif
        UI.Label(voiceStatus);
        if(transcript.Count>0){
            if(UI.Button("Older")){historyIndex=Math.Max(0,historyIndex-1);historyPage=0;}UI.SameLine();if(UI.Button("Newer")){historyIndex=Math.Min(transcript.Count-1,historyIndex+1);historyPage=0;}
            var line=transcript.At(historyIndex);int pages=Math.Max(1,(line.Length+239)/240);historyPage=Math.Min(historyPage,pages-1);
            UI.Label($"Message {historyIndex+1}/{transcript.Count}, page {historyPage+1}/{pages}");
            UI.Text(line.Substring(historyPage*240,Math.Min(240,line.Length-historyPage*240)),TextAlign.TopLeft);
            if(UI.Button("Prev page"))historyPage=Math.Max(0,historyPage-1);UI.SameLine();if(UI.Button("Next page"))historyPage=Math.Min(pages-1,historyPage+1);
        }
        if(UI.Button("LLM settings"))showSettings=!showSettings;
        if(probing!=null&&probing.IsCompleted){connectionStatus=probing.IsFaulted?"Connection test: "+probing.Exception!.GetBaseException().GetType().Name:probing.IsCanceled?"Test cancelled":probing.Result;probing=null;}
        if(showSettings){
            UI.Label("Base URL");var oldUrl=settings.Url;UI.Input("llm-url",ref settings.Url,new Vec2(.35f,0));if(oldUrl!=settings.Url)settings.Key="";UI.Label("Model");UI.Input("llm-model",ref settings.Model,new Vec2(.35f,0));
            UI.Label("API key (saved locally on Save)");UI.Input("llm-key",ref settings.Key,new Vec2(.35f,0),TextContext.Password);
            UI.Label("Reasoning effort");UI.Input("llm-effort",ref settings.Effort,new Vec2(.35f,0));
            if(UI.Button("Verify LLM TLS: "+(settings.VerifyTls?"ON":"OFF (unsafe)")))settings.VerifyTls=!settings.VerifyTls;
            if(chatting==null&&probing==null&&!voiceActive){
                if(UI.Button("Apply LLM (new conversation)")){try{var next=settings.Connect(tools);dialogue?.Dispose();dialogue=next;transcript.Clear();historyIndex=-1;chatStatus="Ready";connectionStatus="Applied";}catch(Exception e){connectionStatus=e.GetType().Name;}}
                if(UI.Button("Save settings + key")){try{SaveSettings();connectionStatus="Saved locally (includes API key)";}catch(Exception e){connectionStatus=e.GetType().Name;}}
                if(UI.Button("Test draft LLM")){probing=TestDraft();tasks.Add(probing);}
            }
            UI.Label(connectionStatus);
        }
        UI.WindowEnd();
        UI.WindowBegin("AI World Objects",ref panel,new Vec2(.40f,0));UI.Label(status);
        if(UI.Button("Hub settings"))showHubSettings=!showHubSettings;
        if(hubProbe!=null&&hubProbe.IsCompleted){hubConnectionStatus=hubProbe.IsFaulted?"Hub test: "+hubProbe.Exception!.GetBaseException().GetType().Name:hubProbe.IsCanceled?"Test cancelled":hubProbe.Result;hubProbe=null;}
        if(showHubSettings){
            UI.Label("Hub URL (without /v1)");var previous=hubSettings.Url;UI.Input("hub-url",ref hubSettings.Url,new Vec2(.35f,0));if(previous!=hubSettings.Url){hubSettings.ApiKey="";hubSettings.Service="";}
            UI.Label("Hub API key");UI.Input("hub-key",ref hubSettings.ApiKey,new Vec2(.35f,0),TextContext.Password);
            if(UI.Button("Verify Hub TLS: "+(hubSettings.VerifyTls?"ON":"OFF (unsafe)")))hubSettings.VerifyTls=!hubSettings.VerifyTls;
            if(UI.Button("Loopback HTTP: "+(hubSettings.AllowLoopbackHttp?"ON":"OFF")))hubSettings.AllowLoopbackHttp=!hubSettings.AllowLoopbackHttp;
            UI.Label("Generator (auto recommended)");UI.Input("hub-model",ref hubSettings.Generator,new Vec2(.35f,0));
            UI.Label("Service UUID (optional)");UI.Input("hub-service",ref hubSettings.Service,new Vec2(.35f,0));
            if(hubProbe==null&&UI.Button("Test draft Hub")){hubProbe=hubSettings.TestAsync(cache,cancel.Token);tasks.Add(hubProbe);}
            if(UI.Button("Save all settings (restart Hub)")){try{SaveSettings();hubConnectionStatus="Saved. Restart to apply Hub settings.";}catch(Exception e){hubConnectionStatus=e.GetType().Name;}}
            UI.Label(hubConnectionStatus);
        }
        if(hub){UI.Label(Volatile.Read(ref hubProgress));if(UI.Button("Test Hub"))Run(async()=>{var message=await remote!.TestConnectionAsync(cancel.Token);Volatile.Write(ref hubProgress,message);});}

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
        }finally{if(japaneseStyle.HasValue)UI.PopTextStyle();}
    })){}
    return 0;
}finally{cancel.Cancel();
#if AIWORLD_VOICE
    if(voiceSession!=null){try{tasks.Add(voiceSession.Stop());}catch{}}
#endif
    backend?.Stop();try{Task.WhenAll(tasks).GetAwaiter().GetResult();}catch{}dialogue?.Dispose();remote?.Dispose();SK.Shutdown();}
