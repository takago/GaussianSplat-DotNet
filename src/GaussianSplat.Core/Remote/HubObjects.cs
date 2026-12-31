namespace GaussianSplat.Core.Remote;

/// <summary>Shared object-only convenience API. Does not own the RemoteClient.</summary>
public sealed class HubObjects {
    private readonly RemoteClient remote;
    public HubGeneration Jobs {get;}
    public HubObjects(RemoteClient remote) {
        this.remote=remote??throw new ArgumentNullException(nameof(remote));Jobs=new HubGeneration(remote);
    }
    public Task<RemotePage> ListAsync(string query="",int offset=0,CancellationToken ct=default)=>remote.ListAsync("object",query,offset,ct);
    public async Task<RemoteDownload> DownloadAsync(Guid id,CancellationToken ct=default,Action<RemoteProgress>? progress=null,string? expectedFormat=null) {
        var manifest=await remote.DetailAsync("object",id,ct).ConfigureAwait(false);
        if(!remote.AcceptsManifestTrust(manifest.Trust))throw new InvalidDataException("Hub Object does not satisfy the signature policy.");
        if(expectedFormat!=null&&manifest.Format!=expectedFormat)throw new InvalidDataException("Job result format differs from manifest.");
        var file=await remote.DownloadAsync(manifest,progress,ct).ConfigureAwait(false);
        if(!remote.AcceptsManifestTrust(file.Manifest.Trust))throw new InvalidDataException("Signature policy not satisfied after re-fetch.");
        return file;
    }
    public async Task<RemoteDownload> WaitAsync(Guid jobId,Action<string> report,CancellationToken ct=default,Action<RemoteProgress>? progress=null,string? expectedFormat=null) {
        var result=await Jobs.Wait(jobId,report,ct).ConfigureAwait(false);
        if(result.Kind!="object"||expectedFormat!=null&&result.Format!=expectedFormat)throw new InvalidDataException("Expected Object generation result.");
        return await DownloadAsync(result.Id,ct,progress,result.Format).ConfigureAwait(false);
    }
}
