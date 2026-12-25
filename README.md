# GaussianSplat-DotNet

Pure C# model processing and CPU sorting, HLSL Gaussian rendering, and StereoKit 0.3.11 viewers for Linux and Meta Quest. No custom native runtime or dependency on MotionAI, VoiceEngine or Unity.

**v0.1.4 — experimental release.** New: Pure C# Screen Area selection, opt-in live view-dependent train preview on Quest, temporal retention, asynchronous texture preparation, and performance diagnostics. The ordinary viewer and fixed reference preview remain available. The live preview is a dataset-specific experiment, not general automatic LOD.

## Quick start — Linux

Install .NET 10 SDK, make, bash, Python 3, NumPy (`sudo apt install python3-numpy` on Ubuntu/Mint), and working graphics drivers.

```sh
make build
./run.sh /path/to/model.splat --max 50000 --sampling importance --controls
# Built-in fixtures:
./test.sh static
./test.sh robot
```

Use `--inspect` for metadata without graphics, `--flip-y` if appropriate, or `./run.sh --help`. PLY/SPLAT support uniform, opacity, prefix and importance sampling. GLB support is limited to uncompressed Gaussian data (SH0) and node TRS animation.

## Quick start — Quest

With .NET 10 Android workload, Android SDK/JDK, ADB and Quest developer mode:

```sh
make quest-apk
make quest-install
make quest-push MODEL=/path/to/model.splat
make quest-start
```

Refresh the model list in the viewer after transfer. APK: `dist/GaussianSplat-Viewer-v0.1.4-arm64.apk` (development-signed ARM64). App ID: `jp.takago.gaussiansplat.viewer`. Keep the same signing key to update without uninstalling. See [QUEST.md](QUEST.md).

## Live view-dependent train preview (Quest 2)

Obtain the original compatible `train.splat` separately from [antimatter15/splat](https://github.com/antimatter15/splat). The supplied camera JSON must match the model; external scans are not bundled. Build and install the APK first.

```sh
./tools/quest.sh push ~/Downloads/train.splat
./tools/quest.sh push samples/ViewCheck/train.cameras.json
# Put on the headset, facing forward:
make quest-live
# Optional panel:
./tools/quest.sh perf-start recommended true
make quest-log
```

The explicit `recommended` preset is the tested `live75cost` profile: 50k / 2σ / 75% render scale, penalty 1, 500 ms selection-request interval, retention/margin and worker staging enabled. Full scan, static shader and tight bounds; alternative projection off. Standard viewer defaults are unchanged. For the original ranking use `perf-start live75`; to return to the ordinary viewer use `make quest-stop` then `make quest-start`.

## Offline selection (Pure C#)

```sh
dotnet run -c Release --project tools/ViewSelect -- \
    ~/Downloads/train.splat --cameras samples/ViewCheck/train.cameras.json \
    --camera-index 0 --count 50000 --radius 2 --output train-50k.splat
make view-select-test
```

The CLI preserves original SPLAT records and IDs. `--cost-penalty 0` (default) is the parity baseline; `--cost-penalty 1` is experimental. See [selection guide](docs/V014-DEV1.md), [performance experiments](docs/V014-DEV7.md), and [release evidence](docs/V014-RESULTS.md). The original NumPy tools and fixed previews remain available; see [fixed selection guide](docs/VIEW-SELECTION-EXPERIMENT.md).

## Library and renderer

| Path | Purpose |
|---|---|
| `src/GaussianSplat.Core` | Model loading, normalization, camera JSON, sampling, CPU sort, view selection |
| `src/GaussianSplat.StereoKit` | Anisotropic splat renderer and quality settings |
| `samples/Viewer`, `samples/Viewer.Android` | Linux/Quest viewers and reference previews |
| `tools`, `tests` | Selection CLI, parity tests, benchmarks, reference captures and diagnostics |

Projection guards (Reject/Clamp, relative/fixed sigma and center/eye-plane guards) remain opt-in in the ordinary viewer. Panel priority is an optional viewer overlay, not general geometry occlusion.

## Evidence and limitations

Quest 2 developer tests on train (1,026,508 source records, 50k draw budget) recorded 53.5 mean app FPS across 11 approximately two-second windows with the recommended preset; the maximum window was 64 FPS. The earlier dev7 baseline at the same nominal quality settings averaged 43.5 FPS. Head trajectories differed; no controlled speedup or sustained 72 FPS claim. The non-async dev6 path averaged 19.11 ms XR-thread commit versus 5.67 ms with dev7 worker staging (representative log values). The cost-aware preview looked acceptable to the developer, but multi-view quantitative quality and long-duration testing are pending. Reference intrinsics are used instead of actual per-eye projections; fast head turns can lag. Linux live selection is not implemented.

GPU sorting, compressed SPZ/SOG/ASOG, general hierarchical LOD, higher SH and general Gaussian skinning are not implemented. External datasets and generated results are excluded. See [release notes](RELEASE_NOTES.md) and [testing](TESTING.md).

## 日本語の概要

Linux・Meta Quest向けの3D Gaussian Splattingライブラリ／ビューワ．Pure C#の視点依存選択により，Quest 2で約103万Gaussianの列車シーンから最大5万個を動的に選択して描画する実験機能を追加．`make quest-live` が推奨実験プリセット．通常ビューワとは独立しており，72 FPSの持続動作や一般的なLODを保証するものではない．[Quest操作手順](QUEST.md)．

MIT license. [Third-party notices](docs/THIRD-PARTY-NOTICES.md). [KHR_gaussian_splatting](https://github.com/KhronosGroup/glTF/tree/main/extensions/2.0/Khronos/KHR_gaussian_splatting) · [StereoKit](https://github.com/StereoKit/StereoKit).
