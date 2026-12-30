using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GaussianSplat.Core.Remote;

static void Check(bool condition,string name) { if(!condition)throw new Exception(name); Console.WriteLine("PASS: "+name); }
static async Task Reject(Func<Task> action,string name) { try { await action(); } catch(Exception e) when(e is InvalidDataException or CryptographicException or HttpRequestException or InvalidOperationException or OperationCanceledException or FormatException or ArgumentException or Newtonsoft.Json.JsonException) { Check(true,name);return; } throw new Exception("Accepted: "+name); }
static HttpResponseMessage Json(string data,HttpStatusCode status=HttpStatusCode.OK)=>new(status){Content=new StringContent(data,Encoding.UTF8,"application/json")};
static string B64(byte[] data)=>Convert.ToBase64String(data).TrimEnd('=').Replace('+','-').Replace('/','_');
string root=Path.Combine(Path.GetTempPath(),"unity-hub-test-"+Guid.NewGuid().ToString("N"));
try {
    // Actual signed Python Hub fixture; tests Unity-compatible code under .NET, not the Unity runtime.
    var fixture=JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"server-fixture.json")))!;
    var actualProfile=new ServerProfile{Url="https://test.invalid",Signature=SignaturePolicy.Required,PublicKeyPem=fixture["publicKeyPem"]!.GetValue<string>()};
    var envelope=fixture["envelope"]!;Guid fixtureId=Guid.Parse(envelope["manifest"]!["id"]!.GetValue<string>());
    using(var real=new RemoteClient(actualProfile,root,new FakeHandler(_=>Json(envelope.ToJsonString())))) {
        var m=await real.DetailAsync("scene",fixtureId);Check(m.Trust=="Verified","Python Hub ES256 fixture / managed crypto");
    }
    using var key=ECDsa.Create(ECCurve.NamedCurves.nistP256);
    var profile=new ServerProfile{Url="https://test.invalid/root",ApiKey="test-key",Signature=SignaturePolicy.Required,PublicKeyPem=key.ExportSubjectPublicKeyInfoPem()};
    Check(profile.Fingerprint()==Convert.ToHexStringLower(SHA256.HashData(key.ExportSubjectPublicKeyInfo())),"P-256 SPKI fingerprint parity");
    var id=Guid.NewGuid();var service=Guid.NewGuid();byte[] bytes=Encoding.UTF8.GetBytes("fixture bytes; transport only");
    string Sign(string body) { string a=B64(JsonSerializer.SerializeToUtf8Bytes(new{alg="ES256",typ="JWS",kid=profile.Fingerprint()})),b=B64(Encoding.UTF8.GetBytes(body));return a+"."+b+"."+B64(key.SignData(Encoding.ASCII.GetBytes(a+"."+b),HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation)); }
    string manifest=JsonSerializer.Serialize(new{schema="gaussiansplat.manifest.v1",id,kind="object",revision=1,name="Demo",format="spz",animated=false,gaussian_count=3,coordinate_system="RDF",stored_coordinate_system="RUB",files=new{content=new{filename="model.spz",bytes=bytes.Length,sha256=Convert.ToHexStringLower(SHA256.HashData(bytes))}}});
    string signed="{\"manifest\":"+manifest+",\"signature\":"+JsonSerializer.Serialize(Sign(manifest))+"}";
    string detail=signed; bool corrupt=false,redirect=false,badResult=false;int posts=0,downloads=0;string posted="",media="";
    var handler=new FakeHandler(req=>{
        Check(req.RequestUri!.Host=="test.invalid"&&req.Headers.Authorization?.Parameter=="test-key","fixed origin and bearer");
        var route=req.RequestUri.AbsolutePath;
        if(route=="/root/v1/info")return Json(JsonSerializer.Serialize(new{version="0.7.1",signing=true,kid=profile.Fingerprint()}));
        if(route=="/root/v1/objects")return Json("{\"items\":["+detail+"],\"total\":1,\"offset\":0}");
        if(route=="/root/v1/objects/"+id)return Json(detail);
        if(route=="/root/v1/objects/"+id+"/content") {downloads++;if(redirect)return new HttpResponseMessage(HttpStatusCode.Redirect){Headers={Location=new Uri("https://other.invalid/")}};return new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(corrupt?new byte[bytes.Length]:bytes)};}
        if(route=="/root/v1/generators")return Json(JsonSerializer.Serialize(new{enabled=true,items=new[]{new{id=service,model="idol",kind="object",input="image",format="spz",available=true,mock=false}}}));
        if(route=="/root/v1/jobs"&&req.Method==HttpMethod.Post){posts++;posted=req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();media=req.Content.Headers.ContentType!.MediaType!;return Json(JsonSerializer.Serialize(new{id}),HttpStatusCode.Accepted);}
        if(route=="/root/v1/jobs/"+id)return Json(JsonSerializer.Serialize(new{id,status="completed",phase="done",result=new{id=badResult?Guid.NewGuid():id,kind="object",format="spz"}}));
        throw new InvalidOperationException("Unexpected test route");
    });
    using var client=new RemoteClient(profile,root,handler);var hub=new HubObjects(client);
    Check((await client.TestConnectionAsync()).Contains("0.7.1"),"Hub info + pinned key");
    Check((await hub.ListAsync()).Items.Length==1,"signed list");
    var file=await hub.DownloadAsync(id);Check(!file.Cached&&File.ReadAllBytes(file.Path).SequenceEqual(bytes),"verified download");
    Check((await hub.DownloadAsync(id)).Cached&&downloads==1,"verified cache");
    File.WriteAllBytes(file.Path,new byte[bytes.Length]);await Reject(()=>hub.DownloadAsync(id),"damaged cache rejected");Directory.Delete(Path.GetDirectoryName(file.Path)!,true);
    corrupt=true;await Reject(()=>hub.DownloadAsync(id),"corrupted transfer rejected");corrupt=false;
    redirect=true;await Reject(()=>hub.DownloadAsync(id),"redirect rejected");redirect=false;
    detail=signed.Replace("\"Demo\"","\"Tampered\"");await Reject(()=>hub.DownloadAsync(id),"envelope tampering rejected");
    detail="{\"manifest\":"+manifest+",\"signature\":null}";await Reject(()=>hub.DownloadAsync(id),"unsigned rejected");
    detail=signed.Replace("\"revision\":1","\"revision\":1,\"revision\":1");await Reject(()=>hub.DownloadAsync(id),"duplicate JSON rejected");detail=signed;
    var choice=(await hub.Jobs.Choices(default)).Single();Check(choice.Model=="idol","generator discovery");
    Check(await hub.Jobs.Submit(choice,"Demo","A blue toy",default)==id&&posts==1&&posted.Contains("source_prompt=")&&media=="application/x-www-form-urlencoded","text POST once");
    Check(await hub.Jobs.SubmitImage(choice,"Photo",new byte[]{255,216,255,217},"image/jpeg",default)==id&&posts==2&&posted.Contains("snapshot.jpg")&&media=="multipart/form-data","image POST once");
    Check((await hub.WaitAsync(id,_=>{},expectedFormat:"spz")).Manifest.Id==id&&posts==2,"resume does not submit");
    badResult=true;await Reject(()=>hub.WaitAsync(id,_=>{}),"wrong job result rejected");badResult=false;
    using var cts=new CancellationTokenSource();cts.Cancel();await Reject(()=>hub.DownloadAsync(id,cts.Token),"cancellation");
    Check(!Directory.EnumerateDirectories(root,".partial-*",SearchOption.AllDirectories).Any(),"no staging leaks");
} finally { if(Directory.Exists(root))Directory.Delete(root,true); }
sealed class FakeHandler(Func<HttpRequestMessage,HttpResponseMessage> respond):HttpMessageHandler {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken){cancellationToken.ThrowIfCancellationRequested();return Task.FromResult(respond(request));}
}
