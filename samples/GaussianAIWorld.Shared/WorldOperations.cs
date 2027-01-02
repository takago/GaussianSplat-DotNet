using System;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace GSdnt.WorldRuntime;

public sealed class ContentObject
{
    public Guid Id {get;} public string Name {get;}
    public ContentObject(Guid id,string name) { Id=id; Name=name; }
}
public sealed class PreparedObject
{
    public Guid ContentId {get;} public string Path {get;} public int GaussianCount {get;}
    public PreparedObject(Guid id,string path,int count) { ContentId=id; Path=path; GaussianCount=count; }
}
public interface IWorldContent
{
    Task<ContentObject[]> SearchAsync(string query,int offset,CancellationToken ct);
    Task<PreparedObject> DownloadAsync(Guid contentId,CancellationToken ct);
    Task<PreparedObject> GenerateAsync(string name,string prompt,Action<Guid> jobStarted,CancellationToken ct);
}
// Optional capability: the host still owns the allowed generator/service policy.
public interface IWorldGeneratorSelection
{
    string[] AllowedModels {get;}
    Task<PreparedObject> GenerateAsync(string name,string prompt,string model,Action<Guid> jobStarted,CancellationToken ct);
}
// Install is a frame-thread dispatch contract, not direct GPU access from the worker.
// Implementations must discard provisional resources on cancellation/failure.
public interface IWorldBackend
{
    Task InstallAsync(Guid instanceId,PreparedObject content,CancellationToken ct);
    // Remove must be idempotent and invalidate any in-flight installation for this ID.
    Task RemoveAsync(Guid instanceId);
}
// Public diagnostics contain only authored stage labels and IDs, never URLs, keys or raw provider text.
public sealed class WorldStageException : InvalidOperationException
{
    public string Stage {get;}
    public Guid? JobId {get;}
    public Guid? ContentId {get;}
    public string Diagnostic {get;}
    public WorldStageException(string stage, Exception inner, Guid? jobId=null, Guid? contentId=null, string? diagnostic=null)
        : base(stage+": "+(diagnostic??inner.GetType().Name),inner) { Stage=stage; JobId=jobId; ContentId=contentId; Diagnostic=diagnostic??inner.GetType().Name; }
}
public sealed class WorldOperations
{
    readonly IWorldContent content; readonly IWorldBackend backend;
    public WorldRegistry Registry {get;}
    public WorldOperations(WorldRegistry registry,IWorldContent content,IWorldBackend backend)
    { Registry=registry??throw new ArgumentNullException(nameof(registry)); this.content=content??throw new ArgumentNullException(nameof(content)); this.backend=backend??throw new ArgumentNullException(nameof(backend)); }
    public Task<ContentObject[]> SearchAsync(string query,int offset,CancellationToken ct=default)
    { if(query==null||query.Length>200||offset<0) throw new ArgumentException("Invalid search."); return content.SearchAsync(query,offset,ct); }
    public Task<WorldObject> SummonAsync(Guid contentId,string name,Vector3 position,float scale=1,CancellationToken ct=default)
    { if(contentId==Guid.Empty) throw new ArgumentException("Empty content UUID."); return RunAsync(Registry.Reserve(contentId,name,position,scale), token=>content.DownloadAsync(contentId,token),ct); }
    public Task<WorldObject> GenerateAndSummonAsync(string name,string prompt,Vector3 position,Action<Guid> jobStarted,float scale=1,CancellationToken ct=default)
    { if(string.IsNullOrWhiteSpace(prompt)||prompt.Length>4000) throw new ArgumentException("Invalid prompt."); if(jobStarted==null)throw new ArgumentNullException(nameof(jobStarted)); return RunAsync(Registry.Reserve(null,name,position,scale),token=>content.GenerateAsync(name,prompt,jobStarted,token),ct); }
    // For ordinary C# callers, no tool schema, dialogue or generation callback is needed.
    public Task<WorldObject> GenerateAndSummonAsync(string name,string prompt,Vector3 position,float scale=1,CancellationToken ct=default)
        =>GenerateAndSummonAsync(name,prompt,position,_=>{},scale,ct);
    public string[] AllowedGeneratorModels => (content as IWorldGeneratorSelection)?.AllowedModels ?? Array.Empty<string>();
    public Task<WorldObject> GenerateWithModelAsync(string name,string prompt,string model,Vector3 position,Action<Guid> jobStarted,float scale=1,CancellationToken ct=default)
    {
        if(!(content is IWorldGeneratorSelection selection)||!Array.Exists(selection.AllowedModels,x=>x==model))throw new ArgumentException("Generator not allowed by host.");
        if(string.IsNullOrWhiteSpace(prompt)||prompt.Length>4000||jobStarted==null)throw new ArgumentException("Invalid generation request.");
        return RunAsync(Registry.Reserve(null,name,position,scale),token=>selection.GenerateAsync(name,prompt,model,jobStarted,token),ct);
    }
    async Task<WorldObject> RunAsync(WorldObject item,Func<CancellationToken,Task<PreparedObject>> prepare,CancellationToken ct)
    {
        PreparedObject? model=null;
        string stage="prepare_content";
        try {
            ct.ThrowIfCancellationRequested();
            model=await Task.Run(()=>prepare(ct),ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if(model.ContentId==Guid.Empty||(item.ContentId.HasValue&&item.ContentId.Value!=model.ContentId))throw new InvalidOperationException("Content identity mismatch.");
            if(!Array.Exists(Registry.List(),x=>x.InstanceId==item.InstanceId))throw new OperationCanceledException("Instance removed.");
            stage="install_renderer";
            await backend.InstallAsync(item.InstanceId,model,ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            stage="register_instance";
            if(!Registry.TryComplete(item.InstanceId,model.ContentId,out var ready))throw new OperationCanceledException("Instance removed.");
            return ready!;
        } catch(Exception e) {
            Registry.Abandon(item.InstanceId);
            try { await backend.RemoveAsync(item.InstanceId).ConfigureAwait(false); }
            catch(OperationCanceledException) { /* host is stopping; it owns final renderer cleanup */ }
            catch(Exception cleanup) { System.Diagnostics.Trace.WriteLine("World cleanup: "+cleanup.GetType().Name); }
            if(e is OperationCanceledException || e is WorldStageException)throw;
            // Keep the original exception type for direct callers of the legacy fake/local prepare path.
            if(model==null)throw;
            string? detail=e.Message is ("Source count mismatch." or "GLB exceeds budget." or "Content identity mismatch.")?e.Message:null;
            throw new WorldStageException(stage,e,contentId:model.ContentId,diagnostic:detail);
        }
    }
    public WorldObject[] ListObjects()=>Registry.List();
    public WorldObject Move(Guid id,Vector3 absolute)=>Registry.Move(id,absolute);
    public WorldObject Rotate(Guid id,Vector3 degrees)=>Registry.Rotate(id,degrees);
    public WorldObject Scale(Guid id,float multiplier)=>Registry.Scale(id,multiplier);
    public async Task<bool> RemoveAsync(Guid id) { if(!Registry.Remove(id))return false; await backend.RemoveAsync(id).ConfigureAwait(false); return true; }
}
