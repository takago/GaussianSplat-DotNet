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
    public bool useHub;
    public string generatorService="", generatorModel="auto";
    private const string Robot="GaussianSplatDotNet/robot-animated.glb", Circle="GaussianSplatDotNet/magic-circle.glb";
    private sealed class Entry { public GaussianSplatPlayer Target,Circle; public float Started; public bool LoadingCircle, Installed; }
    private readonly Dictionary<Guid,Entry> entries=new Dictionary<Guid,Entry>();
    private readonly List<Task> tasks=new List<Task>();
    private FrameQueue queue;
    private WorldRegistry registry;
    private WorldOperations world;
    private RemoteClient remote;
    private CancellationTokenSource cancel;
    private Guid selected,service;
    private string status="Ready",query="",prompt="A small red dragon",nameText="Dragon";
    private ContentObject[] results=Array.Empty<ContentObject>();
    private Vector2 scroll;
    private float ground;
    private N.Vector3 heading=N.Vector3.UnitZ;
    private bool active,hubMode,canGenerate;
    private DialogueSettings llmSettings=new DialogueSettings(); private DialogueTranscript transcript=new DialogueTranscript();
    private WorldSettings preferences=new WorldSettings(); private HubSettings hubSettings=new HubSettings(); private bool showHubSettings; private Task<string> hubProbe; private string hubConnectionStatus=""; private WorldTools tools; private string settingsPath,connectionStatus="",hubProgress=""; private bool showSettings; private Task<string> probing; private Vector2 chatScroll;
    private WorldDialogue dialogue; private Task<string> chatting; private CancellationTokenSource chatCancel; private string chat="",answer="",chatStatus="";
    private void Start(){
        try{
            queue=new FrameQueue();registry=new WorldRegistry(4);cancel=new CancellationTokenSource();
            settingsPath=System.IO.Path.Combine(Application.persistentDataPath,"GaussianAIWorld","settings.json");
            try{preferences=WorldSettings.Load(settingsPath);}catch(Exception e){connectionStatus="Settings load: "+e.GetType().Name;}
            hubSettings=preferences.Hub;llmSettings=preferences.Llm;
            IWorldContent content=new LocalWorldContent(Robot);hubMode=useHub||!string.IsNullOrWhiteSpace(hubSettings.Url);
            if(hubMode){try{
                var profile=string.IsNullOrWhiteSpace(hubSettings.Url)?GaussianHubClient.ResolveProfile():hubSettings.Profile();
                if(string.IsNullOrWhiteSpace(hubSettings.Url)){hubSettings.Url=profile.Url;hubSettings.ApiKey=profile.ApiKey;hubSettings.VerifyTls=profile.VerifyTls;hubSettings.AllowLoopbackHttp=profile.AllowInsecureHttp;hubSettings.SignatureMode=profile.Signature.ToString().ToLowerInvariant();hubSettings.Generator=generatorModel;hubSettings.Service=generatorService;if(!string.IsNullOrEmpty(profile.PublicKeyPem))hubConnectionStatus="Existing Unity key is active; set its PEM path before saving.";}
                Guid.TryParse(hubSettings.Service,out service);canGenerate=!string.IsNullOrEmpty(profile.ApiKey);
                remote=new RemoteClient(profile,System.IO.Path.Combine(Application.persistentDataPath,"server-cache"));
                content=new HubWorldContent(remote,service,hubSettings.Generator,x=>{Volatile.Write(ref hubProgress,x);System.Console.WriteLine(x);});
            }catch(Exception e){remote?.Dispose();remote=null;hubMode=false;canGenerate=false;hubConnectionStatus="Hub settings: "+e.GetType().Name;}}
            var cam=Camera.main;if(cam!=null)ground=cam.transform.position.y-1.6f;
            world=new WorldOperations(registry,content,this);active=true;
            tools=new WorldTools(world,canGenerate,System.Console.WriteLine);
            try{if(!string.IsNullOrWhiteSpace(llmSettings.Url))dialogue=llmSettings.Connect(tools);}catch(Exception e){chatStatus=e.GetType().Name;}
        }catch(Exception e){status=e.Message;}
    }
    private GaussianSplatPlayer NewPlayer(string label){
        var go=new GameObject(label);go.SetActive(false);
        var p=go.AddComponent<GaussianSplatPlayer>();p.gaussianShader=gaussianShader;p.loadOnEnable=false;p.playOnLoad=false;
        p.quality=GaussianObjectQuality.Custom;p.maxGaussians=50000;p.SetAppearance(new GaussianAppearance(0));go.SetActive(true);return p;
    }
    private Entry GetEntry(Guid id){if(!entries.TryGetValue(id,out var e)){e=new Entry();entries.Add(id,e);}return e;}
    private bool Live(Guid id)=>active&&registry.List().Any(x=>x.InstanceId==id);
    public Task InstallAsync(Guid id,PreparedObject content,CancellationToken ct)=>queue.Post(async()=>{
        ct.ThrowIfCancellationRequested();if(!Live(id))throw new OperationCanceledException();
        var e=GetEntry(id);var p=NewPlayer("Object "+id);e.Target=p;
        try{
            await p.LoadAsync(content.Path,ct,hubMode?(int?)content.GaussianCount:null);
            ct.ThrowIfCancellationRequested();if(!Live(id)||p==null)throw new OperationCanceledException();
            if(p.SourceCount>p.Count&&content.Path.EndsWith(".glb",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("GLB exceeds budget.");
            p.Pause();if(p.ClipCount>0)p.Seek(0);e.Started=Time.unscaledTime;e.Installed=true;
        }catch{if(p!=null)Destroy(p.gameObject);e.Target=null;throw;}
    });
    public Task RemoveAsync(Guid id)=>queue.Post(()=>{Remove(id);return Task.CompletedTask;});
    private void Remove(Guid id){if(!entries.TryGetValue(id,out var e))return;entries.Remove(id);if(e.Target!=null)Destroy(e.Target.gameObject);if(e.Circle!=null)Destroy(e.Circle.gameObject);}
    private async Task PrepareCircle(Guid id,Entry e){
        e.LoadingCircle=true;var p=NewPlayer("Circle "+id);e.Circle=p;
        try{p.modelSize=1.55f;await p.LoadAsync(Circle,cancel.Token);if(!Live(id)||p==null)throw new OperationCanceledException();p.Play();}
        catch{if(p!=null)Destroy(p.gameObject);e.Circle=null;throw;}
    }
    private void Run(Func<Task> action){try{tasks.Add(action());}catch(Exception e){status=e.Message;}}
    private void Update(){
        if(!active)return;queue.Pump();
        foreach(var task in tasks.ToArray())if(task.IsCompleted){status=task.IsFaulted?task.Exception.GetBaseException().Message:task.IsCanceled?"Cancelled":"Operation completed";tasks.Remove(task);}
        var items=registry.List();foreach(var id in entries.Keys.ToArray())if(!items.Any(x=>x.InstanceId==id))Remove(id);
        foreach(var item in items){
            var e=GetEntry(item.InstanceId);var v=item.Position;var pos=new Vector3(v.X,v.Y,v.Z);var q=item.Orientation;var rot=new Quaternion(q.X,q.Y,q.Z,q.W);
            if(!e.LoadingCircle)Run(()=>PrepareCircle(item.InstanceId,e));
            if(!e.Installed||e.Target==null||!e.Target.IsLoaded){if(e.Circle!=null&&e.Circle.IsLoaded){e.Circle.transform.position=pos;e.Circle.SetAppearance(GaussianAppearance.Normal);}continue;}
            var p=e.Target;var b=p.LocalBounds;float radius=(b.center.magnitude+b.extents.magnitude)*item.Scale;
            var t=Time.unscaledTime-e.Started;p.transform.rotation=rot;p.transform.localScale=Vector3.one*item.Scale;
            if(t<3.7f){var f=GaussianSummoning.Evaluate(t,-radius,radius);p.transform.position=pos+Vector3.up*(f.OffsetY-radius);p.SetAppearance(f.Clip?new GaussianAppearance(1,new N.Vector4(0,1,0,-pos.y+radius)):GaussianAppearance.Normal);
                if(e.Circle!=null&&e.Circle.IsLoaded){e.Circle.transform.position=pos-Vector3.up*radius;e.Circle.SetAppearance(new GaussianAppearance(f.CircleOpacity));}}
            else{p.transform.position=pos;p.SetAppearance(GaussianAppearance.Normal);if(!p.IsPlaying && p.ClipCount>0)p.Play();if(e.Circle!=null){Destroy(e.Circle.gameObject);e.Circle=null;}}
        }
    }
    private UserFrame Capture(){var cam=Camera.main;if(cam==null)throw new InvalidOperationException("Main Camera required.");var p=cam.transform.position;var f=cam.transform.forward;var h=new N.Vector3(f.x,0,f.z);if(h.LengthSquared()>1e-6f)heading=N.Vector3.Normalize(h);return new UserFrame(new N.Vector3(p.x,ground,p.z),heading);}
    private N.Vector3 Spawn(){int i=registry.List().Length;return Capture().Resolve(new N.Vector3(i%2==0?-.55f:.55f,.7f,1.8f+i/2*.8f));}
    private async Task<string> TestDraft(){using(var probe=llmSettings.Connect(tools))return await probe.TestConnectionAsync(cancel.Token);}
    private void SaveSettings(){if(!string.IsNullOrWhiteSpace(hubSettings.Url))_=hubSettings.Profile();preferences.Save(settingsPath);}
    private void OnGUI(){
        GUILayout.BeginArea(new Rect(12,12,350,Mathf.Max(100,Screen.height-24)),GUI.skin.box);scroll=GUILayout.BeginScrollView(scroll);GUILayout.Label("Gaussian AI World fix1");GUILayout.Label(status);
        if(active){
            if(chatting!=null&&chatting.IsCompleted){answer=chatting.IsCanceled?"Cancelled; inspect world state.":chatting.IsFaulted?chatting.Exception.GetBaseException().Message:chatting.Result;transcript.Add("AI",answer);chatScroll.y=float.MaxValue;chatting=null;chatCancel?.Dispose();chatCancel=null;}
            if(dialogue!=null){GUILayout.Label("LLM dialogue");chat=GUILayout.TextField(chat);
                if(chatting==null){if(GUILayout.Button("Send")&&!string.IsNullOrWhiteSpace(chat)){try{var frame=Capture();chatCancel=CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);transcript.Add("You",chat);chatScroll.y=float.MaxValue;chatting=dialogue.SendAsync(chat,frame,x=>Volatile.Write(ref chatStatus,x),id=>System.Console.WriteLine("Job ID: "+id),chatCancel.Token);tasks.Add(chatting);chat="";}catch(Exception e){chatStatus=e.Message;}}}
                else if(GUILayout.Button("Cancel dialogue"))chatCancel?.Cancel();
                GUILayout.Label(Volatile.Read(ref chatStatus));
            }else GUILayout.Label("LLM disabled. Open settings. "+chatStatus);
            chatScroll=GUILayout.BeginScrollView(chatScroll,GUILayout.Height(160));for(int i=0;i<transcript.Count;i++)GUILayout.Label(transcript.At(i));GUILayout.EndScrollView();
            if(GUILayout.Button("LLM settings"))showSettings=!showSettings;
            if(probing!=null&&probing.IsCompleted){connectionStatus=probing.IsFaulted?"Connection test: "+probing.Exception.GetBaseException().GetType().Name:probing.IsCanceled?"Test cancelled":probing.Result;probing=null;}
            if(showSettings){GUILayout.Label("Base URL");var editedUrl=GUILayout.TextField(llmSettings.Url);if(editedUrl!=llmSettings.Url){llmSettings.Url=editedUrl;llmSettings.Key="";}
                GUILayout.Label("Model");llmSettings.Model=GUILayout.TextField(llmSettings.Model);GUILayout.Label("API key (saved locally on Save)");llmSettings.Key=GUILayout.PasswordField(llmSettings.Key,'*');GUILayout.Label("Reasoning effort");llmSettings.Effort=GUILayout.TextField(llmSettings.Effort);llmSettings.VerifyTls=GUILayout.Toggle(llmSettings.VerifyTls,"Verify LLM TLS (OFF is unsafe)");
                if(chatting==null&&probing==null){
                    if(GUILayout.Button("Apply LLM (new conversation)")){try{var next=llmSettings.Connect(tools);dialogue?.Dispose();dialogue=next;transcript.Clear();chatStatus="Ready";connectionStatus="Applied";}catch(Exception e){connectionStatus=e.GetType().Name;}}
                    if(GUILayout.Button("Save settings + key")){try{SaveSettings();connectionStatus="Saved locally (includes API key)";}catch(Exception e){connectionStatus=e.GetType().Name;}}
                    if(GUILayout.Button("Test draft LLM")){probing=TestDraft();tasks.Add(probing);}
                }GUILayout.Label(connectionStatus);
            }
            if(GUILayout.Button("Hub settings"))showHubSettings=!showHubSettings;
            if(hubProbe!=null&&hubProbe.IsCompleted){hubConnectionStatus=hubProbe.IsFaulted?"Hub test: "+hubProbe.Exception.GetBaseException().GetType().Name:hubProbe.IsCanceled?"Test cancelled":hubProbe.Result;hubProbe=null;}
            if(showHubSettings){
                GUILayout.Label("Hub URL (without /v1)");var editedHub=GUILayout.TextField(hubSettings.Url);if(editedHub!=hubSettings.Url){hubSettings.Url=editedHub;hubSettings.ApiKey="";hubSettings.PublicKeyPath="";hubSettings.Service="";}
                GUILayout.Label("Hub API key");hubSettings.ApiKey=GUILayout.PasswordField(hubSettings.ApiKey,'*');
                hubSettings.VerifyTls=GUILayout.Toggle(hubSettings.VerifyTls,"Verify Hub TLS (OFF is unsafe)");hubSettings.AllowLoopbackHttp=GUILayout.Toggle(hubSettings.AllowLoopbackHttp,"Allow loopback HTTP");
                if(GUILayout.Button("Signature: "+hubSettings.SignatureMode))hubSettings.SignatureMode=hubSettings.SignatureMode=="optional"?"required":hubSettings.SignatureMode=="required"?"disabled":"optional";
                GUILayout.Label("Trusted public key PEM path");hubSettings.PublicKeyPath=GUILayout.TextField(hubSettings.PublicKeyPath);
                GUILayout.Label("Generator (auto recommended)");hubSettings.Generator=GUILayout.TextField(hubSettings.Generator);GUILayout.Label("Service UUID (optional)");hubSettings.Service=GUILayout.TextField(hubSettings.Service);
                if(hubProbe==null&&GUILayout.Button("Test draft Hub")){hubProbe=hubSettings.TestAsync(System.IO.Path.Combine(Application.persistentDataPath,"server-cache"),cancel.Token);tasks.Add(hubProbe);}
                if(GUILayout.Button("Save all settings (restart Hub)")){try{SaveSettings();hubConnectionStatus="Saved. Restart Play mode to apply Hub settings.";}catch(Exception e){hubConnectionStatus=e.GetType().Name;}}
                GUILayout.Label(hubConnectionStatus);
            }
            if(hubMode){GUILayout.Label(Volatile.Read(ref hubProgress));if(GUILayout.Button("Test Hub"))Run(async()=>{var message=await remote.TestConnectionAsync(cancel.Token);Volatile.Write(ref hubProgress,message);});}
            if(!hubMode){if(GUILayout.Button("Summon local robot"))Run(()=>world.SummonAsync(LocalWorldContent.RobotId,"Robot",Spawn(),1,cancel.Token));}
            else{query=GUILayout.TextField(query);if(GUILayout.Button("Search Hub Objects"))Run(async()=>{results=await world.SearchAsync(query,0,cancel.Token);});foreach(var item in results.Take(8))if(GUILayout.Button(item.Name))Run(()=>world.SummonAsync(item.Id,item.Name,Spawn(),1,cancel.Token));
                if(canGenerate){nameText=GUILayout.TextField(nameText);prompt=GUILayout.TextField(prompt);if(GUILayout.Button("Generate and summon"))Run(()=>world.GenerateAndSummonAsync(nameText,prompt,Spawn(),id=>System.Console.WriteLine("Job ID: "+id),1,cancel.Token));}}
            foreach(var item in registry.List())if(GUILayout.Button(item.Name+" "+item.InstanceId.ToString("N").Substring(0,8)+" "+item.State))selected=item.InstanceId;
            var current=registry.List().FirstOrDefault(x=>x.InstanceId==selected);
            if(current!=null){
                GUILayout.BeginHorizontal();if(GUILayout.Button("Left"))world.Move(selected,current.Position-new N.Vector3(.2f,0,0));if(GUILayout.Button("Right"))world.Move(selected,current.Position+new N.Vector3(.2f,0,0));GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();if(GUILayout.Button("Up"))world.Move(selected,current.Position+new N.Vector3(0,.2f,0));if(GUILayout.Button("Down"))world.Move(selected,current.Position-new N.Vector3(0,.2f,0));GUILayout.EndHorizontal();
                if(GUILayout.Button("Rotate"))world.Rotate(selected,new N.Vector3(0,(current.RotationDegrees.Y+30)%360,0));
                GUILayout.BeginHorizontal();if(GUILayout.Button("Smaller"))world.Scale(selected,Math.Max(.01f,current.Scale*.8f));if(GUILayout.Button("Larger"))world.Scale(selected,Math.Min(100,current.Scale*1.25f));GUILayout.EndHorizontal();
                if(GUILayout.Button("Remove"))Run(()=>world.RemoveAsync(selected));
            }
        }
        GUILayout.EndScrollView();GUILayout.EndArea();
    }
    private void OnDestroy(){active=false;cancel?.Cancel();queue?.Stop();foreach(var id in entries.Keys.ToArray())Remove(id);
        // Never block Unity main thread: in-flight LoadAsync needs its synchronization context.
        var pending=Task.WhenAll(tasks.ToArray());var client=remote;var token=cancel;var llm=dialogue;var chatToken=chatCancel;
        _=pending.ContinueWith(t=>{_ = t.Exception;llm?.Dispose();chatToken?.Dispose();client?.Dispose();token?.Dispose();},TaskScheduler.Default);
    }
}
