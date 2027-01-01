using System;
using System.Threading;

namespace GaussianAIWorld;

// Credentials stay in the unified private settings file, not in the project.
public sealed class VoiceSettings
{
    public string Url="", Model="", ApiKey="", Voice="", Language="ja", TranscriptionModel="whisper-1";
    public bool VerifyTls=true, GatewayExtensions=true;
    public void Validate()
    {
        if(!Uri.TryCreate(Url,UriKind.Absolute,out var uri)||uri.UserInfo.Length!=0||uri.Fragment.Length!=0||uri.Query.Length!=0||!(uri.Scheme=="wss"||(uri.Scheme=="ws"&&uri.IsLoopback)))throw new ArgumentException("Use WSS or loopback WS Realtime URL (without query).");
        if(string.IsNullOrWhiteSpace(Model)||Model.Length>256||Model.IndexOfAny(new[]{'\r','\n'})>=0)throw new ArgumentException("Realtime model required.");
        if(ApiKey==null||ApiKey.Length>4096)throw new ArgumentException("Invalid Realtime key.");
        foreach(char c in ApiKey)if(c<33||c>126)throw new ArgumentException("Invalid Realtime key.");
        if(string.IsNullOrWhiteSpace(Language)||Language.Length>16||string.IsNullOrWhiteSpace(TranscriptionModel)||TranscriptionModel.Length>256)throw new ArgumentException("Invalid transcription settings.");
    }
}

// Realtime tool callbacks lack a stable user-turn ID. Require an explicit host
// action to grant another generation; a failed/ambiguous POST consumes the grant.
public sealed class VoiceGenerationPermit
{
    int available=1;
    public bool Available=>Volatile.Read(ref available)!=0;
    public bool TryConsume()=>Interlocked.Exchange(ref available,0)!=0;
    public void Arm()=>Interlocked.Exchange(ref available,1);
}
