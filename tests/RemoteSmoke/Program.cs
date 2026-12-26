using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GaussianSplat.Core.Remote;

static void Check(bool ok,string what){if(!ok)throw new Exception(what);Console.WriteLine("PASS: "+what);}
static async Task Reject(Func<Task> action,string what){try{await action();}catch(Exception e) when(e is InvalidDataException or CryptographicException or HttpRequestException or OperationCanceledException or JsonException or ArgumentException){Check(true,what);return;}throw new Exception("Accepted: "+what);}
static string B64(byte[] data)=>Convert.ToBase64String(data).TrimEnd('=').Replace('+','-').Replace('/','_');
using(var fixture=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"server-fixture.json")))){
    var f=fixture.RootElement;var realProfile=new ServerProfile{Url="https://test.invalid",Signature=SignaturePolicy.Required,PublicKeyPem=f.GetProperty("publicKeyPem").GetString()!};
    var real=RemoteManifest.Parse(f.GetProperty("envelope"),realProfile,"scene");byte[] data=Convert.FromBase64String(f.GetProperty("contentBase64").GetString()!);
    Check(real.Trust=="Verified"&&real.Content.Bytes==data.Length&&real.Content.Sha256==Convert.ToHexStringLower(SHA256.HashData(data)),"actual Python server ES256 fixture");
    using var stream=new MemoryStream(data);var model=GaussianSplat.Core.GaussianLoader.ReadSpz(stream,maxSplats:100,requireFull:true);Check(model.Splats.Length==3,"actual server SPZ decoded");
}
using var key=ECDsa.Create(ECCurve.NamedCurves.nistP256);
var profile=new ServerProfile{Name="test",Url="https://test.invalid/root",ApiKey="fake-key",Signature=SignaturePolicy.Required,PublicKeyPem=key.ExportSubjectPublicKeyInfoPem()};
byte[] content=Encoding.UTF8.GetBytes("fake-model-bytes: this tests transport only");Guid id=Guid.NewGuid();
var manifest=new {schema="gaussiansplat.manifest.v1",id,kind="scene",revision=1,name="Test model",format="spz",coordinate_system="RDF",stored_coordinate_system="RUB",animated=false,gaussian_count=3,files=new{content=new{filename="model.spz",bytes=content.Length,sha256=Convert.ToHexStringLower(SHA256.HashData(content))}}};
string Sign(){string a=B64(JsonSerializer.SerializeToUtf8Bytes(new{alg="ES256",typ="JWS",kid=profile.Fingerprint()}));string b=B64(JsonSerializer.SerializeToUtf8Bytes(manifest));return a+"."+b+"."+B64(key.SignData(Encoding.ASCII.GetBytes(a+"."+b),HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation));}
string signature=Sign();var envelope=new{manifest,signature};
JsonElement Element<T>(T x)=>JsonSerializer.SerializeToElement(x);
var parsed=RemoteManifest.Parse(Element(envelope),profile,"scene",id);Check(parsed.Trust=="Verified","ES256 P1363 verified");
await Reject(()=>Task.FromResult(RemoteManifest.Parse(Element(new{manifest,signature=(string?)null}),profile,"scene")),"required rejects absent signature");
Check(RemoteManifest.Parse(Element(new{manifest,signature=(string?)null}),profile with{Signature=SignaturePolicy.Optional},"scene").Trust=="Unsigned","optional accepts unsigned");
await Reject(()=>Task.FromResult(RemoteManifest.Parse(Element(envelope),profile with{Signature=SignaturePolicy.Optional,PublicKeyPem=""},"scene")),"optional rejects unknown signing key");
string[] parts=signature.Split('.');byte[] badSig=key.SignData(Encoding.ASCII.GetBytes("not the message"),HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
await Reject(()=>Task.FromResult(RemoteManifest.Parse(Element(new{manifest,signature=parts[0]+"."+parts[1]+"."+B64(badSig)}),profile with{Signature=SignaturePolicy.Optional},"scene")),"optional rejects bad signature");
var tampered=JsonSerializer.Deserialize<Dictionary<string,JsonElement>>(JsonSerializer.Serialize(manifest))!;tampered["name"]=Element("Changed");
await Reject(()=>Task.FromResult(RemoteManifest.Parse(Element(new{manifest=tampered,signature}),profile,"scene")),"envelope tampering rejected");
await Reject(()=>Task.FromResult(RemoteManifest.Parse(Element(envelope),profile,"scene",Guid.NewGuid())),"wrong model identity rejected");
await Reject(()=>Task.FromResult((profile with{Url="http://test.invalid"}).BaseUri()),"HTTP blocked by default");
await Reject(()=>Task.FromResult((profile with{Url="https://name:secret@test.invalid"}).BaseUri()),"URL credentials rejected");
string root=Path.Combine(Path.GetTempPath(),"remote-smoke-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
try{
    string settings=Path.Combine(root,"servers.json");ServerProfiles.Save(settings,[profile]);Check(ServerProfiles.Load(settings).Single()==profile,"profile round trip");
    var handler=new FakeHandler();int contentCalls=0;bool corrupt=false,redirect=false;
    handler.Respond=req=>{
        if(req.RequestUri!.Host!="test.invalid"||req.Headers.Authorization?.Parameter!="fake-key")throw new Exception("Wrong origin/auth");
        string p=req.RequestUri.AbsolutePath;
        if(p=="/root/v1/info")return Json(new{version="0.1.0",signing=true,kid=profile.Fingerprint()});
        if(p=="/root/v1/scenes")return Json(new{items=new[]{envelope},total=1,offset=0,limit=6});
        if(p=="/root/v1/scenes/"+id)return Json(envelope);
        if(p=="/root/v1/scenes/"+id+"/content"){
            contentCalls++;if(redirect){var r=new HttpResponseMessage(HttpStatusCode.Redirect);r.Headers.Location=new Uri("https://wrong.invalid/");return r;}
            var data=content.ToArray();if(corrupt)data[0]^=1;return new(HttpStatusCode.OK){Content=new ByteArrayContent(data)};
        }throw new Exception("Unexpected route: "+p);
    };
    using var client=new RemoteClient(profile,Path.Combine(root,"cache"),handler);Check((await client.TestConnectionAsync()).Contains("0.1.0"),"connection probe");
    var page=await client.ListAsync("scene");Check(page.Items.Length==1&&page.Rejected==0,"list signed model");
    var item=page.Items[0];var a=await client.DownloadAsync(item);Check(!a.Cached&&File.ReadAllBytes(a.Path).SequenceEqual(content),"verified download");
    var b=await client.DownloadAsync(item);Check(b.Cached&&contentCalls==1,"cache rehash, no repeated download");
    File.WriteAllBytes(a.Path,new byte[content.Length]);await Reject(()=>client.DownloadAsync(item),"tampered cache refused");Directory.Delete(Path.GetDirectoryName(a.Path)!,true);
    corrupt=true;await Reject(()=>client.DownloadAsync(item),"tampered HTTP bytes refused");Check(!Directory.EnumerateDirectories(root,".partial-*",SearchOption.AllDirectories).Any(),"failed transfer staging cleaned");corrupt=false;
    redirect=true;await Reject(()=>client.DownloadAsync(item),"redirect refused");redirect=false;
    using var cancel=new CancellationTokenSource();cancel.Cancel();await Reject(()=>client.DownloadAsync(item,ct:cancel.Token),"cancelled request");
}finally{Directory.Delete(root,true);}
static HttpResponseMessage Json<T>(T value)=>new(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(value),Encoding.UTF8,"application/json")};
sealed class FakeHandler:HttpMessageHandler{public Func<HttpRequestMessage,HttpResponseMessage> Respond=null!;protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken){cancellationToken.ThrowIfCancellationRequested();return Task.FromResult(Respond(request));}}
