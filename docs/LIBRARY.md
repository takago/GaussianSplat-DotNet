# Use GaussianSplat-DotNet as a StereoKit library

For the Unity 6 URP backend, use the separate [Unity integration guide](UNITY.md).

The viewer is optional. Reference `src/GaussianSplat.StereoKit/GaussianSplat.StereoKit.csproj` from a .NET 10 or compatible .NET 10 Android host. It references `GaussianSplat.Core` and StereoKit 0.3.11. The host needs its own working StereoKit setup, XR lifecycle and assets directory. No APK or DynamicViewer instance is required. The API is still pre-1.0.

```xml
<ItemGroup>
  <ProjectReference Include="../GaussianSplat-DotNet/src/GaussianSplat.StereoKit/GaussianSplat.StereoKit.csproj" />
</ItemGroup>
```

Copy `samples/StereoKit.Viewer/Assets/gaussian.hlsl` into the host's shader assets and compile with the host's StereoKit shader tooling, or copy the matching compiled `gaussian.hlsl.sks`/`gaussian.sks` from `samples/StereoKit.Viewer/bin/Release/net10.0/Assets` after `make build`. Include it as a host asset (Android: package and extract it in the same manner as other StereoKit shaders). A project reference by itself does not install shader assets. Keep shader and library versions aligned.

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

New viewer presets use `DynamicQuality.ViewerDefaults(budget: 50000, renderScale: .75f)`. Existing `new DynamicQuality()` and old JSON remain compatible (Legacy, Standard, prefetch OFF unless explicitly set). Hosts may opt into Jacobian / Fixed independently, and should use `SetPrefetchAllowed(false)` for moving objects as appropriate. The bundled viewer limits prefetch to Scene placement. See [selection design](V017-SELECTION.md).

For fixed rendering use `GaussianModel.Load(...).Fit(...)` and `GaussianRenderer` instead. Dynamic rendering accepts SPLAT, original 3DGS PLY and extension-free SPZ v4 (RDF output, SH0); GLB support is the existing ordinary renderer path.

## Scene placement with capture cameras / Sceneの初期配置

A standard SPLAT/PLY/extension-free SPZ does not include its capture-camera metadata. Supply the matching sidecar from the same world frame (see [camera formats](CAMERA_FORMATS.md) and [Train/Room](SAMPLE_MODELS.md)). For a host that wants to start at the first capture camera, load its metadata before creating the engine:

```csharp
var source = DynamicGaussianSource.Load("room.ply");
var refs = CameraImporter.Load("room.cameras.json");
var up = LiveViewTransform.EstimateUp(refs);
// After SK.Initialize, on the frame thread:
using var engine = new DynamicGaussianRenderer(source, shader,
    new DynamicQuality(Budget: 50000), selectionReference: refs[0]);
var camera = new DynamicCamera();
// Once a valid tracked head pose is available, compute initial placement:
var head = Input.Head;
var placement = LiveViewTransform.AlignNormalizedLevel(refs[0],
    source.Normalization, up, head.position, head.orientation);
var modelToWorld = Matrix.TRS(placement.Position, placement.Rotation, placement.Scale);
// Keep modelToWorld fixed unless the host explicitly navigates or repositions it.
// On each frame: engine.Update(modelToWorld, camera.Capture(...)); engine.Draw();
```

Here `shader` is the compiled shader loaded after SK initialization as above. This is a host integration snippet, not a standalone program. Estimated level is not measured gravity; units are not guaranteed metric. Use `CameraImporter.Discover` to obtain candidates and select only a known matching sidecar. Object rendering does not require camera metadata. LibraryHost demonstrates the simpler object path. No viewer-specific network code is needed.

## Minimal host sample

```sh
make build
make library-build
${DOTNET:-dotnet} run -c Release --project samples/StereoKit.LibraryHost -- \
    /path/to/model.splat samples/StereoKit.Viewer/bin/Release/net10.0/Assets
```

This sample owns its own SK lifecycle solely to demonstrate embedding; existing hosts should use the engine in their existing frame callback instead. Linux/Android app integration and the new sample still need C# build and runtime testing. No public NuGet feed is assumed; local project references work without publishing packages. Optional local packages can be generated with `dotnet pack -c Release` for both Core and StereoKit projects and installed from a local NuGet source; shader distribution remains separate.

## v0.2.3 selection policy

Interactive Viewer defaults use `ViewerStartupQuality.Default(xr: true)` (100k, 75%, adaptive Scene and Object). Existing library callers using `new DynamicQuality(...)` or `DynamicQuality.ViewerDefaults(...)` retain their previous selection defaults. Explicitly opt in with `quality with { SceneSelection = SceneSelectionMode.AdaptiveRoundedRect, AdaptiveObjectSelection = true }`. The Object flag is used by the unified Object load path. The CPU alpha proxy does not guarantee complete coverage, especially for transparent or synthetic scenes.
