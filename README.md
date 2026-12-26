# GaussianSplat-DotNet

Pure C# model processing and CPU sorting, HLSL Gaussian rendering, and StereoKit 0.3.11 viewers for Linux and Meta Quest. No custom native runtime or dependency on MotionAI, VoiceEngine or Unity.

**v0.1.5 — general dynamic viewer and embeddable renderer.** Opt-in view-dependent Gaussian selection for SPLAT/PLY without a camera sidecar. Shared Linux/Quest engine, single-camera Screen Area selection, transform/navigation and quality settings. Original static and train-reference paths remain available. Actual performance and selection coverage require device testing; see [release checklist](docs/V015-RELEASE-CHECK.md).

## Quick start — Linux

Install .NET 10 SDK, make, bash, Python 3, NumPy (`sudo apt install python3-numpy` on Ubuntu/Mint), and working graphics drivers.

```sh
make build
./run.sh /path/to/model.splat --dynamic --max 50000 --radius 2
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
make quest-dynamic
```

Refresh the model list in the viewer after transfer. APK: `dist/GaussianSplat-Viewer-v0.1.5-arm64.apk` (development-signed ARM64). App ID: `jp.takago.gaussiansplat.viewer`. Keep the same signing key to update without uninstalling. See [QUEST.md](QUEST.md).

## General dynamic viewer (Linux / Quest)

```sh
make build
./run.sh /path/to/model.splat --dynamic --max 50000 --radius 2
# Original 3DGS PLY also works; no cameras.json required.
./run.sh /path/to/model.ply --dynamic --fit-trim 0.02
./run.sh --dynamic --help

make quest-apk
make quest-install
make quest-push MODEL=/path/to/model.splat
make quest-dynamic MODEL=model.splat
# or select from model list:
make quest-dynamic
# Optional matching sidecar restores recorded scene viewpoints and intrinsics.
```

Quality defaults: 50k budget, 2 sigma, 200 ms request interval (existing saved settings are retained), cost penalty 1, 15% margin/retention, tight bounds and static shader; XR render scale 75%. This is an initial configuration, not a verified performance claim for the new engine. The quality panel saves/loads JSON. XR resolution and larger allocation budgets apply on restart/reload. Linux settings default to `$HOME/.local/share/GaussianSplat-DotNet/dynamic.json` (XDG local data directory), or pass `--settings FILE`. Quest settings are app-private and persist across normal updates. `--max`, `--radius`, `--cost`, `--interval` override saved Linux settings. Quest launch overrides: `COUNT`, `RADIUS`, `SCALE`.

All dynamic models use the v0.1.4 Screen Area selector. Matching camera JSON supplies intrinsics and scene viewpoints, with level placement using the estimated mean camera up and horizontal head heading (not a measured ground plane); otherwise a symmetric head camera supplies intrinsics (desktop configured FOV, XR approximate 90 degrees). This is selection only: StereoKit still renders both XR eyes normally.

Choose **Object** or **Scene** and confirm **Load selected model** even when a model is supplied on the command line. Object starts about 45 cm ahead and 25 cm below the eye at an approximately 30 cm extent (bounded scale); Quest hand grab is enabled. Scene with a matching camera uses level capture alignment; without one, start outside and navigate manually. Save Home / Go Home persist separate mode-specific placements relative to horizontal heading. Overview toggles a miniature scene and restores the prior transform. Monitor and advanced quality controls are separate.

Camera discovery prefers model-named `.cameras.json`, `.transforms.json` or `.transforms_train.json`. Generic JSON and COLMAP text pairs require checking their association, particularly in shared folders. OpenGL transforms and undistorted centered COLMAP PINHOLE data are converted to the existing OpenCV `ReferenceCamera` representation and cached by content. World frames must already match; unknown normalization, missing image size, distortion and off-center projections are not guessed. See [camera and UI notes](docs/V015-RC2.md).

### Model and camera files

Standard 3DGS PLY and SPLAT store Gaussian attributes, **not the captured camera poses, a gravity vector or a guaranteed metric scale**. An Object usually needs only the model; a Scene benefits greatly from its matching camera file. For example:

```text
models/
  plush.splat
  train.splat
  train.cameras.json
  room.ply
  room.cameras.json
```

Use the same source world coordinates for the model and cameras. Home settings are saved separately under the viewer settings directory, not in the PLY/SPLAT. The viewer is local-only; no external scan is bundled and there is no in-app download feature.

- **[Train and Room walkthrough](docs/SAMPLE_MODELS.md)** — source links, license cautions, PC downloads, ADB transfer, and Linux/Quest commands.
- [Camera formats and automatic conversion](docs/CAMERA_FORMATS.md) — matching names, coordinate conventions and limitations.
- [Japanese quick start / 日本語](README.ja.md).

See [development/API notes](docs/V015-DEVELOPMENT.md) and [release checks](docs/V015-RELEASE-CHECK.md). Dynamic rendering is limited to 2,097,152 input records and 300,000 GPU budget.

Development candidate: Quest `make quest-dynamic` now opens the unified viewer. It accepts SPLAT, PLY and self-contained GLB, with automatic per-model Fixed/Dynamic/Animated dispatch. Linux `--dynamic` remains SPLAT/PLY only. The legacy `make quest-start` remains available. See [unified Quest viewer](docs/QUEST-UNIFIED-VIEWER.md) for controls, limits and device regression checks.

## Live view-dependent train preview (Quest 2)

Obtain the compatible `train.splat` separately as described in [sample models](docs/SAMPLE_MODELS.md). The supplied camera JSON must match the model; external scans are not bundled. Build and install the APK first.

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

Embed the renderer without the viewer UI in an existing StereoKit app via the project reference. See [integration guide and minimal host sample](docs/LIBRARY.md). `make library-build` builds the host sample. The compiled Gaussian shader must be installed as a host asset.

| Path | Purpose |
|---|---|
| `src/GaussianSplat.Core` | Model loading, normalization, camera JSON, sampling, CPU sort, view selection |
| `src/GaussianSplat.StereoKit` | Anisotropic splat renderer and quality settings |
| `samples/Viewer`, `samples/Viewer.Android` | Linux/Quest viewers and reference previews |
| `tools`, `tests` | Selection CLI, parity tests, benchmarks, reference captures and diagnostics |

Projection guards (Reject/Clamp, relative/fixed sigma and center/eye-plane guards) remain opt-in in the ordinary viewer. Panel priority is an optional viewer overlay, not general geometry occlusion.

## Evidence and limitations

Quest 2 developer tests on train (1,026,508 source records, 50k draw budget) recorded 53.5 mean app FPS across 11 approximately two-second windows with the recommended preset; the maximum window was 64 FPS. The earlier dev7 baseline at the same nominal quality settings averaged 43.5 FPS. Head trajectories differed; no controlled speedup or sustained 72 FPS claim. The non-async dev6 path averaged 19.11 ms XR-thread commit versus 5.67 ms with dev7 worker staging (representative log values). The cost-aware preview looked acceptable to the developer, but multi-view quantitative quality and long-duration testing are pending. Reference intrinsics are used instead of actual per-eye projections; fast head turns can lag. Linux dynamic selection is available through the general dynamic viewer; these historic Quest measurements do not characterize it.

GPU sorting, compressed SPZ/SOG/ASOG, general hierarchical LOD, higher SH and general Gaussian skinning are not implemented. External datasets and generated results are excluded. See [release notes](RELEASE_NOTES.md) and [testing](TESTING.md).

## 日本語の概要

Linux・Meta Quest向けの3D Gaussian Splatting描画ライブラリ／ビューワ．モデルをObject（手元の物体）またはScene（空間）として読み込み，視点依存選択，水平補正，Home保存を利用できます．[日本語の導入手順](README.ja.md)・[Quest操作手順](QUEST.md)・[train／roomの取得・表示方法](docs/SAMPLE_MODELS.md)を参照してください．

MIT license. [Third-party notices](docs/THIRD-PARTY-NOTICES.md). [KHR_gaussian_splatting](https://github.com/KhronosGroup/glTF/tree/main/extensions/2.0/Khronos/KHR_gaussian_splatting) · [StereoKit](https://github.com/StereoKit/StereoKit).
