using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GSdnt.ContentRuntime;
using Newtonsoft.Json.Linq;
using GSdnt.Core;
using GSdnt.Core.Remote;
using GSdnt;
using UnityEngine;
using N=System.Numerics;

namespace GSdnt
{
    // Main-thread public API; no dependency on the sample UI.
    [DisallowMultipleComponent]
    [AddComponentMenu("GSdnt/ContentManager")]
    public class ContentManager : MonoBehaviour, IContentBackend
    {
        public Shader gaussianShader;
        [Tooltip("Explicit camera for user-relative commands only; rendering uses the actual URP cameras.")]
        public Camera referenceCamera;
        [Tooltip("Optional floor-level user frame. Overrides the reference camera for relative commands.")]
        public Transform userAnchor;
        [Tooltip("Optional parent defining registry coordinates; local units are metres by convention.")]
        public Transform contentRoot;
        [Min(0)] public float cameraEyeHeight=1.6f;
        [Range(1,64)] public int maxObjects=4;
        [Tooltip("Optional sample effect. Bare controllers default to immediate display.")]
        public bool summoningEffect=false;
        [Tooltip("Optional maximum rest-pose extent in world-root units (0 = disabled).")]
        [Min(0)] public float fitModelExtent=0;
        [Tooltip("Optional built-in text dialogue. Leave off when an external LLM or VRM owns the session.")]
        public bool enableTextDialogue=false;
        [Tooltip("Maximum rendered Gaussians per newly loaded Object; desktop default 200k.")]
        [Range(1, 1048576)] public int objectGaussianBudget=200000;
        private const int CircleGaussianBudget=50000;
        private int ObjectBudget=>Mathf.Clamp(objectGaussianBudget,1,1048576);
        private const string Robot="GaussianSplatDotNet/robot-animated.glb", Circle="GaussianSplatDotNet/summoning-circle-flat.glb";
        private sealed class Entry { public Player Target,Circle; public float Started,RestRadius,Fit=1; public bool LoadingCircle, Installed; }
        private readonly Dictionary<Guid,Entry> entries=new Dictionary<Guid,Entry>();
        private readonly List<Task> tasks=new List<Task>();
        private readonly List<Task> circleTasks=new List<Task>();
        private FrameQueue queue;
        private InstanceRegistry registry;
        private ContentOperations world;
        private IContentSource worldContent;
        private bool qualityReloading;
        private string qualityStatus="";
        private RemoteClient remote;
        private CancellationTokenSource cancel;
        private Guid service;
        private string status="Ready";
        private float ground;
        private N.Vector3 heading=N.Vector3.UnitZ;
        private bool active,hubMode,canGenerate,stopped;
        // Editor and runtime share one user-local settings file and mode preference.
        // Keep the fix2 key to preserve explicit Hub/Local choices.
        private const string ModePreferenceKey="GaussianAIWorld.StartupMode";
        private const int HubMode=1, LocalMode=2;
        // These APIs are also available before Play, without a scene or a session.
        public static string LocalSettingsPath=>System.IO.Path.Combine(Application.persistentDataPath,"GaussianAIWorld","settings.json");
        public static ContentSettings LoadLocalSettings(bool includeEnvironment=false)=>includeEnvironment?ContentSettings.Load(LocalSettingsPath):ContentSettings.LoadSaved(LocalSettingsPath);
        public static void SaveLocalSettings(ContentSettings settings){
            if(settings==null)throw new ArgumentNullException(nameof(settings));
            if(!string.IsNullOrWhiteSpace(settings.Hub.Url))_=settings.Hub.Profile();
            settings.Save(LocalSettingsPath);
        }
        public static bool LocalModeSelected=>PlayerPrefs.GetInt(ModePreferenceKey,HubMode)==LocalMode;
        public static void SetLocalMode(bool local){PlayerPrefs.SetInt(ModePreferenceKey,local?LocalMode:HubMode);PlayerPrefs.Save();}
        private int startupMode;
        private string StartupModeLabel=>startupMode==LocalMode?"Local only":"Hub";
        private void SaveStartupMode(int mode){
            if(mode!=HubMode&&mode!=LocalMode)throw new ArgumentOutOfRangeException(nameof(mode));
            SetLocalMode(mode==LocalMode);startupMode=mode;
        }
        private string modeStatus="Starting",circleStatus="";
        // Never expose arbitrary transport/provider exception text (may contain URLs or secrets).
        internal static string SafeError(Exception error){
            if(error is ContentStageException stage)return stage.Stage+": "+stage.Diagnostic;
            if(error is InvalidOperationException&&error.Message.StartsWith("LLM HTTP ",StringComparison.Ordinal)&&int.TryParse(error.Message.Substring(9),out int code)&&code>=100&&code<=599)return "LLM HTTP "+code;
            if(error is InvalidOperationException&&error.Message=="Instance capacity reached.")return "Instance capacity reached.";
            return error.GetType().Name;
        }
        private DialogueSettings llmSettings=new DialogueSettings();
        private DialogueTranscript transcript=new DialogueTranscript();
        private ContentSettings preferences=new ContentSettings();
        private HubSettings hubSettings=new HubSettings();
        private ContentTools tools;
        private string connectionStatus="",hubProgress="",hubConnectionStatus="";
        private ContentDialogue dialogue;
        private CancellationTokenSource chatCancel;
        private string chatStatus="";
        private ContentSettings explicitSettings;
        private bool explicitLocal,started;
        private int mainThread;
        private Transform sceneRoot;
        private readonly ConcurrentQueue<Guid> jobEvents=new ConcurrentQueue<Guid>();
        private readonly Dictionary<Guid,ContentInstance> observed=new Dictionary<Guid,ContentInstance>();
        public event Action<ContentInstance> InstanceChanged;
        public event Action<Guid> InstanceRemoved;
        public event Action<Guid> GenerationStarted;
        public event Action<string,string> DialogueMessage;
        public event Action<bool> SessionReady;

        protected virtual void Start(){
            started=true;mainThread=Thread.CurrentThread.ManagedThreadId;sceneRoot=contentRoot;
            try{
                queue=new FrameQueue();registry=new InstanceRegistry(Mathf.Clamp(maxObjects,1,64));cancel=new CancellationTokenSource();
                if(explicitSettings!=null)preferences=explicitSettings;
                else try{preferences=LoadLocalSettings(includeEnvironment:true);}catch(Exception e){connectionStatus="Settings load: "+e.GetType().Name;}
                hubSettings=preferences.Hub;llmSettings=preferences.Llm;
                startupMode=explicitSettings!=null?(explicitLocal?LocalMode:HubMode):(LocalModeSelected?LocalMode:HubMode);
                IContentSource content=new LocalContentSource(Robot);
                hubMode=startupMode==HubMode;
                modeStatus=hubMode?"Hub mode (connection not yet tested)":"Local robot mode (explicit offline selection)";
                if(hubMode){try{
                    if(explicitSettings!=null&&string.IsNullOrWhiteSpace(hubSettings.Url))throw new InvalidOperationException("Explicit Hub URL required.");
                    var profile=string.IsNullOrWhiteSpace(hubSettings.Url)?HubClient.ResolveProfile():hubSettings.Profile();
                    if(string.IsNullOrWhiteSpace(hubSettings.Url)){hubSettings.Url=profile.Url;hubSettings.ApiKey=profile.ApiKey;hubSettings.VerifyTls=profile.VerifyTls;hubSettings.AllowLoopbackHttp=profile.AllowInsecureHttp;}
                    Guid.TryParse(hubSettings.Service,out service);canGenerate=!string.IsNullOrEmpty(profile.ApiKey);
                    remote=new RemoteClient(profile,System.IO.Path.Combine(Application.persistentDataPath,"server-cache"));
                    content=new HubContentSource(remote,service,hubSettings.Generator,x=>{Volatile.Write(ref hubProgress,x);System.Console.WriteLine(x);});
                }catch(Exception e){remote?.Dispose();remote=null;hubMode=false;canGenerate=false;hubConnectionStatus="Hub settings: "+e.GetType().Name;modeStatus=explicitSettings!=null?"Explicit Hub configuration failed; session stopped.":"Hub configuration failed; local robot fallback for this session. Hub remains selected for next Play.";if(explicitSettings!=null)throw;}}
                var cam=referenceCamera!=null?referenceCamera:Camera.main;if(cam!=null)ground=ToRegistryCoordinates(cam.transform.position).y-cameraEyeHeight;
                worldContent=content;world=new ContentOperations(registry,content,this);active=true;
                tools=new ContentTools(world,canGenerate,System.Console.WriteLine);
                try{if(enableTextDialogue&&!string.IsNullOrWhiteSpace(llmSettings.Url))dialogue=llmSettings.Connect(tools);}catch(Exception e){chatStatus=e.GetType().Name;}
            }catch(Exception e){status="Startup: "+SafeError(e);StopSession();}
            Notify(SessionReady,active);
        }
        private Player NewPlayer(string label,int budget){
            var go=new GameObject(label);go.SetActive(false);go.layer=gameObject.layer;
            if(sceneRoot!=null)go.transform.SetParent(sceneRoot,false);
            var p=go.AddComponent<Player>();p.gaussianShader=gaussianShader;p.loadOnEnable=false;p.playOnLoad=false;
            p.quality=ObjectQuality.Custom;p.maxGaussians=budget;p.SetAppearance(new GaussianAppearance(0));go.SetActive(true);return p;
        }
        private Entry GetEntry(Guid id){if(!entries.TryGetValue(id,out var e)){e=new Entry();entries.Add(id,e);}return e;}
        private bool Live(Guid id)=>active&&registry.List().Any(x=>x.InstanceId==id);
        Task IContentBackend.InstallAsync(Guid id,PreparedContent content,CancellationToken ct)=>queue.Post(async()=>{
            ct.ThrowIfCancellationRequested();if(!Live(id))throw new OperationCanceledException();
            var e=GetEntry(id);var p=NewPlayer("Object "+id,ObjectBudget);e.Target=p;
            try{
                await p.LoadAsync(content.Path,ct,hubMode?(int?)content.GaussianCount:null);
                ct.ThrowIfCancellationRequested();if(!Live(id)||p==null)throw new OperationCanceledException();
                if(p.SourceCount>p.Count&&content.Path.EndsWith(".glb",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("GLB exceeds budget.");
                p.Pause();if(p.ClipCount>0)p.Seek(0);
                var bounds=p.LocalBounds;e.RestRadius=bounds.center.magnitude+bounds.extents.magnitude;
                float extent=Mathf.Max(bounds.size.x,Mathf.Max(bounds.size.y,bounds.size.z));
                e.Fit=fitModelExtent>0&&extent>1e-6f?Mathf.Min(1,fitModelExtent/extent):1;
                e.Started=Time.unscaledTime;e.Installed=true;
            }catch{ReleasePlayer(p);e.Target=null;throw;}
        });
        Task IContentBackend.RemoveAsync(Guid id)=>queue.Post(()=>{Remove(id);return Task.CompletedTask;});
        private void ReleasePlayer(Player p){if(p!=null){p.Unload();Destroy(p.gameObject);}}
        private void Remove(Guid id){if(!entries.TryGetValue(id,out var e))return;entries.Remove(id);ReleasePlayer(e.Target);ReleasePlayer(e.Circle);e.Target=null;e.Circle=null;}
        private async Task PrepareCircle(Guid id,Entry e){
            e.LoadingCircle=true;var p=NewPlayer("Circle "+id,CircleGaussianBudget);e.Circle=p;
            try{p.modelSize=1.55f;await p.LoadAsync(Circle,cancel.Token);if(!Live(id)||p==null||e.Circle!=p)throw new OperationCanceledException();p.Play();}
            catch(OperationCanceledException){ReleasePlayer(p);e.Circle=null;}
            catch(Exception e1){ReleasePlayer(p);e.Circle=null;circleStatus="Summoning effect: "+SafeError(e1);}
        }
        // Reload only a ready static Object, retaining its instance ID and transform.
        // Animated GLB keeps the existing full-model requirement and is not reloaded here.
        private bool CanReloadQuality(ContentInstance item){
            if(qualityReloading||item==null||item.State!=InstanceState.Ready||!item.ContentId.HasValue||!entries.TryGetValue(item.InstanceId,out var e)||!e.Installed||(summoningEffect&&Time.unscaledTime-e.Started<3.7f))return false;
            var p=e.Target;
            if(p==null||!p.IsLoaded||p.IsLoading||p.ClipCount!=0||string.IsNullOrEmpty(p.LoadedPath)||p.LoadedPath.EndsWith(".glb",StringComparison.OrdinalIgnoreCase))return false;
            return Mathf.Min(p.SourceCount,p.maxGaussians)!=Mathf.Min(p.SourceCount,ObjectBudget);
        }
        private async Task ReloadQuality(ContentInstance item,CancellationToken token){
            if(!CanReloadQuality(item))return;
            var id=item.InstanceId;var e=entries[id];var p=e.Target;int previous=p.maxGaussians,budget=ObjectBudget;
            qualityReloading=true;qualityStatus="Verifying cached Object...";
            try{
                // Use the normal verified download/cache path (not generation or an unchecked file reload).
                var content=await Task.Run(()=>worldContent.DownloadAsync(item.ContentId.Value,token),token);
                token.ThrowIfCancellationRequested();
                if(!Live(id)||p==null||!entries.TryGetValue(id,out var current)||current!=e||current.Target!=p)throw new OperationCanceledException();
                if(content.ContentId!=item.ContentId.Value||content.GaussianCount!=p.SourceCount||content.Path.EndsWith(".glb",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Content identity mismatch.");
                qualityStatus="Reloading Object quality...";
                p.maxGaussians=budget;
                // LoadAsync prepares the replacement before releasing the previous renderer.
                await p.LoadAsync(content.Path,token,content.GaussianCount);
                token.ThrowIfCancellationRequested();if(!Live(id)||p==null)throw new OperationCanceledException();
                qualityStatus=$"Quality applied: {p.Count:N0} / {p.SourceCount:N0}";
            }catch(OperationCanceledException){if(p!=null&&Live(id))p.maxGaussians=previous;qualityStatus="Quality change cancelled";throw;}
            catch(Exception error){if(p!=null&&Live(id))p.maxGaussians=previous;qualityStatus="Quality change: "+SafeError(error);throw;}
            finally{qualityReloading=false;}
        }
        protected virtual void Update(){
            if(!active)return;queue.Pump();
            foreach(var task in tasks.ToArray())if(task.IsCompleted){
                status=task.IsFaulted?SafeError(task.Exception.GetBaseException()):task.IsCanceled?"Cancelled":"Operation completed";
                tasks.Remove(task);
            }
            foreach(var task in circleTasks.ToArray())if(task.IsCompleted){if(task.IsFaulted)circleStatus="Summoning effect: "+SafeError(task.Exception.GetBaseException());circleTasks.Remove(task);}
            while(active&&jobEvents.TryDequeue(out var job))Notify(GenerationStarted,job);
            if(!active)return;
            var items=registry.List();foreach(var id in entries.Keys.ToArray())if(!items.Any(x=>x.InstanceId==id))Remove(id);
            foreach(var item in items){
                var e=GetEntry(item.InstanceId);var v=item.Position;var pos=new Vector3(v.X,v.Y,v.Z);var q=item.Orientation;var rot=new Quaternion(q.X,q.Y,q.Z,q.W);
                if(!summoningEffect&&e.Circle!=null){ReleasePlayer(e.Circle);e.Circle=null;}
                if(summoningEffect&&!e.LoadingCircle&&(!e.Installed||Time.unscaledTime-e.Started<3.7f))circleTasks.Add(PrepareCircle(item.InstanceId,e));
                if(!e.Installed||e.Target==null||!e.Target.IsLoaded){if(e.Circle!=null&&e.Circle.IsLoaded){e.Circle.transform.localPosition=pos;e.Circle.SetAppearance(GaussianAppearance.Normal);}continue;}
                var p=e.Target;float radius=e.RestRadius*item.Scale*e.Fit;
                var t=Time.unscaledTime-e.Started;p.transform.localRotation=rot;p.transform.localScale=Vector3.one*(item.Scale*e.Fit);
                if(summoningEffect&&t<3.7f){var f=GaussianSummoning.Evaluate(t,-radius,radius);p.transform.localPosition=pos+Vector3.up*(f.OffsetY-radius);p.SetAppearance(f.Clip?new GaussianAppearance(1,ClipPlane(pos-Vector3.up*radius)):GaussianAppearance.Normal);
                    if(e.Circle!=null&&e.Circle.IsLoaded){e.Circle.transform.localPosition=pos-Vector3.up*radius;e.Circle.SetAppearance(new GaussianAppearance(f.CircleOpacity));}}
                else{p.transform.localPosition=pos;p.SetAppearance(GaussianAppearance.Normal);if(!p.IsPlaying && p.ClipCount>0)p.Play();if(e.Circle!=null){ReleasePlayer(e.Circle);e.Circle=null;}}
            }
            foreach(var id in observed.Keys.ToArray())if(active&&!items.Any(x=>x.InstanceId==id)){observed.Remove(id);Notify(InstanceRemoved,id);}
            foreach(var item in items)if(active&&(!observed.TryGetValue(item.InstanceId,out var previous)||!ReferenceEquals(previous,item))){observed[item.InstanceId]=item;Notify(InstanceChanged,item);}
        }
        private Vector3 ToRegistryCoordinates(Vector3 point)=>sceneRoot==null?point:sceneRoot.InverseTransformPoint(point);
        private N.Vector4 ClipPlane(Vector3 point){
            if(sceneRoot==null)return new N.Vector4(0,1,0,-point.y);
            var normal=sceneRoot.worldToLocalMatrix.transpose.MultiplyVector(Vector3.up).normalized;
            var origin=sceneRoot.TransformPoint(point);
            return new N.Vector4(normal.x,normal.y,normal.z,-Vector3.Dot(normal,origin));
        }
        private UserFrame Capture(){
            var cam=referenceCamera!=null?referenceCamera:Camera.main;
            var anchor=userAnchor!=null?userAnchor:cam!=null?cam.transform:null;
            if(anchor==null)throw new InvalidOperationException("Assign a user anchor or reference camera.");
            var p=ToRegistryCoordinates(anchor.position);
            var f=sceneRoot==null?anchor.forward:sceneRoot.worldToLocalMatrix.MultiplyVector(anchor.forward);
            var h=new N.Vector3(f.x,0,f.z);if(h.LengthSquared()>1e-6f)heading=N.Vector3.Normalize(h);
            return new UserFrame(new N.Vector3(p.x,userAnchor!=null?p.y:ground,p.z),heading);
        }
        public Vector3 DefaultSpawnPosition(){RequireActive();int i=registry.List().Length;return UnityVector(Capture().Resolve(new N.Vector3(i%2==0?-.55f:.55f,.7f,1.8f+i/2*.8f)));}
        private static N.Vector3 Numerics(Vector3 v)=>new N.Vector3(v.x,v.y,v.z);
        private static Vector3 UnityVector(N.Vector3 v)=>new Vector3(v.X,v.Y,v.Z);
        public Vector3 UserRelativeOffset(Vector3 offset){RequireActive();var frame=Capture();return UnityVector(frame.Resolve(Numerics(offset))-frame.Origin);}
        private N.Vector3 Position(Vector3 v,bool relative)=>relative?Capture().Resolve(Numerics(v)):Numerics(v);
        protected virtual void OnDisable(){if(active)StopSession();}
        protected virtual void OnDestroy(){StopSession();}
        /// <summary>Public calls and events use the Unity main thread. Do not synchronously wait on tasks.</summary>
        public bool IsReady=>active;
        public bool IsHubMode=>active&&hubMode;
        public bool CanGenerate=>active&&canGenerate;
        public bool HasDialogue=>active&&dialogue!=null;
        public bool IsDialogueBusy=>chatCancel!=null;
        public string Status=>status;
        public string ModeStatus=>modeStatus;
        public string HubProgress=>Volatile.Read(ref hubProgress);
        public string DialogueStatus=>Volatile.Read(ref chatStatus);
        public string QualityStatus=>qualityStatus;
        public int GaussianBudget=>ObjectBudget;
        public string[] Transcript=>Enumerable.Range(0,transcript.Count).Select(transcript.At).ToArray();
        public string[] AllowedGenerators=>active&&canGenerate?world.AllowedGeneratorModels:Array.Empty<string>();
        internal string CircleStatus=>circleStatus;
        internal string ConnectionStatus=>connectionStatus;
        internal string HubConnectionStatus=>hubConnectionStatus;
        internal string NextMode=>StartupModeLabel;
        internal HubSettings HubDraft=>hubSettings;
        internal DialogueSettings LlmDraft=>llmSettings;
        internal bool UsesExplicitConfiguration=>explicitSettings!=null;

        /// <summary>Optional runtime configuration from Awake, before Start. No automatic disk writes.
        /// Takes ownership of settings; do not mutate them concurrently. Otherwise uses the sample's saved/environment profile.</summary>
        public void ConfigureBeforeStart(ContentSettings settings,bool local=false){
            if(started||stopped)throw new InvalidOperationException("Configure before Start.");
            if(settings==null||settings.Hub==null||settings.Llm==null||settings.Voice==null)throw new ArgumentException("Complete settings required.");
            explicitSettings=settings;explicitLocal=local;
        }
        private void RequireActive(){
            if(!active||Thread.CurrentThread.ManagedThreadId!=mainThread)throw new InvalidOperationException("Use an active controller on the Unity main thread.");
        }
        private T Track<T>(T task) where T:Task {tasks.Add(task);return task;}
        private async Task<T> WithCancellation<T>(Func<CancellationToken,Task<T>> action,CancellationToken ct){
            using(var linked=CancellationTokenSource.CreateLinkedTokenSource(cancel.Token,ct)){
                linked.Token.ThrowIfCancellationRequested();return await action(linked.Token);
            }
        }
        private static void Notify<T>(Action<T> handler,T value){
            if(handler==null)return;
            foreach(Action<T> callback in handler.GetInvocationList())try{callback(value);}catch(Exception e){Debug.LogWarning("Content manager subscriber: "+e.GetType().Name);}
        }
        private void AddMessage(string role,string message){
            transcript.Add(role,message);
            var handler=DialogueMessage;if(handler==null)return;
            foreach(Action<string,string> callback in handler.GetInvocationList())try{callback(role,message);}catch(Exception e){Debug.LogWarning("Content manager subscriber: "+e.GetType().Name);}
        }
        private void JobStarted(Guid id){jobEvents.Enqueue(id);System.Console.WriteLine("Job ID: "+id);}
        // Optional tool binding for external dialogue owners. No LLM connection is created here.
        public JArray GetToolSchema(){RequireActive();return (JArray)tools.Schema.DeepClone();}
        public UserFrame CaptureUserFrame(){RequireActive();return Capture();}
        public Task<JObject> ExecuteToolAsync(string name,string arguments,CancellationToken ct=default){
            RequireActive();var frame=Capture();
            return Track(WithCancellation(token=>tools.ExecuteAsync(name,arguments,frame,JobStarted,token),ct));
        }
        // Obtain the dispatcher on the main thread. Calls may subsequently originate on workers.
        // Queue.Stop cancels queued requests; in-flight operations are tracked by the controller.
        public Func<string,string,CancellationToken,Task<JObject>> CreateToolDispatcher(){
            RequireActive();var ownerQueue=queue;
            return async (name,args,ct)=>{
                JObject result=null;
                await ownerQueue.Post(async()=>{
                    ct.ThrowIfCancellationRequested();result=await ExecuteToolAsync(name,args,ct);
                }).ConfigureAwait(false);
                return result;
            };
        }
        public VoiceSettings GetVoiceSettings(){RequireActive();var v=preferences.Voice;
            return new VoiceSettings{Url=v.Url,Model=v.Model,ApiKey=v.ApiKey,Voice=v.Voice,Language=v.Language,TranscriptionModel=v.TranscriptionModel,VerifyTls=v.VerifyTls};
        }
        public void SaveVoiceSettings(VoiceSettings settings){RequireActive();if(UsesExplicitConfiguration)throw new InvalidOperationException("Host owns settings.");settings.Validate();preferences.Voice=settings;SaveSampleSettings();}
        public ContentInstance[] ListInstances(){RequireActive();return registry.List();}
        public Task<ContentInfo[]> SearchContentAsync(string query="",int offset=0,CancellationToken ct=default){
            RequireActive();return Track(WithCancellation(token=>world.SearchContentAsync(query,offset,token),ct));
        }
        /// <summary>Content UUID from SearchContentAsync; the returned object's InstanceId identifies this summon.</summary>
        public Task<ContentInstance> PlaceAsync(Guid contentId,string name,Vector3 position,float scale=1,bool relativeToUser=true,CancellationToken ct=default){
            RequireActive();var target=Position(position,relativeToUser);
            return Track(WithCancellation(token=>world.PlaceAsync(contentId,name,target,scale,token),ct));
        }
        /// <summary>Use the Hub's configured default generator, or explicitly select an allowed generator.</summary>
        public Task<ContentInstance> GenerateAndPlaceAsync(string name,string prompt,Vector3 position,float scale=1,string generator=null,bool relativeToUser=true,CancellationToken ct=default){
            RequireActive();if(!CanGenerate)throw new InvalidOperationException("Hub generation is unavailable.");
            var target=Position(position,relativeToUser);
            return Track(WithCancellation(token=>string.IsNullOrEmpty(generator)
                ?world.GenerateAndPlaceAsync(name,prompt,target,JobStarted,scale,token)
                :world.GenerateAndPlaceWithModelAsync(name,prompt,generator,target,JobStarted,scale,token),ct));
        }
        public ContentInstance MoveInstance(Guid instanceId,Vector3 position,bool relativeToUser=false){RequireActive();return world.MoveInstance(instanceId,Position(position,relativeToUser));}
        public ContentInstance RotateInstance(Guid instanceId,Vector3 degrees){RequireActive();return world.RotateInstance(instanceId,Numerics(degrees));}
        public ContentInstance ScaleInstance(Guid instanceId,float scale){RequireActive();return world.ScaleInstance(instanceId,scale);}
        public Task<bool> RemoveInstanceAsync(Guid instanceId){RequireActive();return Track(world.RemoveInstanceAsync(instanceId));}
        public void SetGaussianBudget(int budget){RequireActive();if(budget<1||budget>1048576)throw new ArgumentOutOfRangeException(nameof(budget));objectGaussianBudget=budget;}
        public bool TryGetGaussianCounts(Guid id,out int rendered,out int source){
            RequireActive();rendered=source=0;
            if(!entries.TryGetValue(id,out var e)||e.Target==null||!e.Target.IsLoaded)return false;
            rendered=e.Target.Count;source=e.Target.SourceCount;return true;
        }
        /// <summary>Renderer anchor for attaching application-owned children. Set poses through the controller.
        /// The anchor is destroyed on removal or session stop; do not destroy or move it yourself.</summary>
        public bool TryGetInstanceTransform(Guid id,out Transform anchor){
            RequireActive();anchor=null;
            if(!entries.TryGetValue(id,out var e)||e.Target==null||!e.Installed)return false;
            anchor=e.Target.transform;return true;
        }
        public bool CanApplyQuality(Guid id){RequireActive();return CanReloadQuality(registry.List().FirstOrDefault(x=>x.InstanceId==id));}
        public Task ApplyQualityAsync(Guid id,CancellationToken ct=default){
            RequireActive();var item=registry.Get(id);if(!CanReloadQuality(item))throw new InvalidOperationException("Quality change unavailable.");
            return Track(WithCancellation(async token=>{await ReloadQuality(item,token);return true;},ct));
        }
        public Task<string> SendMessageAsync(string message,CancellationToken ct=default){
            RequireActive();if(dialogue==null)throw new InvalidOperationException("LLM not configured.");
            if(IsDialogueBusy)throw new InvalidOperationException("Dialogue already running.");
            if(string.IsNullOrWhiteSpace(message)||message.Length>4000)throw new ArgumentException("Invalid message.");
            var frame=Capture();chatCancel=CancellationTokenSource.CreateLinkedTokenSource(cancel.Token,ct);
            return Track(SendCore(message,frame,chatCancel));
        }
        private async Task<string> SendCore(string message,UserFrame frame,CancellationTokenSource token){
            try{
                await Task.Yield(); // register the operation before invoking external subscribers
                token.Token.ThrowIfCancellationRequested();chatStatus="Sending";
                AddMessage("You",message);
                var result=await dialogue.SendAsync(message,frame,x=>Volatile.Write(ref chatStatus,x),JobStarted,token.Token);
                if(active){chatStatus="Ready";AddMessage("AI",result);}return result;
            }catch(OperationCanceledException){if(active){chatStatus="Cancelled";AddMessage("System","Cancelled; inspect world state.");}throw;}
            catch(Exception e){if(active){chatStatus=SafeError(e);AddMessage("System",chatStatus);}throw;}
            finally{chatCancel=null;token.Dispose();}
        }
        public void CancelDialogue(){RequireActive();chatCancel?.Cancel();}
        public void ApplyDialogueSettings(DialogueSettings settings){
            RequireActive();if(IsDialogueBusy)throw new InvalidOperationException("Dialogue already running.");
            if(settings==null)throw new ArgumentNullException(nameof(settings));
            var next=settings.Connect(tools);dialogue?.Dispose();dialogue=next;preferences.Llm=llmSettings=settings;transcript.Clear();chatStatus="Ready";connectionStatus="Applied";
        }
        public Task<string> TestDialogueAsync(DialogueSettings settings,CancellationToken ct=default){
            RequireActive();return Track(WithCancellation(async token=>{using(var probe=settings.Connect(tools))return await probe.TestConnectionAsync(token);},ct));
        }
        public Task<string> TestHubAsync(CancellationToken ct=default){
            RequireActive();if(!hubMode)throw new InvalidOperationException("Hub inactive.");
            return Track(WithCancellation(token=>remote.TestConnectionAsync(token),ct));
        }
        public Task<string> TestHubSettingsAsync(HubSettings settings,CancellationToken ct=default){
            RequireActive();return Track(WithCancellation(token=>settings.TestAsync(System.IO.Path.Combine(Application.persistentDataPath,"server-cache"),token),ct));
        }
        // Sample UI opt-in persistence only; embedding hosts can supply their own settings.
        internal void SaveSampleSettings(){RequireActive();if(UsesExplicitConfiguration)throw new InvalidOperationException("Host owns settings.");SaveLocalSettings(preferences);}
        internal void SelectNextMode(bool hub){RequireActive();if(UsesExplicitConfiguration)throw new InvalidOperationException("Host owns settings.");SaveStartupMode(hub?HubMode:LocalMode);}

        private void StopSession(){if(stopped)return;stopped=true;active=false;cancel?.Cancel();queue?.Stop();foreach(var id in entries.Keys.ToArray())Remove(id);
            // Never block Unity main thread: in-flight LoadAsync needs its synchronization context.
            var pending=Task.WhenAll(tasks.Concat(circleTasks).ToArray());var client=remote;var token=cancel;var llm=dialogue;
            _=pending.ContinueWith(t=>{_ = t.Exception;llm?.Dispose();client?.Dispose();token?.Dispose();},TaskScheduler.Default);
        }
    }
}
