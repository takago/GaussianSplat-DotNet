# GaussianSplat-DotNet

Experimental 3D Gaussian Splatting library and viewer for .NET and StereoKit. Independent of MotionAI-DotNet, VoiceEngine-DotNet and Unity. No custom asset format or modified StereoKit runtime.

**v0.1.3-dev3 — unvalidated development candidate based on v0.1.0.** See [projection guard tests](docs/PROJECTION-GUARDS.md) and [dev2 development history](docs/V013-DEVELOPMENT.md). Basic Linux and Meta Quest rendering have been observed on hardware. Large scenes remain a work in progress; this is not a production renderer or a full glTF conformance implementation.

## Quick start: Linux

Install .NET 10 SDK, bash, make, Python 3 and a working graphics environment. StereoKit 0.3.11 is restored by NuGet.

```sh
./test.sh prepare
./test.sh model samples/ViewCheck/torus-face-on.glb
./test.sh robot
./test.sh model /path/to/model.splat --max 300000 --controls
```

Use `--flip-y` if needed, `--inspect` for metadata without GPU initialization, and `./test.sh help` for tests. Generated GLB fixtures are included; external scans are not.

## Quick start: Meta Quest

Requires the .NET 10 Android workload, Android SDK/JDK, ADB and developer mode on Quest.

```sh
make quest-apk
make quest-install
make quest-start
# After first launch, transfer a local model:
make quest-push MODEL=/path/to/model.splat
```

The development-signed ARM64 APK is `dist/GaussianSplat-Viewer-v0.1.3-dev3-arm64.apk`. Use the same signing key when updating. App ID: `jp.takago.gaussiansplat.viewer`. See [QUEST.md](QUEST.md) for controls and limitations.

## Features

- Original 3DGS PLY and 32-byte SPLAT; a subset of uncompressed `KHR_gaussian_splatting` GLB/glTF (SH0).
- glTF node TRS animation and hierarchical rigid parts; custom StereoKit HLSL anisotropic rendering.
- Pure C# SIMD/radix sorting; asynchronous sorting for static models; quality controls and uniform/opacity-weighted sampling.
- Desktop benchmarks and Quest viewer: model selection, direct hand manipulation, object/scene modes, independent panels, scene navigation and reference camera sidecars (train fallback).
- XR process lifecycle protection after relaunch; optional viewer-only panel-priority rendering and model visibility.

## Evidence and limits

The developer observed the torus and `plush.splat` on Quest 2, with roughly 71 FPS at 50,000 Gaussians in the latter test. The double-image relaunch issue was resolved in the developer's test. The train became recognizable from reference views, but remained visually cluttered. These are earlier interactive observations, not a benchmark of every feature in the final release. Actual refresh rate/MSAA and GPU timings were not independently measured. The final panel-priority change needs headset regression testing.

At present the Quest viewer selects at most 300,000 splats; uniform or opacity-weighted selection is not a true LOD. Large scene quality/performance, accurate camera alignment, memory use, stereo sort order and repeated model changes need further evaluation. Higher SH, GPU sorting, SPZ/SOG/ASOG, VRMA, Gaussian skeletal skinning, MR passthrough are not implemented. Panel priority is a viewer-only overlay option, not a solution for correct mixed-geometry occlusion. See [TESTING.md](TESTING.md) and [desktop measurements](docs/TEST-RESULTS.md).

## Layout and development policy

- `src/GaussianSplat.Core`: model loading, animation and CPU sorting.
- `src/GaussianSplat.StereoKit`: rendering adapter.
- `samples/Viewer`, `samples/Viewer.Android`: desktop and Quest viewers.
- `tests`, `tools`: smoke tests, benchmarks and build tools.

Prefer official StereoKit rendering support when available. Keep the backend replaceable; evaluate benefit, feasibility, complexity and maintenance cost before adding features.

Specification: [KHR_gaussian_splatting](https://github.com/KhronosGroup/glTF/tree/main/extensions/2.0/Khronos/KHR_gaussian_splatting). Dependency: [StereoKit](https://github.com/StereoKit/StereoKit). Train camera data attribution: [third-party notices](docs/THIRD-PARTY-NOTICES.md).

## 日本語の概要

StereoKit上で3DGSを表示・再生する実験用.NETライブラリ．LinuxとQuest 2で基本描画を確認した．Quest版は独立した操作パネル，手によるモデル操作，Object・Sceneモードを備える．大規模風景の品質と性能は今後の課題．MotionAI-DotNetとは統合しない．

License: MIT. Third-party dependencies retain their respective licenses.

### Experimental offline view selection (dev4 step 1 tools)

Compare view-specific 25k/50k SPLAT subsets against the existing Importance baseline before changing the renderer. See [offline view-selection experiment](docs/VIEW-SELECTION-EXPERIMENT.md). The dev3 viewer and APK are unchanged.
