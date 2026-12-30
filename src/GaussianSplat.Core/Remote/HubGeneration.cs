#if GAUSSIANSPLAT_UNITY_GLB
using GaussianSplat.Unity.Compatibility;
#else
using System.Text.Json;
#endif
using System.Net.Http.Headers;
namespace GaussianSplat.Core.Remote;

/// <summary>Generation jobs using the same fixed-origin transport as the verified catalogue.</summary>
public sealed class HubGeneration {
    private readonly RemoteClient remote;
    public HubGeneration(RemoteClient remote)=>this.remote=remote??throw new ArgumentNullException(nameof(remote));
    public sealed record Choice(Guid Id,string Model,string Kind,string Input,string Format,bool Available,bool Mock) {
        public bool Supported => (Kind, Input, Model, Format) is
            ("object", "image", "idol", "spz") or ("scene", "image", "unisharp", "spz") or
            ("object", "text", "gaussianart-static", "spz") or ("object", "text", "gaussianart-animated", "glb");
    }
    public sealed record Result(string Kind,Guid Id,string Format);
    private async Task<JsonElement> Json(string path,CancellationToken ct,HttpContent? body=null) {
        using var doc=await remote.Json(path,ct,body).ConfigureAwait(false);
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
            x.TryGetProperty("mock", out var mock) && mock.GetBoolean())).Where(x => x.Supported).ToArray();
    }

    public async Task<Guid> Submit(Choice choice, string name, string prompt, CancellationToken ct)
    {
        if (!choice.Supported || !choice.Available || choice.Id==Guid.Empty || string.IsNullOrWhiteSpace(name) ||
            name.Length > 200 || string.IsNullOrWhiteSpace(prompt) || prompt.Length > 4000)
            throw new ArgumentException("Invalid or unavailable generator, name or prompt.");
        var fields = new Dictionary<string, string> { ["service_id"] = choice.Id.ToString("D"),
            ["model"] = choice.Model, ["name"] = name,
            [choice.Input == "image" ? "source_prompt" : "prompt"] = prompt };
        if (choice.Input == "image") fields["refine_prompt"] = "false";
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
                case "failed": case "cancelled": throw new InvalidOperationException($"Job {status}; inspect Hub job history.");
                default: throw new InvalidDataException("Unknown job state.");
            }
            await Task.Delay(TimeSpan.FromSeconds(2), token).ConfigureAwait(false);
        }
    }
}
