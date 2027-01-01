using System.Text;
#if GAUSSIANSPLAT_UNITY_GLB
using GaussianSplat.Unity.Compatibility;
#else
using System.Text.Json;
#endif

namespace GaussianSplat.Core.Remote;

public sealed record RemoteAsset(string Role,string Filename,long Bytes,string Sha256);
public sealed record RemoteManifest(Guid Id,string Kind,int Revision,string Name,string Format,bool Animated,int GaussianCount,
    RemoteAsset[] Assets,string Digest)
{
    public string Collection=>Kind=="scene"?"scenes":"objects";
    public RemoteAsset Content=>Assets.Single(a=>a.Role=="content");
#if GAUSSIANSPLAT_UNITY_GLB
    internal
#else
    public
#endif
    static RemoteManifest Parse(JsonElement envelope,string kind,Guid? expectedId=null)
    {
        Unique(envelope);
        var m=envelope.GetProperty("manifest");
        byte[] raw=Encoding.UTF8.GetBytes(m.GetRawText());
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
        return new(id,kind,revision,name,format,animated,count,assets.ToArray(),RemoteHash.Hex(RemoteHash.Bytes(raw)));
    }
    internal static void Unique(JsonElement value)
    {
        if(value.ValueKind==JsonValueKind.Object){var names=new HashSet<string>(StringComparer.Ordinal);foreach(var p in value.EnumerateObject()){if(!names.Add(p.Name))throw new InvalidDataException("Duplicate JSON property.");Unique(p.Value);}}
        else if(value.ValueKind==JsonValueKind.Array)foreach(var a in value.EnumerateArray())Unique(a);
    }
}
