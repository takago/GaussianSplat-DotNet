#if GAUSSIANSPLAT_UNITY_GLB
using GaussianSplat.Unity.Compatibility;
#else
using System.Text.Json;
#endif
using System.Net.Http.Headers;
using System.Net;
using System.Globalization;
namespace GaussianSplat.Core.Remote;

/// <summary>Generation jobs using the same fixed-origin transport as the verified catalogue.</summary>
public sealed class HubGeneration {
    private readonly RemoteClient remote;
    public HubGeneration(RemoteClient remote)=>this.remote=remote??throw new ArgumentNullException(nameof(remote));
    public sealed record Choice(Guid Id,string Model,string Kind,string Input,string Format,bool Available,bool Mock) {
        public string Connection {get; init;} = "unknown";
        public bool Supported => (Kind, Input, Model, Format) is
            ("object", "image", "idol", "spz") or ("scene", "image", "unisharp", "spz") or
            ("object", "text", "gaussianart-static", "spz") or ("object", "text", "gaussianart-animated", "glb");
    }
    public sealed record Result(string Kind,Guid Id,string Format);
    private async Task<JsonElement> Json(string path,CancellationToken ct,HttpContent? body=null,HttpStatusCode? expected=null) {
        using var doc=await remote.Json(path,ct,body,expected).ConfigureAwait(false);
        RemoteManifest.Unique(doc.RootElement);return doc.RootElement.Clone();
    }
    public async Task<Choice[]> Choices(CancellationToken ct)
    {
        var root = await Json("v1/generators", ct).ConfigureAwait(false);
        if (!root.GetProperty("enabled").GetBoolean()) return [];
        return root.GetProperty("items").EnumerateArray().Select(x => new Choice(
            x.GetProperty("id").GetGuid(), x.GetProperty("model").GetString()!,
            x.GetProperty("kind").GetString()!, x.GetProperty("input").GetString()!,
            x.GetProperty("format").GetString()!, x.GetProperty("available").GetBoolean(),
            x.TryGetProperty("mock", out var mock) && mock.GetBoolean()){Connection=ConnectionOf(x)}).Where(x => x.Supported).ToArray();
    }

    private static string ConnectionOf(JsonElement x) => x.TryGetProperty("connection",out var state) && state.ValueKind==JsonValueKind.String && state.GetString() is string value && value is ("online" or "offline" or "error" or "unknown") ? value : "unknown";
    public sealed record ServiceState(Guid Id,string Connection,bool Available,string Name);
    private static string ServiceName(JsonElement x) => x.TryGetProperty("name",out var name)&&name.ValueKind==JsonValueKind.String ? new string((name.GetString()??"").Where(c=>!char.IsControl(c)).Take(80).ToArray()) : "";
    public sealed record Discovery(Choice[] Choices,ServiceState[] Services);
    private async Task<ServiceState[]> Services(CancellationToken ct) {
        var root=await Json("v1/services",ct).ConfigureAwait(false);
        var items=root.GetProperty("items");
        if(items.GetArrayLength()>16)throw new InvalidDataException("Too many registered generator services.");
        return items.EnumerateArray().Select(x=>new ServiceState(x.GetProperty("id").GetGuid(),ConnectionOf(x),x.GetProperty("available").GetBoolean(),ServiceName(x))).ToArray();
    }
    private async Task<ServiceState> TestService(Guid id,CancellationToken ct) {
        if(id==Guid.Empty)throw new ArgumentException("Invalid service ID.");
        using var body=new StringContent("{}",System.Text.Encoding.UTF8,"application/json");
        var x=await Json($"v1/services/{id:D}/test",ct,body,HttpStatusCode.OK).ConfigureAwait(false);
        if(x.GetProperty("id").GetGuid()!=id)throw new InvalidDataException("Wrong service ID.");
        return new ServiceState(id,ConnectionOf(x),x.GetProperty("available").GetBoolean(),ServiceName(x));
    }
    // Hub 0.7.1 expires discovery after 60 seconds. Refresh stale registrations,
    // never submit jobs here. Bound parallel probes; a failed service must not hide others.
    public async Task<Discovery> DiscoverAsync(CancellationToken ct,Action<string>? report=null) {
        var services=await Services(ct).ConfigureAwait(false);
        using var slots=new SemaphoreSlim(4);
        var refreshed=await Task.WhenAll(services.Select(async service=>{
            if(service.Available && service.Connection=="online")return service;
            await slots.WaitAsync(ct).ConfigureAwait(false);
            try {
                report?.Invoke($"Checking service {service.Id:D}...");
                try {return await TestService(service.Id,ct).ConfigureAwait(false);}
                catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
                catch(Exception e) when(e is HttpRequestException or OperationCanceledException or IOException){return service with {Connection="error",Available=false};}
            }finally{slots.Release();}
        })).ConfigureAwait(false);
        return new Discovery(await Choices(ct).ConfigureAwait(false),refreshed);
    }
    public async Task<Choice> ResolveAsync(Guid service,string model,CancellationToken ct,Action<string>? report=null) {
        var choice=(await Choices(ct).ConfigureAwait(false)).SingleOrDefault(x=>x.Id==service&&x.Model==model);
        if(choice!=null&&choice.Available&&choice.Connection=="online")return choice;
        report?.Invoke("Checking selected generator...");
        var state=await TestService(service,ct).ConfigureAwait(false);
        choice=(await Choices(ct).ConfigureAwait(false)).SingleOrDefault(x=>x.Id==service&&x.Model==model);
        if(choice==null||!choice.Available||state.Connection!="online")throw new InvalidOperationException($"Generator unavailable ({state.Connection}); refresh list or check Hub.");
        return choice;
    }
    // Timestamp is a naming convenience, not an idempotency key. Preserve exact
    // caller-provided names in Submit/SubmitImage; samples opt in explicitly.
    public static string MakeName(string baseName,bool appendTimestamp=true,DateTime? localTime=null) {
        string name=baseName.Trim();
        if(name.Length==0||name.Any(char.IsControl))throw new ArgumentException("Object name must be nonblank and contain no control characters.");
        if(appendTimestamp) {
            string suffix="_"+(localTime??DateTime.Now).ToString("yyyyMMdd_HHmmss_fff",CultureInfo.InvariantCulture);
            if(name.Length+suffix.Length>200)throw new ArgumentException("Object name is too long for timestamp suffix (200 characters total).");
            name+=suffix;
        }
        if(name.Length>200)throw new ArgumentException("Object name exceeds 200 characters.");
        return name;
    }
    public static string DescribeFailure(Exception e) {
        if(e is HubJobException || e is HubHttpException)return e.Message;
        if(e.InnerException is HubHttpException http)return e.Message+" "+http.Message;
        // Only local, authored errors are shown; do not expose provider responses,
        // request URLs, credentials, prompts, or arbitrary exception text.
        if(e is InvalidOperationException && (e.Message.StartsWith("Generator unavailable (",StringComparison.Ordinal)||e.Message.StartsWith("Submission not confirmed.",StringComparison.Ordinal)||e.Message=="Generator choice changed; list again."))return e.Message;
        if(e is ArgumentException && e.Message.StartsWith("Object name",StringComparison.Ordinal))return e.Message;
        return e.GetType().Name+"; inspect Hub history before retrying.";
    }

    public async Task<Guid> Submit(Choice choice, string name, string prompt, CancellationToken ct)
    {
        if (!choice.Supported || !choice.Available || choice.Id==Guid.Empty || string.IsNullOrWhiteSpace(name) ||
            name.Length > 200 || string.IsNullOrWhiteSpace(prompt) || prompt.Length > 4000)
            throw new ArgumentException("Invalid or unavailable generator, name or prompt.");
        var fields = new Dictionary<string, string> { ["service_id"] = choice.Id.ToString("D"),
            ["model"] = choice.Model, ["name"] = name,
            [choice.Input == "image" ? "source_prompt" : "prompt"] = prompt };
        // Omit refine_prompt: Hub selects its default for text-to-image pipelines.
        ct.ThrowIfCancellationRequested();
        // Exactly ONE submission. If its outcome is ambiguous, inspect Hub history;
        // API v1 has no public submission idempotency key. Never retry automatically.
        try
        {
            using var form = new FormUrlEncodedContent(fields);
            var job = await Json("v1/jobs", ct, form).ConfigureAwait(false);
            var id = job.GetProperty("id").GetGuid();
            if (id == Guid.Empty) throw new InvalidDataException("Empty job ID.");
            return id;
        }
        catch (Exception e) { throw new InvalidOperationException("Submission not confirmed. Inspect Hub job history before retrying.", e); }
    }

    /// <summary>Submit one JPEG/PNG snapshot to Idol. No retries; the caller owns the bytes until completion.</summary>
    public async Task<Guid> SubmitImage(Choice choice,string name,byte[] image,string mediaType,CancellationToken ct) {
        if(!choice.Supported||!choice.Available||choice.Id==Guid.Empty||choice.Model!="idol"||choice.Input!="image"||string.IsNullOrWhiteSpace(name)||name.Length>200||image==null||image.Length==0||image.Length>32*1024*1024||mediaType is not ("image/jpeg" or "image/png"))throw new ArgumentException("Invalid Idol image request.");
        ct.ThrowIfCancellationRequested();
        using var form=new MultipartFormDataContent();
        form.Add(new StringContent(choice.Id.ToString("D")),"service_id");
        form.Add(new StringContent(choice.Model),"model");form.Add(new StringContent(name),"name");
        var part=new ByteArrayContent(image);part.Headers.ContentType=new MediaTypeHeaderValue(mediaType);
        form.Add(part,"image",mediaType=="image/png"?"snapshot.png":"snapshot.jpg");
        try {
            var job=await Json("v1/jobs",ct,form).ConfigureAwait(false);var id=job.GetProperty("id").GetGuid();
            if(id==Guid.Empty)throw new InvalidDataException("Empty job ID.");return id;
        }catch(Exception e){throw new InvalidOperationException("Submission not confirmed. Inspect Hub job history before retrying.",e);}
    }
    public async Task<Result> Wait(Guid id, Action<string> report, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromMinutes(30));
        var token = deadline.Token;
        string? previous = null;
        while (true)
        {
            var job = await Json($"v1/jobs/{id:D}", token).ConfigureAwait(false);
            if (job.GetProperty("id").GetGuid() != id) throw new InvalidDataException("Wrong job ID.");
            string status = job.GetProperty("status").GetString() ?? "";
            if(status is not ("queued" or "running" or "completed" or "failed" or "cancelled"))throw new InvalidDataException("Unknown job state.");
            // Only show bounded, printable phase text; never print job prompts or errors.
            string phase = job.TryGetProperty("phase", out var phaseValue) && phaseValue.ValueKind == JsonValueKind.String
                ? new string((phaseValue.GetString() ?? "").Where(c => !char.IsControl(c)).Take(80).ToArray()) : "";
            string progress = string.IsNullOrEmpty(phase) ? $"Job {status}" : $"Job {status}: {phase}";
            if (progress != previous) { report(progress); previous = progress; }
            switch (status)
            {
                case "queued": case "running": break;
                case "completed":
                    var r = job.GetProperty("result");
                    var result = new Result(r.GetProperty("kind").GetString()!, r.GetProperty("id").GetGuid(), r.GetProperty("format").GetString()!);
                    if (result.Id != id || result.Kind is not ("scene" or "object") || result.Format is not ("spz" or "glb"))
                        throw new InvalidDataException("Invalid job result reference.");
                    return result;
                case "failed": case "cancelled":
                    string error=job.TryGetProperty("error",out var errorValue)&&errorValue.ValueKind==JsonValueKind.String?errorValue.GetString()??"":"";
                    // Hub publishes machine error codes; do not echo arbitrary text.
                    if(error.Length>80||error.Any(c=>!(c>='a'&&c<='z'||c>='0'&&c<='9'||c=='_')))error="";
                    throw new HubJobException(id,status,error);
                default: throw new InvalidDataException("Unknown job state.");
            }
            await Task.Delay(TimeSpan.FromSeconds(2), token).ConfigureAwait(false);
        }
    }
}

/// <summary>HTTP status without potentially sensitive server response bodies.</summary>
public sealed class HubHttpException : HttpRequestException {
    public int Code {get;}
    public HubHttpException(int code):base($"Server HTTP {code}."){Code=code;}
}
public sealed class HubJobException : InvalidOperationException {
    public Guid JobId {get;}
    public string ErrorCode {get;}
    internal HubJobException(Guid id,string status,string code):base($"Job {id:D} {status}"+(code.Length==0?".":": "+code+".")+(code=="duplicate_content_name"?" Choose a different Object name.":" Inspect Hub job history.")){JobId=id;ErrorCode=code;}
}
