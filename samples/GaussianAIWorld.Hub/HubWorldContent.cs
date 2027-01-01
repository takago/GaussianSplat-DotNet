using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GaussianSplat.Core.Remote;

namespace GaussianAIWorld;

// The host chooses a generator and supplies a trusted RemoteClient. Neither is LLM-controlled.
// The host owns the client and must keep it alive until all operations finish.
public sealed class HubWorldContent : IWorldContent
{
    readonly HubObjects objects; readonly Guid service; readonly string model;
    readonly Action<string> report;
    public HubWorldContent(RemoteClient remote,Guid serviceId,string model,Action<string>? report=null)
    { objects=new HubObjects(remote); service=serviceId; this.model=model; this.report=report??(_=>{}); }
    public async Task<ContentObject[]> SearchAsync(string query,int offset,CancellationToken ct)
    {
        var page=await objects.ListAsync(query,offset,ct).ConfigureAwait(false);
        return page.Items.Select(x=>new ContentObject(x.Id,x.Name)).ToArray();
    }
    static PreparedObject Prepared(RemoteDownload file)=>new PreparedObject(file.Manifest.Id,file.Path,file.Manifest.GaussianCount);
    public async Task<PreparedObject> DownloadAsync(Guid contentId,CancellationToken ct)
        =>Prepared(await objects.DownloadAsync(contentId,ct).ConfigureAwait(false));
    public async Task<PreparedObject> GenerateAsync(string name,string prompt,Action<Guid> jobStarted,CancellationToken ct)
    {
        var choice=await objects.Jobs.ResolveAsync(service,model,ct,report).ConfigureAwait(false);
        if(!choice.Supported||!choice.Available||choice.Kind!="object")throw new InvalidOperationException("Select an available Object generator.");
        // Unique catalogue name; Submit omits refine_prompt and never retries POST.
        var uniqueName=name+"_"+Guid.NewGuid().ToString("N");
        var id=await objects.Jobs.Submit(choice,uniqueName,prompt,ct).ConfigureAwait(false);
        jobStarted(id);
        return Prepared(await objects.WaitAsync(id,report,ct,expectedFormat:choice.Format).ConfigureAwait(false));
    }
}
