using GSdnt.ContentRuntime;
using System.Numerics;
using System.Text.Json;

static void Check(bool value,string message) { if(!value)throw new Exception(message); }
static async Task Throws<T>(Func<Task> action) where T:Exception
{ try { await action(); } catch(T) { return; } throw new Exception("Expected "+typeof(T).Name); }
// Test startup resolution without initializing StereoKit.
var startupRoot=Path.Combine(Path.GetTempPath(),"aiworld-startup-"+Guid.NewGuid().ToString("N"));
try{
    var app=Path.Combine(startupRoot,"app");var bundle=Path.Combine(app,"BundledSamples");var shaders=Path.Combine(app,"Assets");
    Directory.CreateDirectory(bundle);Directory.CreateDirectory(shaders);
    var robot=Path.Combine(bundle,"robot-animated.glb");var circle=Path.Combine(bundle,"summoning-circle-flat.glb");
    File.WriteAllText(robot,"");File.WriteAllText(circle,"");File.WriteAllText(Path.Combine(shaders,"gaussian.hlsl.sks"),"");
    var defaults=StartupAssets.Resolve(new[]{"--hub","--xr"},app,startupRoot);
    Check(defaults.Robot==robot&&defaults.Circle==circle&&defaults.Shaders==shaders,"Default startup assets independent of cwd");
    var explicitPaths=StartupAssets.Resolve(new[]{"app/BundledSamples/robot-animated.glb","app/BundledSamples/summoning-circle-flat.glb","app/Assets","--hub"},app,startupRoot);
    Check(explicitPaths==defaults,"Legacy three-path startup");
    var fontDir=Path.Combine(app,"Fonts");Directory.CreateDirectory(fontDir);
    var bundledFont=Path.Combine(fontDir,"NotoSansJP-Regular.ttf");File.WriteAllText(bundledFont,"");
    var preferredFont=Path.Combine(startupRoot,"custom.ttf");File.WriteAllText(preferredFont,"");
    var systemFont=Path.Combine(startupRoot,"system.ttf");File.WriteAllText(systemFont,"");
    Check(JapaneseFontPaths.Candidates("custom.ttf",app,shaders,startupRoot,new[]{systemFont,bundledFont})
        .SequenceEqual(new[]{preferredFont,bundledFont,systemFont}),"Japanese font priority and deduplication");
    Check(JapaneseFontPaths.Candidates("missing.ttf",app,shaders,startupRoot,Array.Empty<string>())
        .SequenceEqual(new[]{bundledFont}),"Japanese font fallback");
    File.Delete(bundledFont);
    Check(JapaneseFontPaths.Candidates(null,app,shaders,startupRoot,Array.Empty<string>()).Length==0,"Missing font is nonfatal");
    await Throws<ArgumentException>(()=>{StartupAssets.Resolve(new[]{"robot.glb"},app,startupRoot);return Task.CompletedTask;});
    File.Delete(Path.Combine(shaders,"gaussian.hlsl.sks"));
    await Throws<FileNotFoundException>(()=>{StartupAssets.Resolve(Array.Empty<string>(),app,startupRoot);return Task.CompletedTask;});
    var project=Path.Combine(startupRoot,"samples","StereoKit.AIWorld");Directory.CreateDirectory(project);File.WriteAllText(Path.Combine(project,"StereoKit.AIWorld.csproj"),"");
    var viewerShaders=Path.Combine(startupRoot,"samples","StereoKit.Viewer","bin","Release","net10.0","Assets");Directory.CreateDirectory(viewerShaders);File.WriteAllText(Path.Combine(viewerShaders,"gaussian.sks"),"");
    Check(StartupAssets.Resolve(Array.Empty<string>(),app,startupRoot).Shaders==viewerShaders,"Repository shader fallback");
}finally{Directory.Delete(startupRoot,true);}
Console.WriteLine("PASS: ContentManager startup paths");
var registry=new InstanceRegistry(2);
var source=new FakeContent(); var backend=new FakeBackend(); var world=new ContentOperations(registry,source,backend);
var id=Guid.NewGuid();
var frame=new UserFrame(new Vector3(2,0,3),Vector3.UnitX);
Check(Vector3.Distance(frame.Resolve(new Vector3(1,2,3)),new Vector3(5,2,2))<1e-5f,"User relative coordinates");
var a=await world.PlaceAsync(id,"A",Vector3.Zero);
var b=await world.PlaceAsync(id,"B",Vector3.One);
Check(a.InstanceId!=b.InstanceId&&a.ContentId==b.ContentId,"Independent instances");
await Throws<InvalidOperationException>(()=>world.PlaceAsync(id,"C",Vector3.Zero));
world.MoveInstance(a.InstanceId,Vector3.UnitX); world.RotateInstance(a.InstanceId,new Vector3(0,90,0)); world.ScaleInstance(a.InstanceId,2);
Check(registry.Get(a.InstanceId).Scale==2&&registry.Get(b.InstanceId).Scale==1,"Independent transform");
Check(Vector3.Distance(Vector3.Transform(Vector3.UnitZ,registry.Get(a.InstanceId).Orientation),Vector3.UnitX)<1e-5f,"Yaw convention");
await Throws<ArgumentOutOfRangeException>(()=>{world.ScaleInstance(a.InstanceId,float.NaN);return Task.CompletedTask;});
Check(await world.RemoveInstanceAsync(a.InstanceId)&&!await world.RemoveInstanceAsync(a.InstanceId),"Idempotent removal");
await world.RemoveInstanceAsync(b.InstanceId);
source.Pending=new TaskCompletionSource<PreparedContent>(TaskCreationOptions.RunContinuationsAsynchronously);
var pending=world.PlaceAsync(id,"Pending",Vector3.Zero);
var loading=registry.List().Single(); Check(loading.State==InstanceState.Loading,"Loading snapshot");
await world.RemoveInstanceAsync(loading.InstanceId); source.Pending.SetResult(new PreparedContent(id,"fake.spz",1));
await Throws<OperationCanceledException>(()=>pending);
Check(registry.List().Length==0&&!backend.Installed.Contains(loading.InstanceId),"No resurrection");
source.Pending=null; backend.Fail=true;
await Throws<InvalidOperationException>(()=>world.PlaceAsync(id,"Fail",Vector3.Zero));
Check(registry.List().Length==0,"Failure rollback"); backend.Fail=false;
using(var cts=new CancellationTokenSource()){cts.Cancel();await Throws<OperationCanceledException>(()=>world.PlaceAsync(id,"Cancelled",Vector3.Zero,ct:cts.Token));}
Check(registry.List().Length==0,"Cancelled rollback");
Guid job=Guid.Empty;
var generated=await world.GenerateAndPlaceAsync("New","red dragon",Vector3.Zero,x=>job=x);
Check(job!=Guid.Empty&&generated.ContentId==job&&generated.State==InstanceState.Ready,"Generation identity");
await world.RemoveInstanceAsync(generated.InstanceId);
var direct=await world.GenerateAndPlaceAsync("Direct","white cat",Vector3.Zero);
Check(direct.State==InstanceState.Ready,"Direct generation needs no dialogue or tool callback");
await world.RemoveInstanceAsync(direct.InstanceId);
using var json=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"functions.json")));
var names=json.RootElement.EnumerateArray().Select(x=>x.GetProperty("function").GetProperty("name").GetString()).ToHashSet();
Check(names.SetEquals(new[]{"generate_and_place","search_content","place_content","list_instances","move_instance","rotate_instance","scale_instance","remove_instance"}),"Eight tool schemas");
var queue=new FrameQueue();int ran=0;
var first=queue.Post(()=>{ran++;return Task.CompletedTask;});
var second=queue.Post(()=>{ran++;return Task.CompletedTask;});
Check(ran==0&&!first.IsCompleted,"Deferred frame dispatch");
queue.Pump();await first;Check(ran==1&&!second.IsCompleted,"Bounded frame dispatch");
queue.Stop();await Throws<OperationCanceledException>(()=>second);
await Throws<OperationCanceledException>(()=>queue.Post(()=>Task.CompletedTask));
Check(ran==1,"Stopped queue does not run work");
var local=new LocalContentSource("robot.glb");
Check((await local.SearchContentAsync("robot",0,default)).Single().Id==LocalContentSource.RobotId,"Local fixture search");
await Throws<NotSupportedException>(()=>local.GenerateAsync("x","x",_=>{},default));
// Verify the actual embedded resource, not only the copied schema fixture.
using(var embeddedSchema=typeof(ContentTools).Assembly.GetManifestResourceStream("GSdnt.ContentRuntime.functions.json")){
    Check(embeddedSchema!=null,"Embedded ContentTools schema resource name");
    using var embeddedJson=JsonDocument.Parse(embeddedSchema!);
    Check(embeddedJson.RootElement.GetRawText()==json.RootElement.GetRawText(),"Embedded tool schema matches source fixture");
}
var tools=new ContentTools(world,true);
var noGeneration=new ContentTools(world,false);
Check(noGeneration.Schema.Count==7,"Local generation not advertised");
var invalid=await tools.ExecuteAsync("list_instances","{\"extra\":1}",frame,_=>{},default);
Check(!(bool)invalid["ok"]!,"Reject unknown arguments");
var summonArgs=new Newtonsoft.Json.Linq.JObject{["content_id"]=id.ToString(),["name"]="Test",["position"]=new Newtonsoft.Json.Linq.JObject{["x"]=1,["y"]=2,["z"]=3},["frame"]="user",["scale"]=1};
var summoned=await tools.ExecuteAsync("place_content",summonArgs.ToString(),frame,_=>{},default);
Check((bool)summoned["ok"]!&&Vector3.Distance(registry.List().Single().Position,new Vector3(5,2,2))<1e-5f,"Tool dispatch relative position");
var instance=registry.List().Single().InstanceId;
var scaled=await tools.ExecuteAsync("scale_instance","{\"instance_id\":\""+instance+"\",\"scale\":2}",frame,_=>{},default);
Check((bool)scaled["ok"]!&&registry.Get(instance).Scale==2,"Scale tool");
using(var mock=new DialogueMock())using(var dialogue=new ContentDialogue(tools,"http://localhost:1234/v1","fake",handler:mock)){
    var response=await dialogue.SendAsync("list objects",frame,_=>{},_=>{},default);
    Check(response=="Done"&&mock.Calls==2,"LLM tool round trip");
}
await world.RemoveInstanceAsync(instance);
var genArgs=new Newtonsoft.Json.Linq.JObject{["name"]="Dragon",["prompt"]="A dragon",["position"]=new Newtonsoft.Json.Linq.JObject{["x"]=0,["y"]=1,["z"]=2},["frame"]="user",["scale"]=1};
backend.Fail=true;Guid generatedId=Guid.Empty;
var partial=await tools.ExecuteAsync("generate_and_place",genArgs.ToString(),frame,j=>generatedId=j,default);
Check(!(bool)partial["ok"]!&&(bool)partial["generation_completed"]!&&(string?)partial["stage"]=="install_renderer"&&(string?)partial["content_id"]==generatedId.ToString()&&(string?)partial["job_id"]==generatedId.ToString(),"Generation completed, install failed: retain both IDs");
Check(registry.List().Length==0,"Failed install rollback");backend.Fail=false;
summonArgs["content_id"]=generatedId.ToString();
var recovered=await tools.ExecuteAsync("place_content",summonArgs.ToString(),frame,_=>{},default);
Check((bool)recovered["ok"]!,"Recover existing content without generation");
await world.RemoveInstanceAsync(registry.List().Single().InstanceId);
// Actual Hub adapter with simulated v0.7.10 HTTP contract.
var hubJob=Guid.NewGuid(); var hubService=Guid.NewGuid();
using(var hubHttp=new HubFailureMock(hubJob,hubService))
using(var remote=new GSdnt.Core.Remote.RemoteClient(new GSdnt.Core.Remote.ServerProfile{Url="https://hub.invalid",ApiKey="test"},Path.GetTempPath(),hubHttp)){
    var hubWorld=new ContentOperations(registry,new HubContentSource(remote,Guid.Empty,"idol"),backend);
    var hubTools=new ContentTools(hubWorld,true);
    var fail=await hubTools.ExecuteAsync("generate_and_place",genArgs.ToString(),frame,_=>{},default);
    Check(!(bool)fail["ok"]!&&(bool)fail["generation_completed"]!&&(string?)fail["stage"]=="download_verify"&&(string?)fail["content_id"]==hubJob.ToString(),"Hub completed then manifest failure preserves content ID");
    Check((string?)fail["diagnostic"]=="Unsupported manifest identity or model attributes."&&hubHttp.Posts==1&&registry.List().Length==0,"Manifest identity maintained; no POST retry");
}
// Auto mode selects the requested model and its own registered service.
using(var hubHttp=new HubFailureMock(hubJob,hubService,"gaussianart-animated"))
using(var remote=new GSdnt.Core.Remote.RemoteClient(new GSdnt.Core.Remote.ServerProfile{Url="https://hub.invalid",ApiKey="test"},Path.GetTempPath(),hubHttp)){
    var hubWorld=new ContentOperations(registry,new HubContentSource(remote,Guid.Empty,"auto"),backend);
    var autoTools=new ContentTools(hubWorld,true);
    genArgs["generator"]="unisharp";
    var rejected=await autoTools.ExecuteAsync("generate_and_place",genArgs.ToString(),frame,_=>{},default);
    Check(!(bool)rejected["ok"]!&&hubHttp.Posts==0,"Reject Scene generator before POST");
    genArgs["generator"]="gaussianart-animated";
    var fixedTools=new ContentTools(new ContentOperations(registry,new HubContentSource(remote,Guid.Empty,"idol"),backend),true);
    rejected=await fixedTools.ExecuteAsync("generate_and_place",genArgs.ToString(),frame,_=>{},default);
    Check(!(bool)rejected["ok"]!&&hubHttp.Posts==0,"Fixed host model cannot be overridden");
    var result=await autoTools.ExecuteAsync("generate_and_place",genArgs.ToString(),frame,_=>{},default);
    Check(!(bool)result["ok"]!&&(bool)result["generation_completed"]!&&hubHttp.Posts==1,"Animated generator selected and manifest validation preserved");
    Check(hubHttp.Form.Contains("model=gaussianart-animated")&&hubHttp.Form.Contains("prompt=")&&!hubHttp.Form.Contains("source_prompt=")&&!hubHttp.Form.Contains("refine_prompt="),"Art request contract");
}
var prefs=new DialogueSettings{Url="https://llm.invalid/v1",Model="example",Key="test-secret",Effort="auto"};
var prefFile=Path.Combine(Path.GetTempPath(),"aiworld-"+Guid.NewGuid().ToString("N"),"settings.json");
try{prefs.Save(prefFile);prefs.Model="updated";prefs.Save(prefFile);var loaded=DialogueSettings.LoadSaved(prefFile);Check(loaded.Key=="test-secret"&&loaded.Model=="updated","Settings roundtrip key and replace");if(OperatingSystem.IsLinux()){Check(File.GetUnixFileMode(prefFile)==(UnixFileMode.UserRead|UnixFileMode.UserWrite),"Private settings file");Check(File.GetUnixFileMode(Path.GetDirectoryName(prefFile)!)==(UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute),"Private settings directory");}prefs.Key="";prefs.Save(prefFile);Check(DialogueSettings.LoadSaved(prefFile).Key=="","Clear saved key");}
finally{Directory.Delete(Path.GetDirectoryName(prefFile)!,true);}
var unified=Path.Combine(Path.GetTempPath(),"aiworld-"+Guid.NewGuid().ToString("N"),"settings.json");
try{
    var legacy=Path.Combine(Path.GetDirectoryName(unified)!,"llm.json");Directory.CreateDirectory(Path.GetDirectoryName(unified)!);
    File.WriteAllText(legacy,"{\"Url\":\"https://llm.invalid/v1\",\"Model\":\"old\",\"Key\":\"old-key\",\"Effort\":\"low\"}");
    var both=ContentSettings.LoadSaved(unified);Check(both.Llm.Key=="old-key"&&both.Llm.Effort=="low","Legacy migration");
    both.Hub=new HubSettings{Url="https://hub.invalid",ApiKey="hub-key",Generator="auto"};
    Check(both.Hub.Profile().VerifyTls,"TLS default");
    both.Voice=new VoiceSettings{Url="wss://voice.invalid/v1/realtime",Model="voice-model",ApiKey="voice-key"};
    both.Save(unified);Check(!File.Exists(legacy),"Legacy removed after successful save");
    var loaded=ContentSettings.LoadSaved(unified);Check(loaded.Llm.Key=="old-key"&&loaded.Hub.ApiKey=="hub-key"&&loaded.Hub.VerifyTls&&loaded.Llm.VerifyTls,"Unified roundtrip");
    using(var settingsJson=JsonDocument.Parse(File.ReadAllText(unified))){Check(settingsJson.RootElement.GetProperty("llm").GetProperty("reasoningEffort").GetString()=="low"&&settingsJson.RootElement.GetProperty("hub").GetProperty("apiKey").GetString()=="hub-key","Unified JSON names");}
    Check(loaded.Voice.ApiKey=="voice-key"&&loaded.Voice.VerifyTls,"Voice settings roundtrip");
    Check(loaded.Voice.TranscriptionModel=="","Optional transcription model default");
    using(var voiceSettingsJson=JsonDocument.Parse(File.ReadAllText(unified))){var voice=voiceSettingsJson.RootElement.GetProperty("voice");Check(!voice.TryGetProperty("transcriptionModel",out _)&&!voice.TryGetProperty("gatewayExtensions",out _),"Omit blank model and obsolete extension flag");}
    // Preserve explicitly selected legacy model, ignore removed flag on load, and remove on save.
    var oldJson=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(unified));
    var oldVoice=(Newtonsoft.Json.Linq.JObject)oldJson["voice"]!;
    oldVoice["gatewayExtensions"]=false;oldVoice["transcriptionModel"]="whisper-1";
    File.WriteAllText(unified,oldJson.ToString());
    loaded=ContentSettings.LoadSaved(unified);Check(loaded.Voice.TranscriptionModel=="whisper-1"&&loaded.Voice.ApiKey=="voice-key","Legacy voice migration");
    loaded.Voice.TranscriptionModel="  custom-stt  ";loaded.Save(unified);
    using(var voiceSettingsJson=JsonDocument.Parse(File.ReadAllText(unified))){var voice=voiceSettingsJson.RootElement.GetProperty("voice");Check(voice.GetProperty("transcriptionModel").GetString()=="custom-stt"&&!voice.TryGetProperty("gatewayExtensions",out _),"Save explicit model without legacy flag");}
    loaded=ContentSettings.LoadSaved(unified);Check(loaded.Voice.TranscriptionModel=="custom-stt","Explicit model roundtrip");
    loaded.Voice.TranscriptionModel="  ";loaded.Save(unified);
    using(var voiceSettingsJson=JsonDocument.Parse(File.ReadAllText(unified)))Check(!voiceSettingsJson.RootElement.GetProperty("voice").TryGetProperty("transcriptionModel",out _),"Clear model override");
    oldVoice["transcriptionModel"]=Newtonsoft.Json.Linq.JValue.CreateNull();File.WriteAllText(unified,oldJson.ToString());
    loaded=ContentSettings.LoadSaved(unified);Check(loaded.Voice.TranscriptionModel=="","Legacy null model normalized");
    loaded.Voice.TranscriptionModel=new string('x',257);await Throws<ArgumentException>(()=>{loaded.Voice.Validate();return Task.CompletedTask;});
    loaded.Voice.TranscriptionModel="";
    var permit=new VoiceGenerationPermit();Check(permit.TryConsume()&&!permit.TryConsume(),"Single voice generation grant");permit.Arm();Check(permit.TryConsume(),"Explicit grant reset");
    loaded.Hub.ApiKey="";loaded.Save(unified);Check(ContentSettings.LoadSaved(unified).Hub.ApiKey=="","Clear Hub key");
    if(OperatingSystem.IsLinux())Check(File.GetUnixFileMode(unified)==(UnixFileMode.UserRead|UnixFileMode.UserWrite),"Unified private file");
}finally{Directory.Delete(Path.GetDirectoryName(unified)!,true);}
Console.WriteLine("PASS: AIWorld voice settings and generation grant");
Console.WriteLine("PASS: AIWorld unified settings, migration and Hub profile");
var transcript=new DialogueTranscript();for(int i=0;i<45;i++)transcript.Add("You",i.ToString());Check(transcript.Count==40&&transcript.At(0)=="You: 5","Bounded transcript");transcript.Clear();Check(transcript.Count==0,"Clear transcript");
using(var probe=new ContentDialogue(new ContentTools(world,false),"https://llm.invalid/v1","example","test",handler:new ProbeMock())){Check((await probe.TestConnectionAsync(default)).Contains("HTTP 200"),"Read-only probe");}
Console.WriteLine("PASS: AIWorld settings, transcript and read-only LLM probe");
Console.WriteLine("PASS: AIWorld generator selection and host restrictions");
Console.WriteLine("PASS: AIWorld partial generation result and recovery");
Console.WriteLine("PASS: AIWorld tool dispatch and mocked OpenAI dialogue");
Console.WriteLine("PASS: AIWorld frame queue and local fixture");
Console.WriteLine("PASS: AIWorld CPU registry, transforms, capacity, failure, cancellation, schemas (fake backend and Hub)");

sealed class FakeContent:IContentSource
{
    public TaskCompletionSource<PreparedContent>? Pending;
    public Task<ContentInfo[]> SearchContentAsync(string q,int offset,CancellationToken ct)=>Task.FromResult(Array.Empty<ContentInfo>());
    public Task<PreparedContent> DownloadAsync(Guid id,CancellationToken ct)=>Pending?.Task??Task.FromResult(new PreparedContent(id,"fake.spz",1));
    public Task<PreparedContent> GenerateAsync(string name,string prompt,Action<Guid> report,CancellationToken ct){var id=Guid.NewGuid();report(id);return DownloadAsync(id,ct);}
}
sealed class FakeBackend:IContentBackend
{
    public bool Fail; public HashSet<Guid> Installed=new();
    public Task InstallAsync(Guid id,PreparedContent model,CancellationToken ct){if(Fail)throw new InvalidOperationException("Fake failure");Installed.Add(id);return Task.CompletedTask;}
    public Task RemoveAsync(Guid id){Installed.Remove(id);return Task.CompletedTask;}
}

sealed class DialogueMock:System.Net.Http.HttpMessageHandler
{
    public int Calls;
    protected override async Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request,CancellationToken ct)
    {
        Calls++;
        var body=Newtonsoft.Json.Linq.JObject.Parse(await request.Content!.ReadAsStringAsync());
        if(Calls==2){var messages=(Newtonsoft.Json.Linq.JArray)body["messages"]!;var last=messages.Last!;
            if((string?)last["role"]!="tool"||(string?)last["tool_call_id"]!="call_1"||!(bool)Newtonsoft.Json.Linq.JObject.Parse((string)last["content"]!)["ok"]!)throw new Exception("Tool response missing");}
        var json=Calls==1?"{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":null,\"tool_calls\":[{\"id\":\"call_1\",\"type\":\"function\",\"function\":{\"name\":\"list_instances\",\"arguments\":\"{}\"}}]}}]}":"{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"Done\"}}]}";
        return new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new System.Net.Http.StringContent(json)};
    }
}

sealed class HubFailureMock(Guid job,Guid service,string model="idol"):System.Net.Http.HttpMessageHandler
{
    public int Posts; public string Form="";
    protected override async Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();var path=request.RequestUri!.AbsolutePath;
        object data;var status=System.Net.HttpStatusCode.OK;
        if(path=="/v1/generators")data=new{enabled=true,items=new[]{new{id=service,model=model,kind="object",input=model=="idol"?"image":"text",format=model=="gaussianart-animated"?"glb":"spz",available=true,mock=false,connection="online"}}};
        else if(path=="/v1/jobs"&&request.Method==System.Net.Http.HttpMethod.Post){Posts++;Form=await request.Content!.ReadAsStringAsync(ct);status=System.Net.HttpStatusCode.Accepted;data=new{id=job};}
        else if(path=="/v1/jobs/"+job)data=new{id=job,status="completed",phase="completed",result=new{id=job,kind="object",format=model=="gaussianart-animated"?"glb":"spz",gaussian_count=262144}};
        else if(path=="/v1/objects/"+job)data=new{manifest=new{schema="gaussiansplat.manifest.v1",id=Guid.Empty,kind="object",revision=1,name="Test",format=model=="gaussianart-animated"?"glb":"spz",animated=model=="gaussianart-animated",gaussian_count=262144}};
        else throw new Exception("Unexpected mock route");
        return new System.Net.Http.HttpResponseMessage(status){Content=new System.Net.Http.StringContent(System.Text.Json.JsonSerializer.Serialize(data))};
    }
}

sealed class ProbeMock:System.Net.Http.HttpMessageHandler
{
    protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request,CancellationToken ct)
    {
        if(request.Method!=System.Net.Http.HttpMethod.Get||request.RequestUri!.AbsolutePath!="/v1/models"||request.Headers.Authorization?.Parameter!="test")throw new Exception("Unexpected probe request");
        return Task.FromResult(new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK));
    }
}
