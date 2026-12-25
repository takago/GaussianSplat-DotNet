# Use GaussianSplat-DotNet as a StereoKit library

The viewer is optional. Reference `src/GaussianSplat.StereoKit/GaussianSplat.StereoKit.csproj` from a .NET 10 or compatible .NET 10 Android host. It references `GaussianSplat.Core` and StereoKit 0.3.11. The host needs its own working StereoKit setup, XR lifecycle and assets directory. No APK or DynamicViewer instance is required. The API is still pre-1.0.

```xml
<ItemGroup>
  <ProjectReference Include="../GaussianSplat-DotNet/src/GaussianSplat.StereoKit/GaussianSplat.StereoKit.csproj" />
</ItemGroup>
```

Copy `samples/Viewer/Assets/gaussian.hlsl` into the host's shader assets and compile with the host's StereoKit shader tooling, or copy the matching compiled `gaussian.hlsl.sks`/`gaussian.sks` from `samples/Viewer/bin/Release/net10.0/Assets` after `make build`. Include it as a host asset (Android: package and extract it in the same manner as other StereoKit shaders). A project reference by itself does not install shader assets. Keep shader and library versions aligned.

```csharp
// CPU-only; may run in a worker before entering the frame loop.
var source = DynamicGaussianSource.Load("room.ply");
// On the host SK frame thread after initialization:
var shader = Shader.FromFile("gaussian.hlsl.sks") ?? Shader.FromFile("gaussian.sks")
    ?? throw new InvalidOperationException("Gaussian shader missing");
using var engine = new DynamicGaussianRenderer(source, shader, new DynamicQuality(Budget: 50000));
var camera = new DynamicCamera();
// Every host frame, after valid display dimensions:
var info = SK.System;
if (info.displayWidth > 0 && info.displayHeight > 0) {
    engine.Update(modelToWorld, camera.Capture(isXr, info.displayWidth, info.displayHeight, 60));
    engine.Draw();
}
// Dispose engine on the host thread before SK.Shutdown().
```

`modelToWorld` is a StereoKit Matrix acting on the normalized model. For a scene, use `CameraImporter.Load`, `LiveViewTransform.AlignNormalizedLevel` and `source.Normalization` for placement; supply a reference camera via the constructor's optional `selectionReference` to preserve captured intrinsics. The host owns transform, camera, render scale and quality choices. `DynamicCamera` uses approximate head FOV in uncalibrated XR, not per-eye projection. `engine.Statistics`, `SetQuality` and `RefreshSelection` are public. The engine never calls SK.Initialize, SK.Shutdown, or creates an Android activity. GPU operations and Dispose must stay on the host frame thread. Multiple independent renderers are not globally depth-sorted; VRM/opaque geometry interaction must be verified in the host.

For fixed rendering use `GaussianModel.Load(...).Fit(...)` and `GaussianRenderer` instead. Dynamic rendering accepts SPLAT and original 3DGS PLY; GLB support is the existing ordinary renderer path.

## Minimal host sample

```sh
make build
make library-build
${DOTNET:-dotnet} run -c Release --project samples/LibraryHost -- \
    /path/to/model.splat samples/Viewer/bin/Release/net10.0/Assets
```

This sample owns its own SK lifecycle solely to demonstrate embedding; existing hosts should use the engine in their existing frame callback instead. Linux/Android app integration and the new sample still need C# build and runtime testing. No public NuGet feed is assumed; local project references work without publishing packages. Optional local packages can be generated with `dotnet pack -c Release` for both Core and StereoKit projects and installed from a local NuGet source; shader distribution remains separate.
