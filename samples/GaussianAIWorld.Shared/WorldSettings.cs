using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace GaussianAIWorld;

public sealed class HubSettings
{
    public string Url="", ApiKey="", SignatureMode="optional", PublicKeyPath="", Generator="auto", Service="";
    public bool VerifyTls=true, AllowLoopbackHttp=false;
    public static HubSettings FromEnvironment(HubSettings saved)
    {
        var url=Environment.GetEnvironmentVariable("GS_HUB_URL");
        if(string.IsNullOrWhiteSpace(url))return saved;
        var pem=Environment.GetEnvironmentVariable("GS_HUB_PUBLIC_KEY")??"";
        return new HubSettings{Url=url!,ApiKey=Environment.GetEnvironmentVariable("GS_API_KEY")??"",PublicKeyPath=pem,
            SignatureMode=Environment.GetEnvironmentVariable("GS_HUB_SIGNATURE")??(pem.Length==0?"optional":"required"),
            VerifyTls=Environment.GetEnvironmentVariable("GS_HUB_VERIFY_TLS")!="0",AllowLoopbackHttp=Environment.GetEnvironmentVariable("GS_HUB_ALLOW_LOOPBACK_HTTP")=="1",Generator=saved.Generator,Service=saved.Service};
    }
}
public sealed class WorldSettings
{
    public DialogueSettings Llm=new DialogueSettings();
    public HubSettings Hub=new HubSettings();
    public VoiceSettings Voice=new VoiceSettings();
    static readonly JsonSerializerSettings JsonSettings=new JsonSerializerSettings{ContractResolver=new CamelCasePropertyNamesContractResolver(),Formatting=Formatting.Indented};
    public static WorldSettings LoadSaved(string path)
    {
        if(!File.Exists(path))return new WorldSettings{Llm=DialogueSettings.LoadSaved(Path.Combine(Path.GetDirectoryName(path)!,"llm.json"))};
        if(new FileInfo(path).Length>32768)throw new InvalidDataException("Settings too large.");
        var value=JsonConvert.DeserializeObject<WorldSettings>(File.ReadAllText(path),JsonSettings)??throw new InvalidDataException("Invalid settings.");
        if(value.Llm==null||value.Hub==null||value.Voice==null)throw new InvalidDataException("Invalid settings sections.");
        return value;
    }
    public static WorldSettings Load(string path)
    {
        var value=LoadSaved(path);
        value.Llm=DialogueSettings.FromEnvironment(value.Llm);
        value.Hub=HubSettings.FromEnvironment(value.Hub);
        return value;
    }
    public void Save(string path)
    {
        if(!string.IsNullOrWhiteSpace(Llm.Url))Llm.Validate();
        if(!string.IsNullOrWhiteSpace(Voice.Url))Voice.Validate();
        DialogueSettings.WritePrivate(path,JsonConvert.SerializeObject(this,JsonSettings));
        // The unified file is now authoritative; remove the obsolete plaintext copy.
        var legacy=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,"llm.json");
        if(File.Exists(legacy))File.Delete(legacy);
    }
}
