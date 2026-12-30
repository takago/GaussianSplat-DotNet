using System.Net;
using System.Net.Sockets;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GaussianSplat.Core.Remote;

static void Check(bool condition,string name) { if(!condition)throw new Exception(name); Console.WriteLine("PASS: "+name); }
static async Task Reject(Func<Task> action,string name) { try { await action(); } catch(Exception e) when(e is InvalidDataException or CryptographicException or HttpRequestException or InvalidOperationException or OperationCanceledException or FormatException or ArgumentException or Newtonsoft.Json.JsonException) { Check(true,name);return; } throw new Exception("Accepted: "+name); }
static async Task CheckTlsTransport(ServerProfile profile,string cacheRoot,string responseBody)
{
    using var rsa=RSA.Create(2048);
    var request=new CertificateRequest("CN=GaussianSplat Local Test",rsa,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
    var san=new SubjectAlternativeNameBuilder();san.AddIpAddress(IPAddress.Loopback);request.CertificateExtensions.Add(san.Build());
    using var certificate=request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5),DateTimeOffset.UtcNow.AddMinutes(30));
    async Task One(bool verify)
    {
        using var cts=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
        var uri=$"https://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";
        var server=Task.Run(async ()=>{
            try {
                using var socket=await listener.AcceptTcpClientAsync(cts.Token);
                using var tls=new SslStream(socket.GetStream());
                await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions{ServerCertificate=certificate},cts.Token);
                using var reader=new StreamReader(tls,Encoding.ASCII,leaveOpen:true);
                while(true){var line=await reader.ReadLineAsync(cts.Token);if(string.IsNullOrEmpty(line))break;}
                byte[] body=Encoding.UTF8.GetBytes(responseBody);
                byte[] headers=Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
                await tls.WriteAsync(headers,cts.Token);await tls.WriteAsync(body,cts.Token);await tls.FlushAsync(cts.Token);
            }
            catch(Exception e) when(verify && (e is IOException or AuthenticationException or OperationCanceledException or SocketException)) { }
        });
        try {
            using var client=new RemoteClient(profile with {Url=uri,VerifyTls=verify},cacheRoot);
            if(verify) {
                try {await client.TestConnectionAsync(cts.Token);throw new Exception("Trusted an unknown self-signed certificate");}
                catch(HttpRequestException e) when(e.InnerException is AuthenticationException) {Check(true,"real HTTPS: default rejects self-signed certificate");}
            } else {
                Check((await client.TestConnectionAsync(cts.Token)).Contains("0.7.1"),"real HTTPS: explicit TLS bypass accepts self-signed certificate");
            }
        }
        finally {cts.Cancel();listener.Stop();await server;}
    }
    await One(true);await One(false);
}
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
    Check(actualProfile.VerifyTls,"TLS validation defaults ON");
    await CheckTlsTransport(actualProfile,root,JsonSerializer.Serialize(new{version="0.7.1",signing=true,kid=actualProfile.Fingerprint()}));
    var devProfile=actualProfile with {VerifyTls=false};
    using(var real=new RemoteClient(devProfile,root,new FakeHandler(_=>Json(envelope.ToJsonString())))) {
        Check((await real.DetailAsync("scene",fixtureId)).Trust=="Verified","explicit TLS bypass does not bypass ES256");
    }
    var unsignedEnvelope=JsonNode.Parse(envelope.ToJsonString())!.AsObject();unsignedEnvelope["signature"]=null;
    using(var real=new RemoteClient(devProfile,root,new FakeHandler(_=>Json(unsignedEnvelope.ToJsonString())))) {
        await Reject(()=>real.DetailAsync("scene",fixtureId),"TLS bypass still rejects unsigned manifests");
    }
    await Reject(()=>Task.FromResult((devProfile with {Signature=SignaturePolicy.Disabled}).BaseUri()),"Unity cannot disable model signatures with TLS bypass");
    await Reject(()=>Task.FromResult((devProfile with {Url="http://test.invalid"}).BaseUri()),"TLS bypass does not permit plain HTTP");
    using var key=ECDsa.Create(ECCurve.NamedCurves.nistP256);
    var profile=new ServerProfile{Url="https://test.invalid/root",ApiKey="test-key",Signature=SignaturePolicy.Required,PublicKeyPem=key.ExportSubjectPublicKeyInfoPem()};
    Check(profile.Fingerprint()==Convert.ToHexStringLower(SHA256.HashData(key.ExportSubjectPublicKeyInfo())),"P-256 SPKI fingerprint parity");
    var id=Guid.NewGuid();var service=Guid.NewGuid();byte[] bytes=Encoding.UTF8.GetBytes("fixture bytes; transport only");
    string Sign(string body) { string a=B64(JsonSerializer.SerializeToUtf8Bytes(new{alg="ES256",typ="JWS",kid=profile.Fingerprint()})),b=B64(Encoding.UTF8.GetBytes(body));return a+"."+b+"."+B64(key.SignData(Encoding.ASCII.GetBytes(a+"."+b),HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation)); }
    string manifest=JsonSerializer.Serialize(new{schema="gaussiansplat.manifest.v1",id,kind="object",revision=1,name="Demo",format="spz",animated=false,gaussian_count=3,coordinate_system="RDF",stored_coordinate_system="RUB",files=new{content=new{filename="model.spz",bytes=bytes.Length,sha256=Convert.ToHexStringLower(SHA256.HashData(bytes))}}});
    string signed="{\"manifest\":"+manifest+",\"signature\":"+JsonSerializer.Serialize(Sign(manifest))+"}";
    string detail=signed; bool corrupt=false,redirect=false,badResult=false;int posts=0,downloads=0,probes=0;bool stale=false,offline=false,jobFailed=false,postRejected=false;string posted="",media="";
    var handler=new FakeHandler(req=>{
        Check(req.RequestUri!.Host=="test.invalid"&&req.Headers.Authorization?.Parameter=="test-key","fixed origin and bearer");
        var route=req.RequestUri.AbsolutePath;
        if(route=="/root/v1/info")return Json(JsonSerializer.Serialize(new{version="0.7.1",signing=true,kid=profile.Fingerprint()}));
        if(route=="/root/v1/objects")return Json("{\"items\":["+detail+"],\"total\":1,\"offset\":0}");
        if(route=="/root/v1/objects/"+id)return Json(detail);
        if(route=="/root/v1/objects/"+id+"/content") {downloads++;if(redirect)return new HttpResponseMessage(HttpStatusCode.Redirect){Headers={Location=new Uri("https://other.invalid/")}};return new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(corrupt?new byte[bytes.Length]:bytes)};}
        if(route=="/root/v1/services")return Json(JsonSerializer.Serialize(new{items=new[]{new{id=service,name="Idol",connection=stale?"unknown":offline?"offline":"online",available=!stale&&!offline}}}));
        if(route=="/root/v1/services/"+service+"/test") {Check(req.Method==HttpMethod.Post,"service test uses POST");probes++;stale=false;return Json(JsonSerializer.Serialize(new{id=service,name="Idol",connection=offline?"offline":"online",available=!offline}));}
        if(route=="/root/v1/generators") {
            if(stale)return Json("{\"enabled\":false,\"items\":[]}");
            return Json(JsonSerializer.Serialize(new{enabled=true,items=new[]{new{id=service,model="idol",kind="object",input="image",format="spz",available=!offline,mock=false,connection=offline?"offline":"online"}}}));
        }
        if(route=="/root/v1/jobs"&&req.Method==HttpMethod.Post){posts++;posted=req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();media=req.Content.Headers.ContentType!.MediaType!;return postRejected?Json("{}",HttpStatusCode.UnprocessableEntity):Json(JsonSerializer.Serialize(new{id}),HttpStatusCode.Accepted);}
        if(route=="/root/v1/jobs/"+id&&jobFailed)return Json(JsonSerializer.Serialize(new{id,status="failed",phase="failed",error="duplicate_content_name"}));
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
    // Refresh 0.7.1 cache without submitting a job; unavailable advertised models remain visible.
    stale=true;var discovery=await hub.Jobs.DiscoverAsync(default);
    Check(discovery.Choices.Single().Available&&probes==1&&posts==2,"stale discovery refresh (HTTP 200, no generation POST)");
    await hub.Jobs.DiscoverAsync(default);Check(probes==1,"fresh service is not probed again");
    stale=true;Check((await hub.Jobs.ResolveAsync(service,"idol",default)).Available&&probes==2&&posts==2,"selected model refreshed before submission");
    offline=true;var offlineList=await hub.Jobs.DiscoverAsync(default);
    Check(!offlineList.Choices.Single().Available&&offlineList.Services.Single().Connection=="offline","unavailable generator remains visible");
    await Reject(()=>hub.Jobs.ResolveAsync(service,"idol",default),"offline generator rejected");Check(posts==2,"offline check did not submit");offline=false;
    Check(HubGeneration.MakeName(" Demo ",true,new DateTime(2026,12,30,23,17,5,123))=="Demo_20261230_231705_123","timestamp naming");
    Check(HubGeneration.MakeName("Demo",false)=="Demo","timestamp opt out");
    await Reject(()=>Task.FromResult(HubGeneration.MakeName(new string('x',200))),"timestamp length limit");
    jobFailed=true;try {await hub.Jobs.Wait(id,_=>{},default);throw new Exception("Accepted failed job");}
    catch(HubJobException e){Check(e.ErrorCode=="duplicate_content_name"&&e.JobId==id&&e.Message.Contains("Choose a different Object name"),"job error code and ID preserved");}jobFailed=false;
    postRejected=true;try {await hub.Jobs.Submit(choice,"Demo","A toy",default);throw new Exception("Accepted rejected submission");}
    catch(InvalidOperationException e){Check(HubGeneration.DescribeFailure(e).Contains("HTTP 422")&&posts==3,"HTTP rejection shown; no retry");}postRejected=false;
    badResult=true;await Reject(()=>hub.WaitAsync(id,_=>{}),"wrong job result rejected");badResult=false;
    using var cts=new CancellationTokenSource();cts.Cancel();await Reject(()=>hub.DownloadAsync(id,cts.Token),"cancellation");
    Check(!Directory.EnumerateDirectories(root,".partial-*",SearchOption.AllDirectories).Any(),"no staging leaks");
} finally { if(Directory.Exists(root))Directory.Delete(root,true); }
sealed class FakeHandler(Func<HttpRequestMessage,HttpResponseMessage> respond):HttpMessageHandler {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken){cancellationToken.ThrowIfCancellationRequested();return Task.FromResult(respond(request));}
}
