# GaussianSplat-DotNet

A .NET library and experimental 3D Gaussian Splatting viewer for Linux and Meta Quest, built on StereoKit 0.3.11. Pure C# model processing and CPU sorting, with a custom HLSL renderer. Independent of MotionAI-DotNet, VoiceEngine-DotNet and Unity; no modified StereoKit runtime.

**v0.1.3 (experimental pre-release).** View-dependent offline selection makes large scenes recognizable with a much smaller rendering budget. A 50,000-splat train preview at 2σ was observed to run smoothly on Quest 2. Sustained FPS and general multi-view quality are not yet established.

## Quick start — Linux

Install .NET 10 SDK, make, bash, Python 3 and working graphics drivers. NumPy is needed only for offline selection and its tests (`sudo apt install python3-numpy` on Ubuntu/Mint).

```sh
./test.sh prepare
./test.sh static
./test.sh robot
./run.sh /path/to/model.splat --max 50000 --sampling importance --controls
```

Use `--inspect` for metadata without initializing graphics, `--flip-y` if needed, or `./run.sh --help` for options. PLY/SPLAT sampling modes are uniform, opacity, prefix and importance. GLB supports a limited uncompressed Gaussian extension and node TRS animation.

## Quick start — Quest

With .NET 10 Android workload, Android SDK/JDK, ADB and Quest developer mode:

```sh
make quest-apk
make quest-install
make quest-start
make quest-push MODEL=/path/to/model.splat
```

Refresh the model list in the viewer after transfer. APK: `dist/GaussianSplat-Viewer-v0.1.3-arm64.apk` (development-signed ARM64). App ID: `jp.takago.gaussiansplat.viewer`. Keep the same signing key to update without uninstalling. See [QUEST.md](QUEST.md).

## Large-scene experiment (train)

Obtain the original compatible `train.splat` separately from [antimatter15/splat](https://github.com/antimatter15/splat); external scans are not bundled. The supplied reference camera JSON must match that dataset. Generate fixed-view subsets without rendering:

```sh
python3 tools/view-selection.py ~/Downloads/train.splat \
  --cameras samples/ViewCheck/train.cameras.json \
  --counts 25000 50000 --select-only
./tools/train-preview.sh 50000
# Build/install the Quest APK first, then put on the headset:
./tools/train-quest-preview.sh 50000 2 false
```

The scripts use camera 0 and the newest matching subset by default; set `TRAIN_PREVIEW_DIR` to the exact output directory to avoid mixing experiments. Use only subsets generated for camera 0 with the bundled cameras and default guard settings. The selection experiment defaults to 3σ and 20% relative rejection; Quest preview uses 2σ for lower draw cost. Add `true` as the last Quest argument for a small control/FPS panel. For normal viewer mode: `make quest-stop` then `make quest-start`.

This is **offline, single-view selection**, not live LOD. Large viewpoint changes can expose missing geometry. For evaluation, omit `--select-only` to capture reference images; see [experiment guide](docs/VIEW-SELECTION-EXPERIMENT.md) for verified reference reuse and resume.

Development branch v0.1.4-dev1: see [C# Screen Area experiment](docs/V014-DEV1.md) for offline export and parity tests. The published v0.1.3 renderer and APK are unchanged.

## Library and renderer

- `src/GaussianSplat.Core`: PLY/SPLAT, limited uncompressed Gaussian GLB/glTF (SH0), normalization, camera JSON, sampling and CPU depth sort.
- `src/GaussianSplat.StereoKit`: anisotropic splat rendering adapter and quality settings.
- `samples/Viewer`, `samples/Viewer.Android`: Linux and Quest viewers, object manipulation and experimental scene preview.
- `tests`, `tools`: smoke tests, sort benchmark, reference captures, projection comparisons and offline view selection.

Projection guards are opt-in: reject or clamp oversized screen-space covariance, relative/fixed sigma, center and approximate eye-plane guards. Legacy defaults remain for the general viewer. CPU frustum filtering is reference-capture-only and is not enabled for live Quest rendering. Panel priority is an optional viewer overlay, not general mixed-geometry occlusion.

## Evidence and limits

At Linux camera 0, 50k Screen Area yielded 21.29 dB PSNR against the guarded full-count image (1,026,282 loaded splats), versus 14.67 dB for 50k static Importance at 3σ. This is relative image similarity, not ground truth. Quest 2 displayed the 50k subset smoothly at 2σ in a developer observation; 3σ flickered. No measured 72 FPS claim. See [release notes](RELEASE_NOTES.md) for scope and regression requirements.

Live view-dependent selection, GPU sorting, hierarchy/LOD, higher SH, compressed SPZ/SOG/ASOG and general Gaussian skinning are not implemented. Large-scene memory, stereo sorting and temporal stability need evaluation. External scenes are excluded from release archives.

## 日本語の概要

Linux・Quest向けの実験的な3D Gaussian Splattingライブラリ．通常のビューワに加え，特定視点向けにGaussianを事前選択する実験機能を備える．Quest 2では5万Gaussian・2σの列車プレビューが滑らかに見えることを確認した．リアルタイムの視点依存選択は今後の課題．[Quest操作手順](QUEST.md)．

MIT license. [Third-party notices](docs/THIRD-PARTY-NOTICES.md). [KHR_gaussian_splatting](https://github.com/KhronosGroup/glTF/tree/main/extensions/2.0/Khronos/KHR_gaussian_splatting) · [StereoKit](https://github.com/StereoKit/StereoKit).

### Experimental v0.1.4-dev5 (development only)

See [dev5 experimental test guide](docs/V014-DEV5.md) for multi-view quality,
full-scan/grid parity benchmarks and opt-in Quest live selection. The normal viewer
and fixed preview remain available. No new measured performance claims.

### Experimental v0.1.4-dev6 (development only)

[Quest performance experiments](docs/V014-DEV6.md): startup render scaling,
fixed/empty/frozen-sort profiles, optional static shader and tight bounds,
interactive live budget and radius controls, and richer diagnostic logging.
Full scan remains the default; no measured dev6 speedup is claimed yet.

### Experimental v0.1.4-dev7 (development only)

[DEV7 performance experiments](docs/V014-DEV7.md): asynchronous texture staging, conservative Screen Area early culling, opt-in cost-aware ranking and an alternative projection shader. The standard comparison remains 50k / 2 sigma / 75% render scale. Run `make dev7-test` for mock launch and mathematical checks; device tests are still required.
