using GaussianAIWorld;
using System.Numerics;
using System.Text.Json;

static void Check(bool value,string message) { if(!value)throw new Exception(message); }
static async Task Throws<T>(Func<Task> action) where T:Exception
{ try { await action(); } catch(T) { return; } throw new Exception("Expected "+typeof(T).Name); }
var registry=new WorldRegistry(2);
var source=new FakeContent(); var backend=new FakeBackend(); var world=new WorldOperations(registry,source,backend);
var id=Guid.NewGuid();
var frame=new UserFrame(new Vector3(2,0,3),Vector3.UnitX);
Check(Vector3.Distance(frame.Resolve(new Vector3(1,2,3)),new Vector3(5,2,2))<1e-5f,"User relative coordinates");
var a=await world.SummonAsync(id,"A",Vector3.Zero);
var b=await world.SummonAsync(id,"B",Vector3.One);
Check(a.InstanceId!=b.InstanceId&&a.ContentId==b.ContentId,"Independent instances");
await Throws<InvalidOperationException>(()=>world.SummonAsync(id,"C",Vector3.Zero));
world.Move(a.InstanceId,Vector3.UnitX); world.Rotate(a.InstanceId,new Vector3(0,90,0)); world.Scale(a.InstanceId,2);
Check(registry.Get(a.InstanceId).Scale==2&&registry.Get(b.InstanceId).Scale==1,"Independent transform");
Check(Vector3.Distance(Vector3.Transform(Vector3.UnitZ,registry.Get(a.InstanceId).Orientation),Vector3.UnitX)<1e-5f,"Yaw convention");
await Throws<ArgumentOutOfRangeException>(()=>{world.Scale(a.InstanceId,float.NaN);return Task.CompletedTask;});
Check(await world.RemoveAsync(a.InstanceId)&&!await world.RemoveAsync(a.InstanceId),"Idempotent removal");
await world.RemoveAsync(b.InstanceId);
source.Pending=new TaskCompletionSource<PreparedObject>(TaskCreationOptions.RunContinuationsAsynchronously);
var pending=world.SummonAsync(id,"Pending",Vector3.Zero);
var loading=registry.List().Single(); Check(loading.State==ObjectState.Loading,"Loading snapshot");
await world.RemoveAsync(loading.InstanceId); source.Pending.SetResult(new PreparedObject(id,"fake.spz",1));
await Throws<OperationCanceledException>(()=>pending);
Check(registry.List().Length==0&&!backend.Installed.Contains(loading.InstanceId),"No resurrection");
source.Pending=null; backend.Fail=true;
await Throws<InvalidOperationException>(()=>world.SummonAsync(id,"Fail",Vector3.Zero));
Check(registry.List().Length==0,"Failure rollback"); backend.Fail=false;
using(var cts=new CancellationTokenSource()){cts.Cancel();await Throws<OperationCanceledException>(()=>world.SummonAsync(id,"Cancelled",Vector3.Zero,ct:cts.Token));}
Check(registry.List().Length==0,"Cancelled rollback");
Guid job=Guid.Empty;
var generated=await world.GenerateAndSummonAsync("New","red dragon",Vector3.Zero,x=>job=x);
Check(job!=Guid.Empty&&generated.ContentId==job&&generated.State==ObjectState.Ready,"Generation identity");
await world.RemoveAsync(generated.InstanceId);
using var json=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"functions.json")));
var names=json.RootElement.EnumerateArray().Select(x=>x.GetProperty("function").GetProperty("name").GetString()).ToHashSet();
Check(names.SetEquals(new[]{"generate_and_summon","search_objects","summon_object","list_objects","move_object","rotate_object","scale_object","remove_object"}),"Eight tool schemas");
var queue=new FrameQueue();int ran=0;
var first=queue.Post(()=>{ran++;return Task.CompletedTask;});
var second=queue.Post(()=>{ran++;return Task.CompletedTask;});
Check(ran==0&&!first.IsCompleted,"Deferred frame dispatch");
queue.Pump();await first;Check(ran==1&&!second.IsCompleted,"Bounded frame dispatch");
queue.Stop();await Throws<OperationCanceledException>(()=>second);
await Throws<OperationCanceledException>(()=>queue.Post(()=>Task.CompletedTask));
Check(ran==1,"Stopped queue does not run work");
var local=new LocalWorldContent("robot.glb");
Check((await local.SearchAsync("robot",0,default)).Single().Id==LocalWorldContent.RobotId,"Local fixture search");
await Throws<NotSupportedException>(()=>local.GenerateAsync("x","x",_=>{},default));
Console.WriteLine("PASS: AIWorld frame queue and local fixture");
Console.WriteLine("PASS: AIWorld CPU registry, transforms, capacity, failure, cancellation, schemas (fake backend and Hub)");

sealed class FakeContent:IWorldContent
{
    public TaskCompletionSource<PreparedObject>? Pending;
    public Task<ContentObject[]> SearchAsync(string q,int offset,CancellationToken ct)=>Task.FromResult(Array.Empty<ContentObject>());
    public Task<PreparedObject> DownloadAsync(Guid id,CancellationToken ct)=>Pending?.Task??Task.FromResult(new PreparedObject(id,"fake.spz",1));
    public Task<PreparedObject> GenerateAsync(string name,string prompt,Action<Guid> report,CancellationToken ct){var id=Guid.NewGuid();report(id);return DownloadAsync(id,ct);}
}
sealed class FakeBackend:IWorldBackend
{
    public bool Fail; public HashSet<Guid> Installed=new();
    public Task InstallAsync(Guid id,PreparedObject model,CancellationToken ct){if(Fail)throw new InvalidOperationException("Fake failure");Installed.Add(id);return Task.CompletedTask;}
    public Task RemoveAsync(Guid id){Installed.Remove(id);return Task.CompletedTask;}
}
