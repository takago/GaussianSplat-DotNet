# Unity.CameraTo3D

USB camera -> one JPEG -> Hub Idol -> verified SPZ -> Unity Object. The display
keeps running while the job executes. Camera feed stays local until an explicit
submission. Be sure the photograph contains only content you intend to send.

Use the Hub connection setup in [Unity.Hub](../Unity.Hub/README.md). Configure
Idol on Hub and refresh capabilities. In Unity choose GaussianSplat > Samples >
Camera to 3D (Idol), then Play. List generators and select an available Idol service.
Start / restart camera, wait for the preview, then Capture and submit to Hub.
Use Next camera if needed. The displayed preview is raw; the transmitted snapshot
corrects vertical mirroring and 90-degree rotations. Stop camera releases the device.
If the Unity camera backend is unavailable (including possible Linux device issues),
enter the absolute path of a trusted local JPEG/PNG and press Send photo and generate.
For example, on Linux with ffmpeg and an available V4L2 device:

```bash
ffmpeg -f v4l2 -i /dev/video0 -frames:v 1 /tmp/gs-photo.jpg
```

Only one snapshot is sent (max 32 MiB); no continuous upload. Use a neutral background,
place the object well inside the frame. Idol estimates occluded geometry, so this is
not metric reconstruction. Android/Quest camera permissions and SDK integration are
not implemented by this desktop sample. No USB camera or Hub job was tested in the
patch-creation environment.

Unity C# (main thread; a started WebCamTexture and available Idol `choice`):

```csharp
using var hub = GaussianHubClient.FromEnvironment();
byte[] image = GaussianCameraCapture.CaptureJpeg(camera);
var jobId = await hub.Jobs.SubmitImage(choice, "Photo Object", image, "image/jpeg", ct);
var file = await hub.Objects.WaitAsync(jobId, Console.WriteLine, ct, expectedFormat: "spz");
var model = await GaussianHubClient.DisplayAsync(file, gaussianShader, ct: ct);
```

For an image from an external camera service use its JPEG/PNG bytes instead.
Do not serialize Hub administrator keys into scene/prefab/assets. See
[TextTo3D](../Unity.TextTo3D/README.md) for job resume, cancellation and callbacks.
