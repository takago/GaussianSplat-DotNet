using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GaussianSplat.Core.Remote;

namespace GaussianAIWorld;

// The host chooses a generator and supplies a trusted RemoteClient. Neither is LLM-controlled.
// The host owns the client and must keep it alive until all operations finish.
public sealed class HubWorldContent : IWorldContent, IWorldGeneratorSelection
{
    readonly HubObjects objects; readonly Guid service; readonly string model;
    readonly Action<string> report;
    public HubWorldContent(RemoteClient remote,Guid serviceId,string model,Action<string>? report=null)
    { objects=new HubObjects(remote); service=serviceId; this.model=model; if(!new[]{"auto","idol","gaussianart-static","gaussianart-animated"}.Contains(model))throw new ArgumentException("Unsupported World generator model."); this.report=report??(_=>{}); }
    public async Task<ContentObject[]> SearchAsync(string query,int offset,CancellationToken ct)
    {
        var page=await objects.ListAsync(query,offset,ct).ConfigureAwait(false);
        return page.Items.Select(x=>new ContentObject(x.Id,x.Name)).ToArray();
    }
    static PreparedObject Prepared(RemoteDownload file)=>new PreparedObject(file.Manifest.Id,file.Path,file.Manifest.GaussianCount);
    public async Task<PreparedObject> DownloadAsync(Guid contentId,CancellationToken ct)
    {
        report("Downloading verified Object "+contentId);
        try { return Prepared(await objects.DownloadAsync(contentId,ct).ConfigureAwait(false)); }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(Exception e){throw Failure("download_verify",e,null,contentId);}
    }
    WorldStageException Failure(string stage,Exception e,Guid? job,Guid? content)
    {
        // Hub's diagnostic helper deliberately redacts arbitrary upstream text.
        string detail=HubGeneration.DescribeFailure(e);
        // Only known, locally authored validation messages are safe to disclose.
        if(e is System.IO.InvalidDataException && e.Message is ("Signed content needs a trusted public key." or "Signature required." or "Invalid manifest signature." or "Unexpected signature algorithm or key." or "Envelope differs from signed manifest." or "Unsupported manifest identity or model attributes." or "Unsupported model coordinate system." or "Unsupported SPZ coordinate system." or "Invalid asset descriptor." or "Asset SHA-256 mismatch." or "Cached asset set is damaged; remove its cache directory and retry." or "Content changed; refresh the catalogue." or "Content-Length differs from manifest." or "Hub Object does not satisfy the signature policy." or "Job result format differs from manifest.")) detail=e.Message;
        if(e is InvalidOperationException && e.Message is ("Select exactly one available generator with --service." or "Select an available Object generator."))detail=e.Message;
        report(stage+": "+detail+"; job="+job+"; content="+content);
        return new WorldStageException(stage,e,job,content,detail);
    }
    // Auto permits three known Object generators, never arbitrary service URLs or IDs.
    public string[] AllowedModels => model=="auto" ? new[]{"idol","gaussianart-static","gaussianart-animated"} : new[]{model};
    public Task<PreparedObject> GenerateAsync(string name,string prompt,Action<Guid> jobStarted,CancellationToken ct)
        =>GenerateAsync(name,prompt,model=="auto"?"idol":model,jobStarted,ct);
    public async Task<PreparedObject> GenerateAsync(string name,string prompt,string requestedModel,Action<Guid> jobStarted,CancellationToken ct)
    {
        if(!AllowedModels.Contains(requestedModel))throw new ArgumentException("Generator not allowed by host.");
        string model=requestedModel;
        string stage="resolve_generator"; Guid? job=null, content=null;
        try {
            var selected=service;
            if(selected==Guid.Empty){
                var candidates=(await objects.Jobs.Choices(ct).ConfigureAwait(false)).Where(x=>x.Supported&&x.Available&&x.Kind=="object"&&x.Model==model&&!x.Mock).ToArray();
                if(candidates.Length!=1)throw new InvalidOperationException("Select exactly one available generator with --service.");
                selected=candidates[0].Id;
            }
            report("Resolving generator: "+model+" / "+selected);
            var choice=await objects.Jobs.ResolveAsync(selected,model,ct,report).ConfigureAwait(false);
            if(!choice.Supported||!choice.Available||choice.Kind!="object"||choice.Mock)throw new InvalidOperationException("Select an available Object generator.");
            stage="submit_job";
            var id=await objects.Jobs.Submit(choice,name+"_"+Guid.NewGuid().ToString("N"),prompt,ct).ConfigureAwait(false);
            job=id; jobStarted(id); report("Job accepted: "+id);
            stage="wait_job";
            var result=await objects.Jobs.Wait(id,report,ct).ConfigureAwait(false);
            if(result.Kind!="object"||result.Format!=choice.Format)throw new System.IO.InvalidDataException("Unexpected job result kind or format.");
            content=result.Id; report("Generation completed: "+content);
            stage="download_verify";
            var file=await objects.DownloadAsync(result.Id,ct,expectedFormat:result.Format).ConfigureAwait(false);
            report("Verified Object downloaded: "+content);
            return Prepared(file);
        }catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(Exception e){throw Failure(stage,e,job,content);}
    }
}
