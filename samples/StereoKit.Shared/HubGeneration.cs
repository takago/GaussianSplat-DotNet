using GaussianSplat.Core.Remote;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

// Sample-only REST calls for the generation endpoints missing from RemoteClient
// in v0.2.3. Existing RemoteClient handles ALL catalogue and asset verification.
internal sealed class HubGeneration : IDisposable
{
    private readonly HttpClient http;
    internal sealed record Choice(Guid Id, string Model, string Kind, string Input, string Format, bool Available, bool Mock)
    {
        internal bool Supported => (Kind, Input, Model) is
            ("object", "image", "idol") or ("scene", "image", "unisharp") or
            ("object", "text", "gaussianart-static" or "gaussianart-animated");
    }
    internal sealed record Result(string Kind, Guid Id, string Format);

    internal HubGeneration(ServerProfile profile)
    {
        http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false,
            AutomaticDecompression = DecompressionMethods.None })
        { BaseAddress = profile.BaseUri(), Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", profile.ApiKey);
    }
    public void Dispose() => http.Dispose();

    private async Task<JsonElement> Json(string path, CancellationToken ct, HttpContent? body = null)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var request = new HttpRequestMessage(body is null ? HttpMethod.Get : HttpMethod.Post, path) { Content = body };
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        if (response.StatusCode != (body is null ? HttpStatusCode.OK : HttpStatusCode.Accepted))
            throw new HttpRequestException($"Hub HTTP {(int)response.StatusCode}.");
        const int cap = 1024 * 1024;
        if (response.Content.Headers.ContentLength > cap || response.Content.Headers.ContentEncoding.Count != 0)
            throw new InvalidDataException("Invalid Hub JSON response headers.");
        using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        using var output = new MemoryStream();
        byte[] buffer = new byte[16 * 1024];
        int n;
        while ((n = await stream.ReadAsync(buffer.AsMemory(), timeout.Token)) != 0)
        {
            if (output.Length + n > cap) throw new InvalidDataException("Hub JSON exceeds 1 MiB.");
            output.Write(buffer, 0, n);
        }
        using var document = JsonDocument.Parse(output.ToArray());
        return document.RootElement.Clone();
    }

    internal async Task<Choice[]> Choices(CancellationToken ct)
    {
        var root = await Json("v1/generators", ct);
        if (!root.GetProperty("enabled").GetBoolean()) return [];
        return root.GetProperty("items").EnumerateArray().Select(x => new Choice(
            x.GetProperty("id").GetGuid(), x.GetProperty("model").GetString()!,
            x.GetProperty("kind").GetString()!, x.GetProperty("input").GetString()!,
            x.GetProperty("format").GetString()!, x.GetProperty("available").GetBoolean(),
            x.TryGetProperty("mock", out var mock) && mock.GetBoolean())).Where(x => x.Supported).ToArray();
    }

    internal async Task<Guid> Submit(Choice choice, string name, string prompt, CancellationToken ct)
    {
        if (!choice.Supported || !choice.Available || string.IsNullOrWhiteSpace(name) ||
            name.Length > 200 || string.IsNullOrWhiteSpace(prompt) || prompt.Length > 4000)
            throw new ArgumentException("Invalid or unavailable generator, name or prompt.");
        var fields = new Dictionary<string, string> { ["service_id"] = choice.Id.ToString("D"),
            ["model"] = choice.Model, ["name"] = name,
            [choice.Input == "image" ? "source_prompt" : "prompt"] = prompt };
        if (choice.Input == "image") fields["refine_prompt"] = "false";
        // Exactly ONE submission. If its outcome is ambiguous, inspect Hub history;
        // API v1 has no public submission idempotency key. Never retry automatically.
        try
        {
            using var form = new FormUrlEncodedContent(fields);
            var job = await Json("v1/jobs", ct, form);
            var id = job.GetProperty("id").GetGuid();
            if (id == Guid.Empty) throw new InvalidDataException("Empty job ID.");
            return id;
        }
        catch { Console.Error.WriteLine("Submission not confirmed. Inspect Hub job history before retrying."); throw; }
    }

    internal async Task<Result> Wait(Guid id, Action<string> report, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromMinutes(30));
        var token = deadline.Token;
        string? previous = null;
        while (true)
        {
            var job = await Json($"v1/jobs/{id:D}", token);
            if (job.GetProperty("id").GetGuid() != id) throw new InvalidDataException("Wrong job ID.");
            string status = job.GetProperty("status").GetString() ?? "";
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
            await Task.Delay(TimeSpan.FromSeconds(2), token);
        }
    }
}
