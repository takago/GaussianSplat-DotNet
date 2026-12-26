using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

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
        if(string.IsNullOrWhiteSpace(Name)||Name.Length>80||!Enum.IsDefined(Signature)||ApiKey==null||PublicKeyPem==null||ApiKey.Length>4096||ApiKey.Any(c=>c<33||c>126)||PublicKeyPem.Length>4096)
            throw new InvalidDataException("Invalid server profile.");
        if(!Uri.TryCreate(Url,UriKind.Absolute,out var u)||u.Scheme is not ("https" or "http")||string.IsNullOrEmpty(u.Host)||u.UserInfo.Length!=0||u.Query.Length!=0||u.Fragment.Length!=0)
            throw new InvalidDataException("Use an absolute HTTP(S) server URL without credentials, query or fragment.");
        if(u.Scheme=="http"&&!AllowInsecureHttp)throw new InvalidDataException("HTTP requires explicit AllowInsecureHttp (development only).");
        if(Signature!=SignaturePolicy.Disabled&&!string.IsNullOrWhiteSpace(PublicKeyPem))using(ImportKey()){}
        if(Signature==SignaturePolicy.Required&&string.IsNullOrWhiteSpace(PublicKeyPem))throw new InvalidDataException("Required signatures need a trusted public key.");
        return new Uri(u.AbsoluteUri.TrimEnd('/')+"/");
    }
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
    public string Identity()=>Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(BaseUri().AbsoluteUri)));
}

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
