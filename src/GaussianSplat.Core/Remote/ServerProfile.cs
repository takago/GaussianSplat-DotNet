using System.Security.Cryptography;
using System.Text;
#if !GAUSSIANSPLAT_UNITY_GLB
using System.Text.Json;
using System.Text.Json.Serialization;
#endif

namespace GaussianSplat.Core.Remote;

public enum SignaturePolicy { Optional, Required, Disabled }

public sealed record ServerProfile
{
    public string Name { get; init; } = "Server";
    public string Url { get; init; } = "";
    public string ApiKey { get; init; } = "";
    public bool VerifyTls { get; init; } = true;
    public bool AllowInsecureHttp { get; init; }
    public SignaturePolicy Signature { get; init; } = SignaturePolicy.Optional;
    public string PublicKeyPem { get; init; } = "";
    public Uri BaseUri()
    {
        if(string.IsNullOrWhiteSpace(Name)||Name.Length>80||!Enum.IsDefined(typeof(SignaturePolicy),Signature)||ApiKey==null||PublicKeyPem==null||ApiKey.Length>4096||ApiKey.Any(c=>c<33||c>126)||PublicKeyPem.Length>4096)
            throw new InvalidDataException("Invalid server profile.");
        if(!Uri.TryCreate(Url,UriKind.Absolute,out var u)||u.Scheme is not ("https" or "http")||string.IsNullOrEmpty(u.Host)||u.UserInfo.Length!=0||u.Query.Length!=0||u.Fragment.Length!=0)
            throw new InvalidDataException("Use an absolute HTTP(S) server URL without credentials, query or fragment.");
        if(u.Scheme=="http"&&!AllowInsecureHttp)throw new InvalidDataException("HTTP requires explicit AllowInsecureHttp (development only).");
#if GAUSSIANSPLAT_UNITY_GLB
        if(Signature!=SignaturePolicy.Disabled&&!string.IsNullOrWhiteSpace(PublicKeyPem))_ = Fingerprint();
#else
        if(Signature!=SignaturePolicy.Disabled&&!string.IsNullOrWhiteSpace(PublicKeyPem))using(ImportKey()){}
#endif
        if(Signature==SignaturePolicy.Required&&string.IsNullOrWhiteSpace(PublicKeyPem))throw new InvalidDataException("Required signatures need a trusted public key.");
        return new Uri(u.AbsoluteUri.TrimEnd('/')+"/");
    }
#if GAUSSIANSPLAT_UNITY_GLB
    public string Fingerprint()=>UnityRemoteCrypto.Fingerprint(PublicKeyPem);
    internal bool VerifySignature(byte[] data,byte[] signature)=>UnityRemoteCrypto.Verify(PublicKeyPem,data,signature);
#else
    internal ECDsa ImportKey()
    {
        // Import only a public key; never accept private signing credentials in a Viewer profile.
        string pem=PublicKeyPem.Trim();
        if(!pem.StartsWith("-----BEGIN PUBLIC KEY-----",StringComparison.Ordinal)||!pem.EndsWith("-----END PUBLIC KEY-----",StringComparison.Ordinal))throw new InvalidDataException("Expected SPKI PUBLIC KEY PEM.");
        var key=ECDsa.Create();
        try { key.ImportFromPem(pem);if(key.ExportParameters(false).Curve.Oid.Value!="1.2.840.10045.3.1.7")throw new InvalidDataException("Expected ECDSA P-256 public key.");return key; }
        catch {key.Dispose();throw;}
    }
    public string Fingerprint() {using var key=ImportKey();return Convert.ToHexStringLower(SHA256.HashData(key.ExportSubjectPublicKeyInfo()));}
    internal bool VerifySignature(byte[] data,byte[] signature) {using var key=ImportKey();return key.VerifyData(data,signature,HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation);}
#endif
    // Authentication of the HTTPS endpoint is independent of manifest verification.
    public string? TransportWarning()
    {
        if(VerifyTls&&Uri.TryCreate(Url,UriKind.Absolute,out var uri)&&uri.Scheme=="https")return null;
        return Signature==SignaturePolicy.Required
            ? "Unsafe transport: API keys and requests may be intercepted; model signatures are still required."
            : "Unsafe transport: API keys and requests may be intercepted. Content source is not guaranteed.";
    }

    public bool AcceptsManifestTrust(string trust)=>Signature switch {
        SignaturePolicy.Required=>trust=="Verified",
        SignaturePolicy.Optional=>trust is "Verified" or "Unsigned",
        SignaturePolicy.Disabled=>trust is "Verified" or "Unsigned" or "Unchecked",
        _=>false
    };

    // Shared environment convention for Unity and StereoKit samples. Existing
    // deployments that supplied a pinned key retain Required unless explicitly changed.
    public static ServerProfile FromHubEnvironment(string name,bool requireApiKey=false)
    {
        string url=Environment.GetEnvironmentVariable("GS_HUB_URL")??throw new InvalidOperationException("Set GS_HUB_URL.");
        string pem=Environment.GetEnvironmentVariable("GS_HUB_PUBLIC_KEY")??"";
        string key=Environment.GetEnvironmentVariable("GS_API_KEY")??"";
        string? mode=Environment.GetEnvironmentVariable("GS_HUB_SIGNATURE");
        var policy=mode?.Trim().ToLowerInvariant() switch {
            null or ""=>pem.Length==0?SignaturePolicy.Optional:SignaturePolicy.Required,
            "optional"=>SignaturePolicy.Optional,
            "required"=>SignaturePolicy.Required,
            "disabled"=>SignaturePolicy.Disabled,
            _=>throw new InvalidDataException("GS_HUB_SIGNATURE must be optional, required or disabled.")
        };
        if(requireApiKey&&key.Length==0)throw new InvalidOperationException("Set GS_API_KEY privately for generation.");
        var uri=new Uri(url,UriKind.Absolute);
        bool loopback=uri.IsLoopback&&Environment.GetEnvironmentVariable("GS_HUB_ALLOW_LOOPBACK_HTTP")=="1";
        if(uri.Scheme!="https"&&!(uri.Scheme=="http"&&loopback))throw new InvalidDataException("Use HTTPS or explicit loopback tunnel HTTP.");
        string publicKey="";
        if(policy!=SignaturePolicy.Disabled&&pem.Length!=0){
            if(new FileInfo(pem).Length>4096)throw new InvalidDataException("Public key PEM too large.");
            publicKey=File.ReadAllText(pem);
        }
        var profile=new ServerProfile{Name=name,Url=url,ApiKey=key,VerifyTls=Environment.GetEnvironmentVariable("GS_HUB_VERIFY_TLS")!="0",
            AllowInsecureHttp=loopback,Signature=policy,PublicKeyPem=publicKey};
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
