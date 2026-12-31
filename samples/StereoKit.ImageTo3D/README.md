# StereoKit.ImageTo3D

JPEG/PNG from a USB camera or existing photo -> Hub Idol -> checked SPZ ->
StereoKit. Uses the existing SampleHost for lifecycle; the actual generation calls
are in the shared Core `HubGeneration`. No native camera dependency in this C# sample.
Configure `GS_HUB_URL`, `GS_API_KEY` and optionally `GS_HUB_SIGNATURE` / `GS_HUB_PUBLIC_KEY` as in [samples](../README.md).

```bash
make build
ASSETS="$PWD/samples/StereoKit.Viewer/bin/Release/net10.0/Assets"
dotnet run -c Release --project samples/StereoKit.TextTo3D -- list
# Set SERVICE_ID to the actual Idol service UUID.
ffmpeg -f v4l2 -i /dev/video0 -frames:v 1 /tmp/gs-photo.jpg
dotnet run -c Release --project samples/StereoKit.ImageTo3D -- \
  generate "$SERVICE_ID" 'Photo object' /tmp/gs-photo.jpg "$ASSETS"
```

The sample resolves the selected service again before submitting. Generated names
include the local timestamp by default; set `GS_HUB_APPEND_TIMESTAMP=0` to use
the exact input name. Failed jobs show the Hub error code.
Choose your actual V4L2 device or use any existing JPEG/PNG. `--xr` enables the
compatible desktop OpenXR runtime, not Android APK packaging. The same job can be
resumed using the existing TextTo3D `resume JOB_UUID ASSETS` command.
