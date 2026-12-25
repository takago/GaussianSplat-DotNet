using System.Security.Cryptography;
using System.Text.Json;

namespace GaussianSplat.Core;

public sealed record OnlineSample(string Id,string Name,string Category,string Mode,string Author,string License,string SourceUrl,string TermsUrl,string Note,string FileName,string? ModelUrl=null,string? Sha256=null,string? CameraUrl=null,string? CameraSha256=null,bool ResearchDownloadApproved=false) {
    public bool CanDownload=>ModelUrl!=null && (Category=="Open" || ResearchDownloadApproved);
}
public sealed record OnlineCatalogue(int SchemaVersion,OnlineSample[] Samples);

/// <summary>HTTPS catalogue and original-source downloads. Managed samples use isolated directories; user-transferred files are never deleted.</summary>
public static class OnlineSamples
{
    public const string CatalogueUrl="https://raw.githubusercontent.com/takago/GaussianSplat-DotNet/main/catalog/samples.json";
    private const long ModelLimit=512L*1024*1024,CameraLimit=16L*1024*1024,CatalogueLimit=256L*1024;
    private static readonly HttpClient Client=new(){Timeout=TimeSpan.FromMinutes(10)};
    private static bool SafeName(string s)=>!string.IsNullOrWhiteSpace(s)&&s.Length<=100&&s.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_' or '.')&&s is not "." and not "..";
    private static bool Https(string? s)=>Uri.TryCreate(s,UriKind.Absolute,out var u)&&u.Scheme==Uri.UriSchemeHttps&&string.IsNullOrEmpty(u.UserInfo);
    private static bool OpenLicense(string s)=>s is "CC0-1.0" or "Unlicense" or "CC-BY-4.0" or "CC-BY-SA-4.0" or "MIT" or "Apache-2.0";
    private static bool Hash(string? s)=>s is {Length:64}&&s.All(Uri.IsHexDigit);
    public static OnlineSample[] Parse(string json) {
        var c=JsonSerializer.Deserialize<OnlineCatalogue>(json)??throw new InvalidDataException("Missing catalogue.");
        if(c.SchemaVersion!=1||c.Samples==null||c.Samples.Length>100)throw new InvalidDataException("Unsupported catalogue schema or size.");
        var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var s in c.Samples){
            if(s==null||!SafeName(s.Id)||!ids.Add(s.Id)||!SafeName(s.FileName)||Path.GetExtension(s.FileName).ToLowerInvariant() is not (".ply" or ".splat")||s.Category is not ("Open" or "Research")||s.Mode is not ("Object" or "Scene")||!Https(s.SourceUrl)||!Https(s.TermsUrl)||string.IsNullOrWhiteSpace(s.Name)||string.IsNullOrWhiteSpace(s.License)||string.IsNullOrWhiteSpace(s.Author)||s.Note==null)throw new InvalidDataException("Invalid catalogue entry.");
            if(s.ModelUrl!=null&&(!s.CanDownload||(s.Category=="Open"&&!OpenLicense(s.License))||!Https(s.ModelUrl)||!Hash(s.Sha256)))throw new InvalidDataException("Unapproved or unchecked model download.");
            if(s.CameraUrl!=null&&(!s.CanDownload||!Https(s.CameraUrl)||!Hash(s.CameraSha256)))throw new InvalidDataException("Unchecked camera download.");
            if(s.CanDownload&&s.Mode=="Scene"&&s.CameraUrl==null)throw new InvalidDataException("Scene download requires a matching camera file.");
        }
        return c.Samples;
    }
    public static OnlineSample[] Bundled() {
        using var stream=typeof(OnlineSamples).Assembly.GetManifestResourceStream("GaussianSplat.Samples.json")??throw new InvalidOperationException("Bundled catalogue missing.");
        using var reader=new StreamReader(stream);return Parse(reader.ReadToEnd());
    }
    public static OnlineSample[] LoadCached(string path){if(!File.Exists(path))return Bundled();try{if(new FileInfo(path).Length>CatalogueLimit)throw new InvalidDataException("Cached catalogue too large.");return Parse(File.ReadAllText(path));}catch(Exception e) when(e is IOException or JsonException or UnauthorizedAccessException or InvalidDataException){return Bundled();}}
    public static async Task<OnlineSample[]> RefreshAsync(CancellationToken token,string? cachePath=null) {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);timeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var data=new MemoryStream();await Fetch(CatalogueUrl,data,CatalogueLimit,null,(_,_)=>{},timeout.Token).ConfigureAwait(false);
        var json=System.Text.Encoding.UTF8.GetString(data.ToArray());var entries=Parse(json);
        if(cachePath!=null){var path=Path.GetFullPath(cachePath);Directory.CreateDirectory(Path.GetDirectoryName(path)!);var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllText(tmp,json);token.ThrowIfCancellationRequested();File.Move(tmp,path,true);}finally{if(File.Exists(tmp))File.Delete(tmp);}}
        return entries;
    }
    private static string Root(string directory)=>Path.Combine(directory,"online-samples");
    private static string Folder(OnlineSample s,string directory){if(!SafeName(s.Id)||!SafeName(s.FileName))throw new ArgumentException("Invalid sample path.");return Path.Combine(Root(directory),s.Id);}
    public static string LocalPath(OnlineSample s,string directory)=>Path.Combine(Folder(s,directory),s.FileName);
    public static IEnumerable<string> LocalModels(string directory){var root=Root(directory);if(!Directory.Exists(root))yield break;foreach(var dir in Directory.EnumerateDirectories(root)){if(Path.GetFileName(dir).StartsWith('.'))continue;foreach(var file in Directory.EnumerateFiles(dir))if(Path.GetExtension(file).ToLowerInvariant() is ".ply" or ".splat")yield return file;}}
    public static void Delete(OnlineSample s,string directory){var folder=Folder(s,directory);if(!Directory.Exists(folder))return; // Never recursively remove arbitrary files.
        foreach(var file in Directory.EnumerateFiles(folder)){var name=Path.GetFileName(file);if(name==s.FileName||name==Path.GetFileNameWithoutExtension(s.FileName)+".cameras.json")File.Delete(file);}
        if(!Directory.EnumerateFileSystemEntries(folder).Any())Directory.Delete(folder);
    }
    private static async Task Fetch(string url,Stream output,long limit,string? checksum,Action<long,long?> progress,CancellationToken token){
        if(!Https(url))throw new InvalidDataException("HTTPS required.");
        using var response=await Client.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);response.EnsureSuccessStatusCode();
        if(!Https(response.RequestMessage?.RequestUri?.AbsoluteUri))throw new InvalidDataException("HTTPS redirect required.");
        long? expected=response.Content.Headers.ContentLength;if(expected.HasValue&&(expected.Value<=0||expected.Value>limit))throw new InvalidDataException("File exceeds size limit.");
        long total=0;using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var input=await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);var buffer=new byte[65536];int n;
        while((n=await input.ReadAsync(buffer.AsMemory(),token).ConfigureAwait(false))>0){total+=n;if(total>limit)throw new InvalidDataException("File exceeds size limit.");hash.AppendData(buffer,0,n);await output.WriteAsync(buffer.AsMemory(0,n),token).ConfigureAwait(false);progress(total,expected);}
        if(total==0||(expected.HasValue&&total!=expected.Value)||(checksum!=null&&!Convert.ToHexString(hash.GetHashAndReset()).Equals(checksum,StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException("Size or SHA-256 mismatch.");
    }
    private static async Task SaveFile(string url,string path,long limit,string checksum,Action<long,long?> progress,CancellationToken token){await using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true);await Fetch(url,output,limit,checksum,progress,token).ConfigureAwait(false);}
    public static async Task<string> DownloadAsync(OnlineSample sample,string directory,Action<long,long?> progress,CancellationToken token) {
        if(!sample.CanDownload||(sample.Category=="Open"&&!OpenLicense(sample.License))||!Hash(sample.Sha256)||(sample.Mode=="Scene"&&sample.CameraUrl==null))throw new InvalidOperationException("Direct download not approved for this sample.");
        var folder=Folder(sample,directory);Directory.CreateDirectory(Root(directory));if(Directory.Exists(folder))throw new IOException("Sample already exists; remove it first.");
        var temp=Path.Combine(Root(directory),"."+Guid.NewGuid().ToString("N")+".part");Directory.CreateDirectory(temp);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);timeout.CancelAfter(TimeSpan.FromMinutes(10));token=timeout.Token;
        try{
            var path=Path.Combine(temp,sample.FileName);bool splat=Path.GetExtension(path).Equals(".splat",StringComparison.OrdinalIgnoreCase);
            await SaveFile(sample.ModelUrl!,path,splat?32L*DynamicGaussianSource.MaxRecords:ModelLimit,sample.Sha256!,progress,token).ConfigureAwait(false);
            if(splat&&new FileInfo(path).Length%32!=0)throw new InvalidDataException("Invalid SPLAT record length.");
            if(!splat){using var input=File.OpenRead(path);if(input.ReadByte()!='p'||input.ReadByte()!='l'||input.ReadByte()!='y')throw new InvalidDataException("Invalid PLY header.");}
            if(sample.CameraUrl!=null){if(!Hash(sample.CameraSha256))throw new InvalidDataException("Missing camera checksum.");var camera=Path.Combine(temp,Path.GetFileNameWithoutExtension(path)+".cameras.json");await SaveFile(sample.CameraUrl,camera,CameraLimit,sample.CameraSha256!,progress,token).ConfigureAwait(false);_ = CameraImporter.Load(camera);}
            token.ThrowIfCancellationRequested();Directory.Move(temp,folder);return LocalPath(sample,directory);
        }finally{if(Directory.Exists(temp))Directory.Delete(temp,true);}
    }
}
