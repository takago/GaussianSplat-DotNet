using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GaussianSplat.Core.Remote;
namespace GaussianAIWorld;
public static class HubSettingsAdapter
{
    public static ServerProfile Profile(this HubSettings s)
    {
        var policy=s.SignatureMode switch {"optional"=>SignaturePolicy.Optional,"required"=>SignaturePolicy.Required,"disabled"=>SignaturePolicy.Disabled,_=>throw new ArgumentException("Invalid signature mode.")};
        if(!new[]{"auto","idol","gaussianart-static","gaussianart-animated"}.Contains(s.Generator))throw new ArgumentException("Invalid generator.");
        if(s.Service.Length!=0&&!Guid.TryParse(s.Service,out _))throw new ArgumentException("Invalid service UUID.");
        var uri=new Uri(s.Url,UriKind.Absolute);bool loopback=s.AllowLoopbackHttp&&uri.IsLoopback;
        if(uri.AbsolutePath.TrimEnd('/').EndsWith("/v1",StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Hub URL must omit /v1.");
        if(uri.Scheme!="https"&&!(uri.Scheme=="http"&&loopback))throw new ArgumentException("Use HTTPS or explicit loopback HTTP.");
        string pem="";
        if(policy!=SignaturePolicy.Disabled&&!string.IsNullOrEmpty(s.PublicKeyPath)){if(new FileInfo(s.PublicKeyPath).Length>4096)throw new InvalidDataException("Public key too large.");pem=File.ReadAllText(s.PublicKeyPath);}
        var p=new ServerProfile{Name="AI World",Url=s.Url,ApiKey=s.ApiKey,VerifyTls=s.VerifyTls,AllowInsecureHttp=loopback,Signature=policy,PublicKeyPem=pem};_=p.BaseUri();return p;
    }
    public static async Task<string> TestAsync(this HubSettings s,string cache,CancellationToken ct)
    {
        using var remote=new RemoteClient(s.Profile(),cache);
        var info=await remote.TestConnectionAsync(ct).ConfigureAwait(false);
        if(string.IsNullOrEmpty(s.ApiKey))return info+" | no API key; generation not tested";
        var models=await new HubObjects(remote).Jobs.Choices(ct).ConfigureAwait(false);
        return info+" | Object generators: "+string.Join(", ",models.Where(x=>x.Available&&x.Supported&&x.Kind=="object"&&!x.Mock).Select(x=>x.Model).Distinct());
    }
}
