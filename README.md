# GaussianSplat-DotNet

Experimental 3D Gaussian Splatting (3DGS) library and viewer for .NET and StereoKit. Load standard 3DGS assets, inspect them in a desktop simulator or OpenXR, and play glTF node animations. No custom model format; no dependency on MotionAI-DotNet, VoiceEngine-DotNet or Unity. StereoKit itself is unmodified.

**Status: experimental preview (`v0.1.0-dev3-quest1`).** Linux desktop rendering and node animation have been exercised on Intel integrated graphics in earlier test builds. The Android/Quest viewer source is included, but its APK build and device rendering have not yet been verified. This is not a production-ready renderer or a complete implementation of the glTF extension.

## Quick start (Linux)

Requirements: .NET 10 SDK, StereoKit 0.3.11 (restored via NuGet), bash, make, Python 3, and a working GPU/display environment.

```sh
./test.sh prepare
./test.sh model samples/ViewCheck/torus-face-on.glb
./test.sh model samples/ViewCheck/torus-pitch.glb
./test.sh robot
```

Use `./test.sh model /path/to/model.splat --max 300000 --controls` to load your own model and open the quality controls. `.ply` and supported `.glb` / `.gltf` files also work. Try `--flip-y` when the source is upside down. `--inspect` reads metadata without GPU initialization. The default viewer normalizes model size; it is not yet a scene-walking viewer. Synthetic samples are bundled; third-party scans are not redistributed.

## Meta Quest (experimental)

```sh
make quest-apk
make quest-install
make quest-start
# After the first launch:
make quest-push MODEL=/path/to/model.splat
```

See [QUEST.md](QUEST.md) for .NET Android workload, SDK/JDK setup, ADB, model selection and operation. The app ID is `jp.takago.gaussiansplat.viewer`, independent of other apps. APK build and headset operation are pending verification; no prebuilt APK is provided in this preview. Start with the bundled small models and a 50,000-splat limit.

## Features and limits

| Feature | Status |
|---|---|
| Original 3DGS PLY and 32-byte SPLAT | Supported subset |
| glTF / GLB `KHR_gaussian_splatting` | Uncompressed ellipse attributes, SH0; limited subset |
| Node TRS animation, hierarchical rigid parts | Supported; desktop visually tested on generated samples |
| Anisotropic Gaussian shader | StereoKit custom HLSL; stereo implementation not yet verified on headset |
| CPU sorting | SIMD and Radix Sort; asynchronous sorting for static models |
| Quality controls | Radius, alpha cutoff, variance, projected size filter, minimum opacity, splat scale |
| Import sampling | Uniform or opacity-weighted selection; not a learned LOD |
| Viewer benchmarks | Fixed-view/orbit sweeps, quality matrix, CSV |
| Quest viewer | Android ARM64 source; unverified |

Higher-order SH, GPU sorting, compressed SPZ/SOG/ASOG, VRMA, Gaussian skeletal skinning, MR passthrough and Unity are not supported. PLY/SPLAT use view-depth sorting; glTF uses camera-distance sorting. Both eyes share an approximate order. Color handling is approximate. Full-model quality varies by training viewpoints, input data, sampling and renderer behavior. A diagnostic projected-size filter may remove useful splats. Renderer capacity is experimentally capped at 2,097,152 splats; large models can exhaust memory or be slow. No full Khronos conformance test has been performed.

## Performance tests

```sh
./test.sh bench
./test.sh sweep 50000
./test.sh sweep 50000 --width 640 --height 400
./test.sh matrix
```

See [TESTING.md](TESTING.md) and [reported desktop results](docs/TEST-RESULTS.md). The desktop StereoKit 0.3.11 backend fixes MSAA at 8x. GPU time is not directly measured; 60 FPS may be presentation limited. The optional no-draw case is excluded from the default matrix after an observed native crash.

## Structure and development policy

- `src/GaussianSplat.Core`: model loading, animation, CPU sorting; no StereoKit dependency.
- `src/GaussianSplat.StereoKit`: StereoKit rendering adapter.
- `samples/Viewer`, `samples/Viewer.Android`: desktop and Quest viewers.
- `samples/GLB`, `samples/ViewCheck`: procedurally generated fixtures.
- `tests`, `tools`: smoke tests, benchmarks, build tools.

The project is independent of other application libraries. Prefer official StereoKit rendering capabilities when they become available rather than maintaining a competing native renderer. Future work should be based on real-world visual and performance tests, not on adding features for their own sake.

Specification: [KHR_gaussian_splatting](https://github.com/KhronosGroup/glTF/tree/main/extensions/2.0/Khronos/KHR_gaussian_splatting). Dependency: [StereoKit](https://github.com/StereoKit/StereoKit).

## 日本語の概要

3DGSモデルをStereoKit上で表示・再生する実験用ライブラリ．Linuxでは `./test.sh prepare` の後，`./test.sh model samples/ViewCheck/torus-face-on.glb` で確認できる．Quest版はソースのみで，ビルド・実機検証はこれから．MotionAI-DotNetとは統合しない．独自ファイル形式や独自Vulkanレンダラは採用せず，StereoKit公式の進展に合わせて描画処理を置き換える方針．

License: MIT (see LICENSE). Third-party dependencies retain their respective licenses.
