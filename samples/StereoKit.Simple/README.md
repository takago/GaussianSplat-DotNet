# StereoKit.Simple / C#から直接利用する最小例

[Program.cs](Program.cs) demonstrates the public Core/StereoKit APIs without SampleHost,
Viewer UI or another wrapper. Static SPZ/PLY/SPLAT use adaptive Object selection;
GLB can be static or node-animated. Budget is 50k (uniform limit for GLB). The model is
prepared before SK.Initialize; a frame loop evaluates the first animation clip and draws.
Use the richer existing samples for asynchronous loading, direct grab, Scene and Hub.

```bash
make build
ASSETS="$PWD/samples/StereoKit.Viewer/bin/Release/net10.0/Assets"
dotnet run -c Release --project samples/StereoKit.Simple -- samples/GLB/robot-animated.glb "$ASSETS"
```

Append `--xr` for a configured desktop OpenXR runtime. No standalone Quest APK in this sample.
All StereoKit calls are on the frame thread. Wait for any pending CPU sort before SK.Shutdown.
