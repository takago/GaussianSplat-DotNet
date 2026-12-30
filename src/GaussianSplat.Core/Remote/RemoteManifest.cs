using System.Security.Cryptography;
using System.Text;
#if GAUSSIANSPLAT_UNITY_GLB
using GaussianSplat.Unity.Compatibility;
#else
using System.Text.Json;
#endif

namespace GaussianSplat.Core.Remote;

public sealed record RemoteAsset(string Role,string Filename,long Bytes,string Sha256);
public sealed record RemoteManifest(Guid Id,string Kind,int Revision,string Name,string Format,bool Animated,int GaussianCount,
    RemoteAsset[] Assets,string Trust,string Digest)
{
    public string Collection=>Kind=="scene"?"scenes":"objects";
    public RemoteAsset Content=>Assets.Single(a=>a.Role=="content");
#if GAUSSIANSPLAT_UNITY_GLB
    internal
#else
    public
#endif
    static RemoteManifest Parse(JsonElement envelope,ServerProfile profile,string kind,Guid? expectedId=null)
    {
        Unique(envelope);
        var m=envelope.GetProperty("manifest");
        string? sig=envelope.TryGetProperty("signature",out var s)?s.GetString():null;
        string trust="Unsigned";byte[] raw=Encoding.UTF8.GetBytes(m.GetRawText());
        if(profile.Signature==SignaturePolicy.Disabled)trust="Unchecked";
        else if(sig==null){if(profile.Signature==SignaturePolicy.Required)throw new InvalidDataException("Signature required.");}
        else {
            if(string.IsNullOrWhiteSpace(profile.PublicKeyPem))throw new InvalidDataException("Signed content needs a trusted public key.");
            if(sig.Length>128*1024)throw new InvalidDataException("Signature too large.");
            string[] p=sig.Split('.');if(p.Length!=3)throw new InvalidDataException("Malformed JWS.");
            using var header=JsonDocument.Parse(Base64Url(p[0]));Unique(header.RootElement);var h=header.RootElement;
            if(h.GetProperty("alg").GetString()!="ES256"||h.GetProperty("typ").GetString()!="JWS"||h.GetProperty("kid").GetString()!=profile.Fingerprint()||h.EnumerateObject().Count()!=3)throw new InvalidDataException("Unexpected signature algorithm or key.");
            byte[] signature=Base64Url(p[2]);
            if(signature.Length!=64||!profile.VerifySignature(Encoding.ASCII.GetBytes(p[0]+"."+p[1]),signature))throw new InvalidDataException("Invalid manifest signature.");
            raw=Base64Url(p[1]);using var payload=JsonDocument.Parse(raw);Unique(payload.RootElement);
            if(!JsonElement.DeepEquals(m,payload.RootElement))throw new InvalidDataException("Envelope differs from signed manifest.");
            m=payload.RootElement.Clone();trust="Verified";
        }
        if(m.GetProperty("schema").GetString()!="gaussiansplat.manifest.v1"||m.GetProperty("kind").GetString()!=kind||kind is not ("scene" or "object"))throw new InvalidDataException("Unexpected manifest schema or kind.");
        Guid id=m.GetProperty("id").GetGuid();int revision=m.GetProperty("revision").GetInt32();string name=m.GetProperty("name").GetString()??"";
        string format=m.GetProperty("format").GetString()??"";bool animated=m.GetProperty("animated").GetBoolean();int count=m.GetProperty("gaussian_count").GetInt32();
        if(id==Guid.Empty||(expectedId.HasValue&&id!=expectedId)||revision<1||name.Length is <1 or >200||name.Any(char.IsControl)||format is not ("spz" or "glb")||count is <1 or >2_097_152||format=="spz"&&animated)throw new InvalidDataException("Unsupported manifest identity or model attributes.");
        if(m.GetProperty("coordinate_system").GetString()!=(format=="spz"?"RDF":"glTF_Y_UP"))throw new InvalidDataException("Unsupported model coordinate system.");
        if(format=="spz"&&m.GetProperty("stored_coordinate_system").GetString()!="RUB")throw new InvalidDataException("Unsupported SPZ coordinate system.");
        var assets=new List<RemoteAsset>();
        foreach(var prop in m.GetProperty("files").EnumerateObject()){
            string role=prop.Name;var a=prop.Value;string filename=a.GetProperty("filename").GetString()??"";long bytes=a.GetProperty("bytes").GetInt64();string hash=a.GetProperty("sha256").GetString()??"";
            var (fixedName,cap)=role switch {"content"=>("model."+format,256L*1024*1024),"camera" when kind=="scene"&&format=="spz"=>("model.cameras.json",4L*1024*1024),"thumbnail"=>("thumbnail.png",8L*1024*1024),_=>throw new InvalidDataException("Unsupported file role.")};
            if(filename!=fixedName||bytes<=0||bytes>cap||hash.Length!=64||hash.Any(c=>c is not (>= '0' and <= '9' or >= 'a' and <= 'f')))throw new InvalidDataException("Invalid asset descriptor.");
            assets.Add(new(role,filename,bytes,hash));
        }
        if(!assets.Any(a=>a.Role=="content"))throw new InvalidDataException("Missing content asset.");
        return new(id,kind,revision,name,format,animated,count,assets.ToArray(),trust,RemoteHash.Hex(RemoteHash.Bytes(raw)));
    }
    internal static void Unique(JsonElement value)
    {
        if(value.ValueKind==JsonValueKind.Object){var names=new HashSet<string>(StringComparer.Ordinal);foreach(var p in value.EnumerateObject()){if(!names.Add(p.Name))throw new InvalidDataException("Duplicate JSON property.");Unique(p.Value);}}
        else if(value.ValueKind==JsonValueKind.Array)foreach(var a in value.EnumerateArray())Unique(a);
    }
    private static byte[] Base64Url(string s)
    {
        if(s.Length==0||s.Any(c=>c is not (>= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_'))||s.Length%4==1)throw new InvalidDataException("Invalid base64url.");
        return Convert.FromBase64String(s.Replace('-','+').Replace('_','/')+new string('=',(4-s.Length%4)%4));
    }
}
