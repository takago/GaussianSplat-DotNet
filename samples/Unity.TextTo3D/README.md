# Unity.TextTo3D

A prompt -> Hub -> checked SPZ/GLB -> Unity Object demo. No direct LLM
or image-provider credentials. Requires a registered available generator and a
Hub administrator key in the saved profile or process environment. See [Unity.Hub](../Unity.Hub/README.md).

1. Install the UPM Examples sample or update an existing source-installed project (see [Unity guide](../../docs/UNITY.md)).
2. Use GaussianSplat > Hub Settings to test and save a server, then choose
   GaussianSplat > Samples > Text to 3D (Hub), then Play.
3. The sample automatically discovers generators at startup. List / refresh generators
   also checks stale registrations. Select an Object service and model (connection and mock labeled),
   enter a name and prompt, and explicitly press Generate on Hub (new job).
   Append timestamp defaults to on; disable it for exact names.
4. The job ID is shown and logged. Polling, signature verification, download, decode
   and rendering are automatic. Existing model continues to play until replacement.
5. Cancel local wait does not cancel the server job. Copy the job ID, use Resume
   existing job to continue without a new POST. If submission was not confirmed,
   inspect Hub history before retrying. No auto-submit on startup or auto-retry.

Choices: `gaussianart-animated` (animated GLB), `gaussianart-static` (SPZ),
`idol` (text to image to SPZ). No Scene generators in this Unity sample.
The GUI is a small demonstration, not a full content browser. Japanese IMGUI font
coverage depends on Unity/project settings. In your own C# application, the actual
operations are these (choice obtained from Jobs.DiscoverAsync / ResolveAsync; ct is a cancellation token):

```csharp
using var hub = GaussianHubClient.FromSettings();
var name = HubGeneration.MakeName("Magic circle");
var jobId = await hub.Jobs.Submit(choice, name, prompt, ct);
// Persist jobId before waiting; it permits resume without another submission.
var file = await hub.Objects.WaitAsync(jobId, Console.WriteLine, ct, expectedFormat: choice.Format);
var model = await hub.DisplayDownloadedAsync(file, gaussianShader, ct: ct);
```

All Unity creation/loading APIs must be called on Unity's main thread. Progress callbacks
from the shared Hub API may execute on a worker; marshal UI updates to the Unity thread.
GPU upload can still take time on the frame thread. The shared generation API is also
available in ordinary .NET 10/StereoKit code; see `samples/StereoKit.TextTo3D`.
