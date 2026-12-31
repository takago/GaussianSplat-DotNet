using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
#if GAUSSIANSPLAT_UNITY_GLB
using GaussianSplat.Unity.Compatibility;
using JsonException=Newtonsoft.Json.JsonException;
#else
using System.Text.Json;
#endif

namespace GaussianSplat.Core.Remote;

public sealed record RemotePage(RemoteManifest[] Items,int Total,int Offset,int Rejected);
public sealed record RemoteProgress(long Received,long Total,string Phase);
public sealed record RemoteDownload(string Path,RemoteManifest Manifest,bool Cached);

public sealed class RemoteClient : IDisposable
{
    private readonly ServerProfile profile;
    private readonly HttpClient http;
    private readonly string root;
    public const int PageSize=6;
    public RemoteClient(ServerProfile profile,string cacheRoot,HttpMessageHandler? testHandler=null)
    {
        this.profile=profile;var uri=profile.BaseUri();root=Path.Combine(Path.GetFullPath(cacheRoot),profile.Identity());
        var handler=testHandler??CreateHandler(profile);
        http=new HttpClient(handler){BaseAddress=uri,Timeout=Timeout.InfiniteTimeSpan};
        if(profile.ApiKey.Length>0)http.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",profile.ApiKey);
    }
    // Per-client opt-in only. Never change the process-wide TLS policy. The
    // handler retains the fixed origin/no-redirect policy in both modes.
    private static HttpClientHandler CreateHandler(ServerProfile profile)
    {
        var handler=new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.None};
        try
        {
            // Leave the handler's default certificate and hostname validation intact:
            // the runtime uses the platform trust store; no Hub-specific CA is imported.
            if(!profile.VerifyTls)
                handler.ServerCertificateCustomValidationCallback=(_,_,_,_)=>true;
            return handler;
        }
        catch { handler.Dispose();throw; } // unsupported runtime: fail, never silently fall back
    }
    public void Dispose()=>http.Dispose();
    internal bool AcceptsManifestTrust(string trust)=>profile.AcceptsManifestTrust(trust);
    private static string Collection(string kind)=>kind switch{"scene"=>"scenes","object"=>"objects",_=>throw new ArgumentException("Invalid collection.")};
    private static string Route(string kind,Guid id)=>"v1/"+Collection(kind)+"/"+id.ToString("D");
    private async Task<HttpResponseMessage> Get(string route,CancellationToken ct,HttpContent? body=null,HttpStatusCode? expected=null)
    {
        using var request=new HttpRequestMessage(body==null?HttpMethod.Get:HttpMethod.Post,route){Content=body};
        var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct).ConfigureAwait(false);
        if(response.StatusCode!=(expected??(body==null?HttpStatusCode.OK:HttpStatusCode.Accepted))){int code=(int)response.StatusCode;response.Dispose();throw new HubHttpException(code);}
        if(response.Content.Headers.ContentEncoding.Count!=0){response.Dispose();throw new InvalidDataException("Encoded HTTP response is not supported.");}
        return response;
    }
    private static async Task CopyBounded(Stream src,Stream dst,long cap,long? exact,Action<int>? progress,CancellationToken ct,RemoteHash.Hasher? hash=null)
    {
        byte[] buffer=new byte[65536];long size=0;
        while(true){int n=await src.ReadAsync(buffer.AsMemory(),ct).ConfigureAwait(false);if(n==0)break;size+=n;if(size>cap)throw new InvalidDataException("Response exceeds size limit.");hash?.AppendData(buffer,0,n);await dst.WriteAsync(buffer.AsMemory(0,n),ct).ConfigureAwait(false);progress?.Invoke(n);}
        if(exact.HasValue&&size!=exact)throw new InvalidDataException("Response length mismatch.");
    }
    internal async Task<JsonDocument> Json(string route,CancellationToken ct,HttpContent? body=null,HttpStatusCode? expected=null)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(30));var token=timeout.Token;
        using var r=await Get(route,token,body,expected).ConfigureAwait(false);const int cap=1024*1024;if(r.Content.Headers.ContentLength>cap)throw new InvalidDataException("JSON response too large.");
        using var abort=token.Register(()=>r.Dispose());using var stream=await OpenStream(r,token).ConfigureAwait(false);using var output=new MemoryStream();await CopyBounded(stream,output,cap,null,null,token).ConfigureAwait(false);return JsonDocument.Parse(output.ToArray());
    }
    public async Task<string> TestConnectionAsync(CancellationToken ct=default)
    {
        using var doc=await Json("v1/info",ct).ConfigureAwait(false);var x=doc.RootElement;RemoteManifest.Unique(x);
        string version=x.GetProperty("version").GetString()??"?";bool signing=x.GetProperty("signing").GetBoolean();
        if(profile.Signature==SignaturePolicy.Required&&(!signing||x.GetProperty("kid").GetString()!=profile.Fingerprint()))throw new InvalidDataException("Server signing key does not match the profile.");
        return "Server "+version+" | signing "+(signing?"ON":"OFF");
    }
    public async Task<RemotePage> ListAsync(string kind,string query="",int offset=0,CancellationToken ct=default)
    {
        if(query.Length>200||offset<0||offset>1_000_000)throw new ArgumentOutOfRangeException();
        using var doc=await Json($"v1/{Collection(kind)}?limit={PageSize}&offset={offset}&q={Uri.EscapeDataString(query)}",ct).ConfigureAwait(false);
        var x=doc.RootElement;RemoteManifest.Unique(x);int total=x.GetProperty("total").GetInt32();if(total<0||x.GetProperty("offset").GetInt32()!=offset)throw new InvalidDataException("Invalid list pagination.");
        var entries=x.GetProperty("items");if(entries.GetArrayLength()>PageSize)throw new InvalidDataException("Too many results.");
        var items=new List<RemoteManifest>();int rejected=0;
        foreach(var e in entries.EnumerateArray())try{items.Add(RemoteManifest.Parse(e,profile,kind));}catch(Exception ex) when(ex is InvalidDataException or JsonException or FormatException or CryptographicException or KeyNotFoundException or InvalidOperationException or ArgumentException or OverflowException){rejected++;}
        return new(items.ToArray(),total,offset,rejected);
    }
    public async Task<RemoteManifest> DetailAsync(string kind,Guid id,CancellationToken ct=default)
    {using var d=await Json(Route(kind,id),ct).ConfigureAwait(false);return RemoteManifest.Parse(d.RootElement,profile,kind,id);}
    private static async Task<bool> CheckFile(string path,RemoteAsset asset,CancellationToken ct)
    {
        if(!File.Exists(path)||new FileInfo(path).Length!=asset.Bytes)return false;
        using var f=File.OpenRead(path);return RemoteHash.Hex(await RemoteHash.FileBytes(f,ct).ConfigureAwait(false))==asset.Sha256;
    }
    private async Task Asset(string route,RemoteAsset asset,string path,Action<int>? progress,CancellationToken ct)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromMinutes(10));var token=timeout.Token;
        using var r=await Get(route+"/"+asset.Role,token).ConfigureAwait(false);
        if(r.Content.Headers.ContentLength is long n&&n!=asset.Bytes)throw new InvalidDataException("Content-Length differs from manifest.");
        using var abort=token.Register(()=>r.Dispose());using var input=await OpenStream(r,token).ConfigureAwait(false);using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true);using var hash=new RemoteHash.Hasher();
        await CopyBounded(input,output,asset.Bytes,asset.Bytes,progress,token,hash).ConfigureAwait(false);
        if(RemoteHash.Hex(hash.GetHashAndReset())!=asset.Sha256)throw new InvalidDataException("Asset SHA-256 mismatch.");
        await output.FlushAsync(token).ConfigureAwait(false);
    }
    private string CacheDirectory(RemoteManifest m)=>Path.Combine(root,m.Kind,m.Id.ToString("D"),m.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture)+"-"+m.Digest);
    private static async Task<bool> CheckDirectory(string dir,RemoteManifest m,CancellationToken ct)
    {
        if(!Directory.Exists(dir))return false;
        foreach(var a in m.Assets)if(!await CheckFile(Path.Combine(dir,a.Filename),a,ct).ConfigureAwait(false))return false;
        // No unexpected camera sidecars or files can be admitted into a verified asset set.
        return Directory.EnumerateFileSystemEntries(dir).Select(Path.GetFileName).ToHashSet(StringComparer.Ordinal).SetEquals(m.Assets.Select(a=>a.Filename));
    }
    public async Task<RemoteDownload> DownloadAsync(RemoteManifest listed,Action<RemoteProgress>? progress=null,CancellationToken ct=default)
    {
        // Re-fetch and verify; never follow a filename or URL supplied by the server.
        var m=await DetailAsync(listed.Kind,listed.Id,ct).ConfigureAwait(false);
        if(m.Revision!=listed.Revision||m.Digest!=listed.Digest)throw new InvalidDataException("Content changed; refresh the catalogue.");
        string target=CacheDirectory(m);long total=m.Assets.Sum(a=>a.Bytes);
        if(await CheckDirectory(target,m,ct).ConfigureAwait(false)){progress?.Invoke(new(total,total,"Cache verified"));return new(Path.Combine(target,m.Content.Filename),m,true);}
        if(Directory.Exists(target))throw new InvalidDataException("Cached asset set is damaged; remove its cache directory and retry.");
        string parent=Path.GetDirectoryName(target)!;Directory.CreateDirectory(parent);string stage=Path.Combine(parent,".partial-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(stage);
        try {
            long received=0;foreach(var a in m.Assets){await Asset(Route(m.Kind,m.Id),a,Path.Combine(stage,a.Filename),n=>{received+=n;progress?.Invoke(new(received,total,a.Role));},ct).ConfigureAwait(false);}
            ct.ThrowIfCancellationRequested();
            try{Directory.Move(stage,target);}catch(IOException) when(Directory.Exists(target)){if(!await CheckDirectory(target,m,ct).ConfigureAwait(false))throw;}
            return new(Path.Combine(target,m.Content.Filename),m,false);
        }finally{if(Directory.Exists(stage))Directory.Delete(stage,true);}
    }
    public async Task<string?> ThumbnailAsync(RemoteManifest m,CancellationToken ct=default)
    {
        var a=m.Assets.SingleOrDefault(a=>a.Role=="thumbnail");if(a==null)return null;
        string dir=Path.Combine(root,"thumbnails");Directory.CreateDirectory(dir);string path=Path.Combine(dir,a.Sha256+".png");
        if(!await CheckFile(path,a,ct).ConfigureAwait(false)){
            string stage=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{await Asset(Route(m.Kind,m.Id),a,stage,null,ct).ConfigureAwait(false);ValidatePng(stage);ReplaceFile(stage,path);}finally{File.Delete(stage);}
        }
        ValidatePng(path);return path;
    }
    private static Task<Stream> OpenStream(HttpResponseMessage response,CancellationToken ct) {
#if GAUSSIANSPLAT_UNITY_GLB
        ct.ThrowIfCancellationRequested();return response.Content.ReadAsStreamAsync();
#else
        return response.Content.ReadAsStreamAsync(ct);
#endif
    }
    private static void ReplaceFile(string source,string target) {
#if GAUSSIANSPLAT_UNITY_GLB
        if(File.Exists(target))File.Replace(source,target,null);else File.Move(source,target);
#else
        File.Move(source,target,true);
#endif
    }
    private static void ValidatePng(string path)
    {
        // Server produces thumbnails <=512x512. Refuse huge image dimensions before native texture loading.
        Span<byte> h=stackalloc byte[24];using var f=File.OpenRead(path);f.ReadExactly(h);
        if(!h[..8].SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})||!h[12..16].SequenceEqual(new byte[]{73,72,68,82})||System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(h[8..12])!=13||System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(h[16..20]) is <1 or >512||System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(h[20..24]) is <1 or >512)throw new InvalidDataException("Invalid thumbnail dimensions.");
    }
}
