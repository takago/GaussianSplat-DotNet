# Unity.ImageTo3D

Local JPEG/PNG or USB camera -> Hub Idol -> verified SPZ -> Unity Object.
Use the Hub connection setup in [Unity.Hub](../Unity.Hub/README.md).
In Unity choose **GaussianSplat > Samples > Image to 3D (Hub)**, then Play.
The sample discovers registered services on startup; List / refresh generators
checks stale registrations without a separate WebUI connection test.

1. Choose Idol. An unavailable advertised model is labeled and checked again before submission.
2. Click Browse image (Unity Editor) or enter a local path and click Open image.
   Alternatively Start camera, wait for the live view, and click Capture photo (local only).
3. Check the selected still-image preview. No image is uploaded until Generate 3D Object.
4. Enter a base name. Append timestamp defaults to on (`yyyyMMdd_HHmmss_fff`, local time).
5. Click Generate 3D Object. Copy the accepted Job UUID if you need to resume.
   Failed jobs display the Hub error code; HTTP rejections show the status number.
6. Stop releases the camera; Clear selected image releases the preview.

The file picker uses Unity Editor APIs; standalone builds retain local path entry.
The camera preview is raw; the selected snapshot corrects rotation and vertical mirroring.
For example, on Linux with ffmpeg and an available V4L2 device:

```bash
ffmpeg -f v4l2 -i /dev/video0 -frames:v 1 /tmp/gs-photo.jpg
```

Only one snapshot is sent (max 32 MiB); no continuous upload. Use a neutral background,
place the object well inside the frame. Idol estimates occluded geometry, so this is
not metric reconstruction. Android/Quest camera permissions and SDK integration are
not implemented by this desktop sample. Desktop Camera/ImageTo3D worked in development user testing through dev6; final package import requires its own regression test.

Unity C# (main thread; a started WebCamTexture and available Idol `choice`):

```csharp
using var hub = GaussianHubClient.FromEnvironment();
byte[] image = GaussianCameraCapture.CaptureJpeg(camera);
var name = HubGeneration.MakeName("Photo Object");
var jobId = await hub.Jobs.SubmitImage(choice, name, image, "image/jpeg", ct);
var file = await hub.Objects.WaitAsync(jobId, Console.WriteLine, ct, expectedFormat: "spz");
var model = await GaussianHubClient.DisplayAsync(file, gaussianShader, ct: ct);
```

For an image from an external camera service use its JPEG/PNG bytes instead.
Do not serialize Hub administrator keys into scene/prefab/assets. See
[TextTo3D](../Unity.TextTo3D/README.md) for job resume, cancellation and callbacks.
