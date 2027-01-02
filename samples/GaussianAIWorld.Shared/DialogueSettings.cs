using System;
using System.IO;
using System.Collections.Generic;
using Newtonsoft.Json;
using System.Runtime.InteropServices;
using System.Text;

namespace GSdnt.ContentRuntime;

// Explicit Save persists the API key locally. Environment URL selects an entire profile.
public sealed class DialogueSettings
{
    public string Url="", Model="";
    [JsonProperty("reasoningEffort")] public string Effort="auto";
    [JsonProperty("Effort")] private string LegacyEffort { set { Effort=value; } }
    [JsonProperty("apiKey")] public string Key="";
    public bool VerifyTls=true;
    [JsonProperty("Key")] private string LegacyKey { set { Key=value; } }
    [DllImport("libc", SetLastError=true)] static extern int chmod(string path, uint mode);
    static bool Unix => RuntimeInformation.IsOSPlatform(OSPlatform.Linux)||RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
    static void Restrict(string path,uint mode){if(Unix&&chmod(path,mode)!=0)throw new IOException("Cannot restrict settings permissions.");}
    public static DialogueSettings Load(string path)
    {
        return FromEnvironment(LoadSaved(path));
    }
    public static DialogueSettings FromEnvironment(DialogueSettings saved)
    {
        var url=Environment.GetEnvironmentVariable("GS_LLM_URL");
        if(!string.IsNullOrWhiteSpace(url))return new DialogueSettings{Url=url!,Model=Environment.GetEnvironmentVariable("GS_LLM_MODEL")??"",Effort=Environment.GetEnvironmentVariable("GS_LLM_EFFORT")??"auto",Key=Environment.GetEnvironmentVariable("GS_LLM_API_KEY")??"",VerifyTls=Environment.GetEnvironmentVariable("GS_LLM_VERIFY_TLS")!="0"};
        return saved;
    }
    public static DialogueSettings LoadSaved(string path)
    {
        if(!File.Exists(path))return new DialogueSettings();
        if(new FileInfo(path).Length>16384)throw new InvalidDataException("Settings too large.");
        var settings=JsonConvert.DeserializeObject<DialogueSettings>(File.ReadAllText(path))??throw new InvalidDataException("Invalid settings.");
        settings.Validate();return settings;
    }
    public void Validate(){ContentDialogue.ValidateEndpoint(Url,Model,Effort);if(Key==null||Key.Length>4096)throw new ArgumentException("Invalid API key.");foreach(char c in Key)if(c<33||c>126)throw new ArgumentException("Invalid API key.");}
    public ContentDialogue Connect(ContentTools tools){Validate();return new ContentDialogue(tools,Url,Model,Key,Effort,verifyTls:VerifyTls);}
    public void Save(string path)
    {
        Validate();WritePrivate(path,JsonConvert.SerializeObject(this,Formatting.Indented));
    }
    internal static void WritePrivate(string path,string json)
    {
        var full=Path.GetFullPath(path);var dir=Path.GetDirectoryName(full)!;Directory.CreateDirectory(dir);
        // Hosts supply a dedicated configuration directory, not a shared folder.
        Restrict(dir,448); // 0700
        var temp=full+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                Restrict(temp,384); // 0600 before writing any credentials
                using(var writer=new StreamWriter(stream,new UTF8Encoding(false)))writer.Write(json);
            }
            if(File.Exists(full))File.Replace(temp,full,null);else File.Move(temp,full);
            Restrict(full,384);
        }
        finally {if(File.Exists(temp))File.Delete(temp);}
    }
}

// Display transcript independent of the model's protocol history; main-thread only.
public sealed class DialogueTranscript
{
    readonly List<string> lines=new List<string>();
    public int Count=>lines.Count;
    public void Add(string role,string text){if(lines.Count==40)lines.RemoveAt(0);lines.Add(role+": "+(text.Length>4000?text.Substring(0,4000)+" …":text));}
    public string At(int index)=>index>=0&&index<lines.Count?lines[index]:"";
    public void Clear()=>lines.Clear();
}
