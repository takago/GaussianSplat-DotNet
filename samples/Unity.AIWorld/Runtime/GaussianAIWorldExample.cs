using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GaussianAIWorld;
using GaussianSplat.Core;
using GaussianSplat.Core.Remote;
using GaussianSplat.Unity;
using UnityEngine;
using N=System.Numerics;

// Add to an empty GameObject in a desktop URP scene. No Viewer dependency.
public sealed class GaussianAIWorldExample : MonoBehaviour, IWorldBackend
{
    public Shader gaussianShader;
    [Tooltip("Prefer Hub at startup unless Local Only or a saved mode override is set.")]
    public bool useHub=true;
    [Tooltip("Offline robot test when no saved runtime mode override is set.")]
    public bool localOnly;
    [Tooltip("Optional Japanese font asset. If empty, try installed system fonts.")]
    public Font dialogueFont;
    [Tooltip("Maximum rendered Gaussians per newly loaded Object; desktop default 200k.")]
    [Range(1, 1048576)] public int objectGaussianBudget=200000;
    private const int CircleGaussianBudget=50000;
    private static readonly int[] BudgetPresets={50000,100000,200000,300000,500000};
    private int ObjectBudget=>Mathf.Clamp(objectGaussianBudget,1,1048576);
    public string generatorService="", generatorModel="auto";
    private const string Robot="GaussianSplatDotNet/robot-animated.glb", Circle="GaussianSplatDotNet/summoning-circle-flat.glb";
    private sealed class Entry { public GaussianSplatPlayer Target,Circle; public float Started,RestRadius; public bool LoadingCircle, Installed; }
    private readonly Dictionary<Guid,Entry> entries=new Dictionary<Guid,Entry>();
    private readonly List<Task> tasks=new List<Task>();
    private readonly List<Task> circleTasks=new List<Task>();
    private FrameQueue queue;
    private WorldRegistry registry;
    private WorldOperations world;
    private IWorldContent worldContent;
    private bool qualityReloading;
    private string qualityStatus="";
    private RemoteClient remote;
    private CancellationTokenSource cancel;
    private Guid selected,service;
    private string status="Ready",query="",prompt="A small red dragon",nameText="Dragon";
    private ContentObject[] results=Array.Empty<ContentObject>();
    private Vector2 scroll;
    private float ground;
    private N.Vector3 heading=N.Vector3.UnitZ;
    private bool active,hubMode,canGenerate,stopped;
    // Non-secret, Unity-specific preference. Do not change shared/StereoKit settings.
    private const string ModePreferenceKey="GaussianAIWorld.StartupMode";
    private const int InspectorMode=0, HubMode=1, LocalMode=2;
    private int startupMode;
    private string StartupModeLabel=>startupMode==HubMode?"Hub":startupMode==LocalMode?"Local only":"Inspector / saved Hub URL";
    private void SaveStartupMode(int mode){
        if(mode==InspectorMode)PlayerPrefs.DeleteKey(ModePreferenceKey);
        else PlayerPrefs.SetInt(ModePreferenceKey,mode);
        PlayerPrefs.Save();startupMode=mode;
    }
    private Font ownedFont;
    private GUIStyle wrappedLabel,chatInput,objectButton;
    private string modeStatus="Starting",circleStatus="";
    // Never expose arbitrary transport/provider exception text (may contain URLs or secrets).
    private static string SafeError(Exception error){
        if(error is WorldStageException stage)return stage.Stage+": "+stage.Diagnostic;
        if(error is InvalidOperationException&&error.Message.StartsWith("LLM HTTP ",StringComparison.Ordinal)&&int.TryParse(error.Message.Substring(9),out int code)&&code>=100&&code<=599)return "LLM HTTP "+code;
        if(error is InvalidOperationException&&error.Message=="World capacity reached.")return "World capacity reached (4 objects).";
        return error.GetType().Name;
    }
    private DialogueSettings llmSettings=new DialogueSettings(); private DialogueTranscript transcript=new DialogueTranscript();
    private WorldSettings preferences=new WorldSettings(); private HubSettings hubSettings=new HubSettings(); private bool showHubSettings; private Task<string> hubProbe; private string hubConnectionStatus=""; private WorldTools tools; private string settingsPath,connectionStatus="",hubProgress=""; private bool showSettings; private Task<string> probing; private Vector2 chatScroll;
    private WorldDialogue dialogue; private Task<string> chatting; private CancellationTokenSource chatCancel; private string chat="",answer="",chatStatus="";
    private void Start(){
        try{
            queue=new FrameQueue();registry=new WorldRegistry(4);cancel=new CancellationTokenSource();
            settingsPath=System.IO.Path.Combine(Application.persistentDataPath,"GaussianAIWorld","settings.json");
            try{preferences=WorldSettings.Load(settingsPath);}catch(Exception e){connectionStatus="Settings load: "+e.GetType().Name;}
            hubSettings=preferences.Hub;llmSettings=preferences.Llm;
            startupMode=PlayerPrefs.GetInt(ModePreferenceKey,InspectorMode);
            if(startupMode!=HubMode&&startupMode!=LocalMode)startupMode=InspectorMode;
            bool offline=startupMode==LocalMode||(startupMode==InspectorMode&&localOnly);
            IWorldContent content=new LocalWorldContent(Robot);
            hubMode=!offline&&(startupMode==HubMode||useHub||!string.IsNullOrWhiteSpace(hubSettings.Url));
            modeStatus=hubMode?"Hub mode (connection not yet tested)":offline?"Local robot mode (explicit offline selection)":"Local robot mode (no Hub configured)";
            if(hubMode){try{
                var profile=string.IsNullOrWhiteSpace(hubSettings.Url)?GaussianHubClient.ResolveProfile():hubSettings.Profile();
                if(string.IsNullOrWhiteSpace(hubSettings.Url)){hubSettings.Url=profile.Url;hubSettings.ApiKey=profile.ApiKey;hubSettings.VerifyTls=profile.VerifyTls;hubSettings.AllowLoopbackHttp=profile.AllowInsecureHttp;hubSettings.Generator=generatorModel;hubSettings.Service=generatorService;}
                Guid.TryParse(hubSettings.Service,out service);canGenerate=!string.IsNullOrEmpty(profile.ApiKey);
                remote=new RemoteClient(profile,System.IO.Path.Combine(Application.persistentDataPath,"server-cache"));
                content=new HubWorldContent(remote,service,hubSettings.Generator,x=>{Volatile.Write(ref hubProgress,x);System.Console.WriteLine(x);});
            }catch(Exception e){remote?.Dispose();remote=null;hubMode=false;canGenerate=false;hubConnectionStatus="Hub settings: "+e.GetType().Name;modeStatus="Hub configuration failed; local robot mode. Open Hub settings to correct and restart.";}}
            var cam=Camera.main;if(cam!=null)ground=cam.transform.position.y-1.6f;
            worldContent=content;world=new WorldOperations(registry,content,this);active=true;
            tools=new WorldTools(world,canGenerate,System.Console.WriteLine);
            try{if(!string.IsNullOrWhiteSpace(llmSettings.Url))dialogue=llmSettings.Connect(tools);}catch(Exception e){chatStatus=e.GetType().Name;}
        }catch(Exception e){status="Startup: "+SafeError(e);StopSession();}
    }
    private GaussianSplatPlayer NewPlayer(string label,int budget){
        var go=new GameObject(label);go.SetActive(false);
        var p=go.AddComponent<GaussianSplatPlayer>();p.gaussianShader=gaussianShader;p.loadOnEnable=false;p.playOnLoad=false;
        p.quality=GaussianObjectQuality.Custom;p.maxGaussians=budget;p.SetAppearance(new GaussianAppearance(0));go.SetActive(true);return p;
    }
    private Entry GetEntry(Guid id){if(!entries.TryGetValue(id,out var e)){e=new Entry();entries.Add(id,e);}return e;}
    private bool Live(Guid id)=>active&&registry.List().Any(x=>x.InstanceId==id);
    public Task InstallAsync(Guid id,PreparedObject content,CancellationToken ct)=>queue.Post(async()=>{
        ct.ThrowIfCancellationRequested();if(!Live(id))throw new OperationCanceledException();
        var e=GetEntry(id);var p=NewPlayer("Object "+id,ObjectBudget);e.Target=p;
        try{
            await p.LoadAsync(content.Path,ct,hubMode?(int?)content.GaussianCount:null);
            ct.ThrowIfCancellationRequested();if(!Live(id)||p==null)throw new OperationCanceledException();
            if(p.SourceCount>p.Count&&content.Path.EndsWith(".glb",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("GLB exceeds budget.");
            p.Pause();if(p.ClipCount>0)p.Seek(0);
            var bounds=p.LocalBounds;e.RestRadius=bounds.center.magnitude+bounds.extents.magnitude;
            e.Started=Time.unscaledTime;e.Installed=true;
        }catch{ReleasePlayer(p);e.Target=null;throw;}
    });
    public Task RemoveAsync(Guid id)=>queue.Post(()=>{Remove(id);return Task.CompletedTask;});
    private void ReleasePlayer(GaussianSplatPlayer p){if(p!=null){p.Unload();Destroy(p.gameObject);}}
    private void Remove(Guid id){if(!entries.TryGetValue(id,out var e))return;entries.Remove(id);ReleasePlayer(e.Target);ReleasePlayer(e.Circle);e.Target=null;e.Circle=null;}
    private async Task PrepareCircle(Guid id,Entry e){
        e.LoadingCircle=true;var p=NewPlayer("Circle "+id,CircleGaussianBudget);e.Circle=p;
        try{p.modelSize=1.55f;await p.LoadAsync(Circle,cancel.Token);if(!Live(id)||p==null||e.Circle!=p)throw new OperationCanceledException();p.Play();}
        catch(OperationCanceledException){ReleasePlayer(p);e.Circle=null;}
        catch(Exception e1){ReleasePlayer(p);e.Circle=null;circleStatus="Summoning effect: "+SafeError(e1);}
    }
    // Reload only a ready static Object, retaining its instance ID and transform.
    // Animated GLB keeps the existing full-model requirement and is not reloaded here.
    private bool CanReloadQuality(WorldObject item){
        if(qualityReloading||item==null||item.State!=ObjectState.Ready||!item.ContentId.HasValue||!entries.TryGetValue(item.InstanceId,out var e)||!e.Installed||Time.unscaledTime-e.Started<3.7f)return false;
        var p=e.Target;
        if(p==null||!p.IsLoaded||p.IsLoading||p.ClipCount!=0||string.IsNullOrEmpty(p.LoadedPath)||p.LoadedPath.EndsWith(".glb",StringComparison.OrdinalIgnoreCase))return false;
        return Mathf.Min(p.SourceCount,p.maxGaussians)!=Mathf.Min(p.SourceCount,ObjectBudget);
    }
    private async Task ReloadQuality(WorldObject item){
        if(!CanReloadQuality(item))return;
        var id=item.InstanceId;var e=entries[id];var p=e.Target;int previous=p.maxGaussians,budget=ObjectBudget;
        var token=cancel.Token;qualityReloading=true;qualityStatus="Verifying cached Object...";
        try{
            // Use the normal verified download/cache path (not generation or an unchecked file reload).
            var content=await worldContent.DownloadAsync(item.ContentId.Value,token);
            token.ThrowIfCancellationRequested();
            if(!Live(id)||p==null||!entries.TryGetValue(id,out var current)||current!=e||current.Target!=p)throw new OperationCanceledException();
            if(content.ContentId!=item.ContentId.Value||content.GaussianCount!=p.SourceCount||content.Path.EndsWith(".glb",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Content identity mismatch.");
            qualityStatus="Reloading Object quality...";
            p.maxGaussians=budget;
            // LoadAsync prepares the replacement before releasing the previous renderer.
            await p.LoadAsync(content.Path,token,content.GaussianCount);
            token.ThrowIfCancellationRequested();if(!Live(id)||p==null)throw new OperationCanceledException();
            qualityStatus=$"Quality applied: {p.Count:N0} / {p.SourceCount:N0}";
        }catch(OperationCanceledException){if(p!=null&&Live(id))p.maxGaussians=previous;qualityStatus="Quality change cancelled";}
        catch(Exception error){if(p!=null&&Live(id))p.maxGaussians=previous;qualityStatus="Quality change: "+SafeError(error);}
        finally{qualityReloading=false;}
    }
    private void Change(Action action){try{action();}catch(Exception e){status=SafeError(e);}}
    private void Run(Func<Task> action){try{tasks.Add(action());}catch(Exception e){status=SafeError(e);}}
    private void PollDialogue(){
        if(chatting!=null&&chatting.IsCompleted){
            answer=chatting.IsCanceled?"Cancelled; inspect world state.":chatting.IsFaulted?SafeError(chatting.Exception.GetBaseException()):chatting.Result;
            transcript.Add("AI",answer);chatScroll.y=float.MaxValue;chatting=null;chatCancel?.Dispose();chatCancel=null;
        }
        if(probing!=null&&probing.IsCompleted){connectionStatus=probing.IsFaulted?"Connection test: "+SafeError(probing.Exception.GetBaseException()):probing.IsCanceled?"Test cancelled":probing.Result;probing=null;}
        if(hubProbe!=null&&hubProbe.IsCompleted){hubConnectionStatus=hubProbe.IsFaulted?"Hub test: "+SafeError(hubProbe.Exception.GetBaseException()):hubProbe.IsCanceled?"Test cancelled":hubProbe.Result;hubProbe=null;}
    }
    private void Update(){
        if(!active)return;queue.Pump();
        foreach(var task in tasks.ToArray())if(task.IsCompleted){
            if(task!=chatting&&task!=probing&&task!=hubProbe)status=task.IsFaulted?SafeError(task.Exception.GetBaseException()):task.IsCanceled?"Cancelled":"Operation completed";
            tasks.Remove(task);
        }
        foreach(var task in circleTasks.ToArray())if(task.IsCompleted){if(task.IsFaulted)circleStatus="Summoning effect: "+SafeError(task.Exception.GetBaseException());circleTasks.Remove(task);}
        PollDialogue();
        var items=registry.List();foreach(var id in entries.Keys.ToArray())if(!items.Any(x=>x.InstanceId==id))Remove(id);
        foreach(var item in items){
            var e=GetEntry(item.InstanceId);var v=item.Position;var pos=new Vector3(v.X,v.Y,v.Z);var q=item.Orientation;var rot=new Quaternion(q.X,q.Y,q.Z,q.W);
            if(!e.LoadingCircle&&(!e.Installed||Time.unscaledTime-e.Started<3.7f))circleTasks.Add(PrepareCircle(item.InstanceId,e));
            if(!e.Installed||e.Target==null||!e.Target.IsLoaded){if(e.Circle!=null&&e.Circle.IsLoaded){e.Circle.transform.position=pos;e.Circle.SetAppearance(GaussianAppearance.Normal);}continue;}
            var p=e.Target;float radius=e.RestRadius*item.Scale;
            var t=Time.unscaledTime-e.Started;p.transform.rotation=rot;p.transform.localScale=Vector3.one*item.Scale;
            if(t<3.7f){var f=GaussianSummoning.Evaluate(t,-radius,radius);p.transform.position=pos+Vector3.up*(f.OffsetY-radius);p.SetAppearance(f.Clip?new GaussianAppearance(1,new N.Vector4(0,1,0,-pos.y+radius)):GaussianAppearance.Normal);
                if(e.Circle!=null&&e.Circle.IsLoaded){e.Circle.transform.position=pos-Vector3.up*radius;e.Circle.SetAppearance(new GaussianAppearance(f.CircleOpacity));}}
            else{p.transform.position=pos;p.SetAppearance(GaussianAppearance.Normal);if(!p.IsPlaying && p.ClipCount>0)p.Play();if(e.Circle!=null){ReleasePlayer(e.Circle);e.Circle=null;}}
        }
    }
    private UserFrame Capture(){var cam=Camera.main;if(cam==null)throw new InvalidOperationException("Main Camera required.");var p=cam.transform.position;var f=cam.transform.forward;var h=new N.Vector3(f.x,0,f.z);if(h.LengthSquared()>1e-6f)heading=N.Vector3.Normalize(h);return new UserFrame(new N.Vector3(p.x,ground,p.z),heading);}
    private N.Vector3 Spawn(){int i=registry.List().Length;return Capture().Resolve(new N.Vector3(i%2==0?-.55f:.55f,.7f,1.8f+i/2*.8f));}
    private async Task<string> TestDraft(){using(var probe=llmSettings.Connect(tools))return await probe.TestConnectionAsync(cancel.Token);}
    private void SaveSettings(){if(!string.IsNullOrWhiteSpace(hubSettings.Url))_=hubSettings.Profile();preferences.Save(settingsPath);}
    private void EnsureStyles(){
        if(wrappedLabel!=null)return;
        Font font=dialogueFont;
        if(font==null){
            try{
                var installed=Font.GetOSInstalledFontNames();
                var names=new[]{"Noto Sans CJK JP","Noto Sans JP","IPA Gothic","IPAGothic","Yu Gothic","Hiragino Sans"};
                var match=names.FirstOrDefault(n=>installed.Any(f=>string.Equals(f,n,StringComparison.OrdinalIgnoreCase)));
                if(match!=null)font=ownedFont=Font.CreateDynamicFontFromOSFont(match,16);
            }catch(Exception){ /* default skin remains available */ }
        }
        wrappedLabel=new GUIStyle(GUI.skin.label){wordWrap=true,richText=false};
        chatInput=new GUIStyle(GUI.skin.textField){richText=false};
        objectButton=new GUIStyle(GUI.skin.button){wordWrap=true,richText=false};
        if(font!=null){wrappedLabel.font=font;chatInput.font=font;objectButton.font=font;}
    }
    private void OnGUI(){
        EnsureStyles();
        GUILayout.BeginArea(new Rect(12,12,Mathf.Min(420,Mathf.Max(100,Screen.width-24)),Mathf.Max(100,Screen.height-24)),GUI.skin.box);scroll=GUILayout.BeginScrollView(scroll);GUILayout.Label("Gaussian AI World dev11-fix2");GUILayout.Label(modeStatus,wrappedLabel);GUILayout.Label(status,wrappedLabel);if(!string.IsNullOrEmpty(circleStatus))GUILayout.Label(circleStatus,wrappedLabel);
        if(stopped)GUILayout.Label("Session stopped. Restart Play mode to reconnect.",wrappedLabel);
        if(active){
            GUILayout.Label("Startup mode: "+StartupModeLabel,wrappedLabel);
            GUILayout.BeginHorizontal();
            if(GUILayout.Button("Use Hub next Play"))Change(()=>SaveStartupMode(HubMode));
            if(GUILayout.Button("Local only next Play"))Change(()=>SaveStartupMode(LocalMode));
            GUILayout.EndHorizontal();
            if(GUILayout.Button("Use Inspector mode next Play"))Change(()=>SaveStartupMode(InspectorMode));
            GUILayout.Label("Mode changes are saved. Restart Play to apply.",wrappedLabel);
            GUILayout.Label(hubMode?(canGenerate?"Generation tools: enabled":"Generation tools: disabled (Hub API key required)"):"Generation tools: disabled (Local mode)",wrappedLabel);
            GUILayout.Label($"Object Gaussian budget: {ObjectBudget:N0}");
            GUILayout.BeginHorizontal();foreach(int budget in BudgetPresets)if(GUILayout.Button((budget/1000)+"k"))objectGaussianBudget=budget;GUILayout.EndHorizontal();
            GUILayout.Label("Applies to new Objects; select a ready static Object to reload it.",wrappedLabel);
            if(!string.IsNullOrEmpty(qualityStatus))GUILayout.Label(qualityStatus,wrappedLabel);
            if(dialogue!=null){GUILayout.Label("LLM dialogue");chat=GUILayout.TextField(chat,4000,chatInput);
                if(chatting==null){if(GUILayout.Button("Send")&&!string.IsNullOrWhiteSpace(chat)){try{var frame=Capture();chatCancel=CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);transcript.Add("You",chat);chatScroll.y=float.MaxValue;chatting=dialogue.SendAsync(chat,frame,x=>Volatile.Write(ref chatStatus,x),id=>System.Console.WriteLine("Job ID: "+id),chatCancel.Token);tasks.Add(chatting);chat="";}catch(Exception e){chatStatus=SafeError(e);}}}
                else if(GUILayout.Button("Cancel dialogue"))chatCancel?.Cancel();
                GUILayout.Label(Volatile.Read(ref chatStatus),wrappedLabel);
            }else GUILayout.Label("LLM disabled. Open settings. "+chatStatus,wrappedLabel);
            chatScroll=GUILayout.BeginScrollView(chatScroll,GUILayout.Height(160));for(int i=0;i<transcript.Count;i++)GUILayout.Label(transcript.At(i),wrappedLabel);GUILayout.EndScrollView();
            if(GUILayout.Button("LLM settings"))showSettings=!showSettings;
            if(showSettings){GUILayout.Label("Base URL");var editedUrl=GUILayout.TextField(llmSettings.Url);if(editedUrl!=llmSettings.Url){llmSettings.Url=editedUrl;llmSettings.Key="";}
                GUILayout.Label("Model");llmSettings.Model=GUILayout.TextField(llmSettings.Model);GUILayout.Label("API key (saved locally on Save)");llmSettings.Key=GUILayout.PasswordField(llmSettings.Key,'*');GUILayout.Label("Reasoning effort");llmSettings.Effort=GUILayout.TextField(llmSettings.Effort);llmSettings.VerifyTls=GUILayout.Toggle(llmSettings.VerifyTls,"Verify LLM TLS (OFF is unsafe)");
                if(chatting==null&&probing==null){
                    if(GUILayout.Button("Apply LLM (new conversation)")){try{var next=llmSettings.Connect(tools);dialogue?.Dispose();dialogue=next;transcript.Clear();chatStatus="Ready";connectionStatus="Applied";}catch(Exception e){connectionStatus=e.GetType().Name;}}
                    if(GUILayout.Button("Save settings + key")){try{SaveSettings();connectionStatus="Saved locally (includes API key)";}catch(Exception e){connectionStatus=e.GetType().Name;}}
                    if(GUILayout.Button("Test draft LLM")){probing=TestDraft();tasks.Add(probing);}
                }GUILayout.Label(connectionStatus,wrappedLabel);
            }
            if(GUILayout.Button("Hub settings"))showHubSettings=!showHubSettings;
            if(showHubSettings){
                GUILayout.Label("Hub URL (without /v1)");var editedHub=GUILayout.TextField(hubSettings.Url);if(editedHub!=hubSettings.Url){hubSettings.Url=editedHub;hubSettings.ApiKey="";hubSettings.Service="";}
                GUILayout.Label("Hub API key");hubSettings.ApiKey=GUILayout.PasswordField(hubSettings.ApiKey,'*');
                hubSettings.VerifyTls=GUILayout.Toggle(hubSettings.VerifyTls,"Verify Hub TLS (OFF is unsafe)");hubSettings.AllowLoopbackHttp=GUILayout.Toggle(hubSettings.AllowLoopbackHttp,"Allow loopback HTTP");
                GUILayout.Label("Generator (auto recommended)");hubSettings.Generator=GUILayout.TextField(hubSettings.Generator);GUILayout.Label("Service UUID (optional)");hubSettings.Service=GUILayout.TextField(hubSettings.Service);
                if(hubProbe==null&&GUILayout.Button("Test draft Hub")){hubProbe=hubSettings.TestAsync(System.IO.Path.Combine(Application.persistentDataPath,"server-cache"),cancel.Token);tasks.Add(hubProbe);}
                if(GUILayout.Button("Save Hub settings and use Hub (restart Play)")){try{SaveSettings();SaveStartupMode(HubMode);hubConnectionStatus="Saved. Restart Play mode to use Hub.";}catch(Exception e){hubConnectionStatus=e.GetType().Name;}}
                GUILayout.Label(hubConnectionStatus,wrappedLabel);
            }
            if(hubMode){GUILayout.Label(Volatile.Read(ref hubProgress),wrappedLabel);if(GUILayout.Button("Test Hub"))Run(async()=>{var message=await remote.TestConnectionAsync(cancel.Token);Volatile.Write(ref hubProgress,message);});}
            if(!hubMode){if(GUILayout.Button("Summon local robot"))Run(()=>world.SummonAsync(LocalWorldContent.RobotId,"Robot",Spawn(),1,cancel.Token));}
            else{query=GUILayout.TextField(query,200,chatInput);if(GUILayout.Button("Search Hub Objects"))Run(async()=>{results=await world.SearchAsync(query,0,cancel.Token);});foreach(var item in results.Take(8))if(GUILayout.Button(item.Name,objectButton))Run(()=>world.SummonAsync(item.Id,item.Name,Spawn(),1,cancel.Token));
                if(canGenerate){nameText=GUILayout.TextField(nameText,160,chatInput);prompt=GUILayout.TextField(prompt,4000,chatInput);if(GUILayout.Button("Generate and summon"))Run(()=>world.GenerateAndSummonAsync(nameText,prompt,Spawn(),id=>System.Console.WriteLine("Job ID: "+id),1,cancel.Token));}}
            foreach(var item in registry.List()){
                string counts="";
                if(entries.TryGetValue(item.InstanceId,out var entry)&&entry.Target!=null&&entry.Target.IsLoaded)counts=$" ({entry.Target.Count:N0}/{entry.Target.SourceCount:N0})";
                if(GUILayout.Button(item.Name+" "+item.InstanceId.ToString("N").Substring(0,8)+" "+item.State+counts,objectButton))selected=item.InstanceId;
            }
            var current=registry.List().FirstOrDefault(x=>x.InstanceId==selected);
            if(current!=null){
                bool guiEnabled=GUI.enabled;GUI.enabled=guiEnabled&&CanReloadQuality(current);
                if(GUILayout.Button("Apply budget to selected Object"))Run(()=>ReloadQuality(current));
                GUI.enabled=guiEnabled;
                GUILayout.BeginHorizontal();if(GUILayout.Button("Left"))Change(()=>world.Move(selected,current.Position-N.Vector3.Cross(N.Vector3.UnitY,Capture().Forward)*.2f));if(GUILayout.Button("Right"))Change(()=>world.Move(selected,current.Position+N.Vector3.Cross(N.Vector3.UnitY,Capture().Forward)*.2f));GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();if(GUILayout.Button("Up"))Change(()=>world.Move(selected,current.Position+new N.Vector3(0,.2f,0)));if(GUILayout.Button("Down"))Change(()=>world.Move(selected,current.Position-new N.Vector3(0,.2f,0)));GUILayout.EndHorizontal();
                if(GUILayout.Button("Rotate"))Change(()=>world.Rotate(selected,new N.Vector3(0,(current.RotationDegrees.Y+30)%360,0)));
                GUILayout.BeginHorizontal();if(GUILayout.Button("Smaller"))Change(()=>world.Scale(selected,Math.Max(.01f,current.Scale*.8f)));if(GUILayout.Button("Larger"))Change(()=>world.Scale(selected,Math.Min(100,current.Scale*1.25f)));GUILayout.EndHorizontal();
                if(GUILayout.Button("Remove"))Run(()=>world.RemoveAsync(selected));
            }
        }
        GUILayout.EndScrollView();GUILayout.EndArea();
    }
    private void OnDisable(){if(active)StopSession();}
    private void OnDestroy(){StopSession();if(ownedFont!=null)Destroy(ownedFont);}
    private void StopSession(){if(stopped)return;stopped=true;active=false;cancel?.Cancel();queue?.Stop();foreach(var id in entries.Keys.ToArray())Remove(id);
        // Never block Unity main thread: in-flight LoadAsync needs its synchronization context.
        var pending=Task.WhenAll(tasks.Concat(circleTasks).ToArray());var client=remote;var token=cancel;var llm=dialogue;var chatToken=chatCancel;
        _=pending.ContinueWith(t=>{_ = t.Exception;llm?.Dispose();chatToken?.Dispose();client?.Dispose();token?.Dispose();},TaskScheduler.Default);
    }
}
