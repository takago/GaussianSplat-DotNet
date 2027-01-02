using System;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace GSdnt.ContentRuntime;

public sealed class ContentInfo
{
    public Guid Id {get;} public string Name {get;}
    public ContentInfo(Guid id,string name) { Id=id; Name=name; }
}
public sealed class PreparedContent
{
    public Guid ContentId {get;} public string Path {get;} public int GaussianCount {get;}
    public PreparedContent(Guid id,string path,int count) { ContentId=id; Path=path; GaussianCount=count; }
}
public interface IContentSource
{
    Task<ContentInfo[]> SearchContentAsync(string query,int offset,CancellationToken ct);
    Task<PreparedContent> DownloadAsync(Guid contentId,CancellationToken ct);
    Task<PreparedContent> GenerateAsync(string name,string prompt,Action<Guid> jobStarted,CancellationToken ct);
}
// Optional capability: the host still owns the allowed generator/service policy.
public interface IContentGeneratorSelection
{
    string[] AllowedModels {get;}
    Task<PreparedContent> GenerateAsync(string name,string prompt,string model,Action<Guid> jobStarted,CancellationToken ct);
}
// Install is a frame-thread dispatch contract, not direct GPU access from the worker.
// Implementations must discard provisional resources on cancellation/failure.
public interface IContentBackend
{
    Task InstallAsync(Guid instanceId,PreparedContent content,CancellationToken ct);
    // Remove must be idempotent and invalidate any in-flight installation for this ID.
    Task RemoveAsync(Guid instanceId);
}
// Public diagnostics contain only authored stage labels and IDs, never URLs, keys or raw provider text.
public sealed class ContentStageException : InvalidOperationException
{
    public string Stage {get;}
    public Guid? JobId {get;}
    public Guid? ContentId {get;}
    public string Diagnostic {get;}
    public ContentStageException(string stage, Exception inner, Guid? jobId=null, Guid? contentId=null, string? diagnostic=null)
        : base(stage+": "+(diagnostic??inner.GetType().Name),inner) { Stage=stage; JobId=jobId; ContentId=contentId; Diagnostic=diagnostic??inner.GetType().Name; }
}
public sealed class ContentOperations
{
    readonly IContentSource content; readonly IContentBackend backend;
    public InstanceRegistry Registry {get;}
    public ContentOperations(InstanceRegistry registry,IContentSource content,IContentBackend backend)
    { Registry=registry??throw new ArgumentNullException(nameof(registry)); this.content=content??throw new ArgumentNullException(nameof(content)); this.backend=backend??throw new ArgumentNullException(nameof(backend)); }
    public Task<ContentInfo[]> SearchContentAsync(string query,int offset,CancellationToken ct=default)
    { if(query==null||query.Length>200||offset<0) throw new ArgumentException("Invalid search."); return content.SearchContentAsync(query,offset,ct); }
    public Task<ContentInstance> PlaceAsync(Guid contentId,string name,Vector3 position,float scale=1,CancellationToken ct=default)
    { if(contentId==Guid.Empty) throw new ArgumentException("Empty content UUID."); return RunAsync(Registry.Reserve(contentId,name,position,scale), token=>content.DownloadAsync(contentId,token),ct); }
    public Task<ContentInstance> GenerateAndPlaceAsync(string name,string prompt,Vector3 position,Action<Guid> jobStarted,float scale=1,CancellationToken ct=default)
    { if(string.IsNullOrWhiteSpace(prompt)||prompt.Length>4000) throw new ArgumentException("Invalid prompt."); if(jobStarted==null)throw new ArgumentNullException(nameof(jobStarted)); return RunAsync(Registry.Reserve(null,name,position,scale),token=>content.GenerateAsync(name,prompt,jobStarted,token),ct); }
    // For ordinary C# callers, no tool schema, dialogue or generation callback is needed.
    public Task<ContentInstance> GenerateAndPlaceAsync(string name,string prompt,Vector3 position,float scale=1,CancellationToken ct=default)
        =>GenerateAndPlaceAsync(name,prompt,position,_=>{},scale,ct);
    public string[] AllowedGeneratorModels => (content as IContentGeneratorSelection)?.AllowedModels ?? Array.Empty<string>();
    public Task<ContentInstance> GenerateAndPlaceWithModelAsync(string name,string prompt,string model,Vector3 position,Action<Guid> jobStarted,float scale=1,CancellationToken ct=default)
    {
        if(!(content is IContentGeneratorSelection selection)||!Array.Exists(selection.AllowedModels,x=>x==model))throw new ArgumentException("Generator not allowed by host.");
        if(string.IsNullOrWhiteSpace(prompt)||prompt.Length>4000||jobStarted==null)throw new ArgumentException("Invalid generation request.");
        return RunAsync(Registry.Reserve(null,name,position,scale),token=>selection.GenerateAsync(name,prompt,model,jobStarted,token),ct);
    }
    async Task<ContentInstance> RunAsync(ContentInstance item,Func<CancellationToken,Task<PreparedContent>> prepare,CancellationToken ct)
    {
        PreparedContent? model=null;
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
            catch(Exception cleanup) { System.Diagnostics.Trace.WriteLine("Content cleanup: "+cleanup.GetType().Name); }
            if(e is OperationCanceledException || e is ContentStageException)throw;
            // Keep the original exception type for direct callers of the legacy fake/local prepare path.
            if(model==null)throw;
            string? detail=e.Message is ("Source count mismatch." or "GLB exceeds budget." or "Content identity mismatch.")?e.Message:null;
            throw new ContentStageException(stage,e,contentId:model.ContentId,diagnostic:detail);
        }
    }
    public ContentInstance[] ListInstances()=>Registry.List();
    public ContentInstance MoveInstance(Guid id,Vector3 absolute)=>Registry.Move(id,absolute);
    public ContentInstance RotateInstance(Guid id,Vector3 degrees)=>Registry.Rotate(id,degrees);
    public ContentInstance ScaleInstance(Guid id,float multiplier)=>Registry.Scale(id,multiplier);
    public async Task<bool> RemoveInstanceAsync(Guid id) { if(!Registry.Remove(id))return false; await backend.RemoveAsync(id).ConfigureAwait(false); return true; }
}
