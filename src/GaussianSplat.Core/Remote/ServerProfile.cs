using System.Text;
#if !GAUSSIANSPLAT_UNITY_GLB
using System.Text.Json;
using System.Text.Json.Serialization;
#endif

namespace GaussianSplat.Core.Remote;

public sealed record ServerProfile
{
    public string Name { get; init; } = "Server";
    public string Url { get; init; } = "";
    public string ApiKey { get; init; } = "";
    public bool VerifyTls { get; init; } = true;
    public bool AllowInsecureHttp { get; init; }
    public Uri BaseUri()
    {
        if(string.IsNullOrWhiteSpace(Name)||Name.Length>80||ApiKey==null||ApiKey.Length>4096||ApiKey.Any(c=>c<33||c>126))
            throw new InvalidDataException("Invalid server profile.");
        if(!Uri.TryCreate(Url,UriKind.Absolute,out var u)||u.Scheme is not ("https" or "http")||string.IsNullOrEmpty(u.Host)||u.UserInfo.Length!=0||u.Query.Length!=0||u.Fragment.Length!=0)
            throw new InvalidDataException("Use an absolute HTTP(S) server URL without credentials, query or fragment.");
        if(u.Scheme=="http"&&!AllowInsecureHttp)throw new InvalidDataException("HTTP requires explicit AllowInsecureHttp (development only).");
        return new Uri(u.AbsoluteUri.TrimEnd('/')+"/");
    }
    public string? TransportWarning()
    {
        if(VerifyTls&&Uri.TryCreate(Url,UriKind.Absolute,out var uri)&&uri.Scheme=="https")return null;
        return "Unsafe transport: API keys and requests may be intercepted. Content source is not guaranteed.";
    }

    // Shared environment convention for Unity and StereoKit samples.
    public static ServerProfile FromHubEnvironment(string name,bool requireApiKey=false)
    {
        string url=Environment.GetEnvironmentVariable("GS_HUB_URL")??throw new InvalidOperationException("Set GS_HUB_URL.");
        string key=Environment.GetEnvironmentVariable("GS_API_KEY")??"";
        if(requireApiKey&&key.Length==0)throw new InvalidOperationException("Set GS_API_KEY privately for generation.");
        var uri=new Uri(url,UriKind.Absolute);
        bool loopback=uri.IsLoopback&&Environment.GetEnvironmentVariable("GS_HUB_ALLOW_LOOPBACK_HTTP")=="1";
        if(uri.Scheme!="https"&&!(uri.Scheme=="http"&&loopback))throw new InvalidDataException("Use HTTPS or explicit loopback tunnel HTTP.");
        var profile=new ServerProfile{Name=name,Url=url,ApiKey=key,VerifyTls=Environment.GetEnvironmentVariable("GS_HUB_VERIFY_TLS")!="0",
            AllowInsecureHttp=loopback};
        _=profile.BaseUri();
        return profile;
    }

    public string Identity()=>RemoteHash.Hex(RemoteHash.Bytes(Encoding.UTF8.GetBytes(BaseUri().AbsoluteUri)));
}

#if !GAUSSIANSPLAT_UNITY_GLB
public static class ServerProfiles
{
    public static readonly JsonSerializerOptions JsonOptions=new(){PropertyNameCaseInsensitive=true,PropertyNamingPolicy=JsonNamingPolicy.CamelCase,WriteIndented=true,Converters={new JsonStringEnumConverter(JsonNamingPolicy.CamelCase,false)}};
    public static ServerProfile[] Load(string path)
    {
        if(!File.Exists(path))return [];
        if(new FileInfo(path).Length>128*1024)throw new InvalidDataException("Server settings too large.");
        var profiles=JsonSerializer.Deserialize<ServerProfile[]>(File.ReadAllBytes(path),JsonOptions)??throw new InvalidDataException("Expected server profiles array.");
        if(profiles.Length>20||profiles.Any(p=>p==null))throw new InvalidDataException("Expected at most 20 server profiles.");
        foreach(var p in profiles)p.BaseUri();
        return profiles;
    }
    public static void Save(string path,IEnumerable<ServerProfile> values)
    {
        var profiles=values.ToArray();if(profiles.Length>20)throw new InvalidDataException("Too many profiles.");foreach(var p in profiles)p.BaseUri();
        string target=Path.GetFullPath(path),temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        try { using(var f=new FileStream(temp,new FileStreamOptions{Mode=FileMode.CreateNew,Access=FileAccess.Write,UnixCreateMode=UnixFileMode.UserRead|UnixFileMode.UserWrite}))JsonSerializer.Serialize(f,profiles,JsonOptions);File.Move(temp,target,true); }
        finally {File.Delete(temp);}
    }
}

#endif
