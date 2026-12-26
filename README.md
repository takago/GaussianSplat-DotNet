# GaussianSplat-DotNet

**v0.1.6 — interactive Gaussian splatting for Linux and Meta Quest.**
Pure C# model processing and CPU sorting, HLSL rendering, StereoKit 0.3.11. No dependency on Unity, MotionAI or VoiceEngine. [日本語](README.ja.md)

- PLY/SPLAT: fixed or view-dependent Screen Area selection; self-contained Gaussian GLB: static geometry and node TRS animation.
- Quest: one background Scene and independently movable Objects (up to four instances total), direct hand grabbing, capture-camera navigation, optional OpenXR passthrough.
- GaussianArt: procedural animated magic circles, exported as standard-subset Gaussian GLB. No LLM or SVG parser yet.
- Shared renderer library and Linux viewer; existing explicit legacy and benchmark routes remain available.

## Linux quick start

Install .NET 10 SDK, make, bash, Python 3, NumPy and working graphics drivers.

```sh
make build
./run.sh /path/to/model.splat --dynamic --max 50000 --radius 2
./run.sh /path/to/model.glb --controls
./test.sh robot
```

Use `./run.sh --help` for options; `--inspect` reads metadata without graphics.

## Quest quick start

Install the .NET 10 Android workload, Android SDK/JDK and ADB; enable Quest developer mode. For the published APK use the same signing key for updates. Build/install locally with:

```sh
make quest-apk
make quest-install
make quest-push-scene MODEL=/path/to/train.splat
make quest-push-scene MODEL=/path/to/train.cameras.json
make quest-start
```

The app icon opens the unified viewer. Select **Select Scene** for the background and **Add Object** for objects. Select a loaded model for Transform/Quality; pinch visible objects directly. The background's camera buttons are always in the main panel when capture cameras exist. Passthrough remains accessible even with the panel minimized.

```sh
make gaussianart-generate
make gaussianart-sample2
make quest-push-object MODEL=samples/GaussianArt/output/magic-circle.glb
make quest-push-object MODEL=samples/GaussianArt/output/magic-circle-namuamidabutsu.glb
```

Use `No Scene` for passthrough-only backgrounds. Scene replacement retains Objects. Default Quest preset: 50k per-model target, 75k total reservation cap (at least the startup budget), radius 2, 0.20 s selection interval, 0.70 render scale. Saved settings and explicit launch overrides take precedence; resolution changes require restart. Four instances maximum; capacity and device memory can limit loading. See [Quest operation](QUEST.md) and [sample models](docs/SAMPLE_MODELS.md).

APK: `dist/GaussianSplat-Viewer-v0.1.6-arm64.apk`; app ID `jp.takago.gaussiansplat.viewer`.

## GaussianArt

```sh
make gaussianart-test
make gaussianart-demo
make gaussianart-demo2
```

The two samples have independent animated layers, including a six-character Namu Amida Butsu ring. Generated GLBs are not tracked. See [sample usage](samples/GaussianArt/README.md) and [design notes](docs/GAUSSIANART.md).

## Library / development

Use project references to `src/GaussianSplat.Core` and `src/GaussianSplat.StereoKit`; the host supplies the compiled Gaussian shader. See [library guide](docs/LIBRARY.md), `make library-build`, and `make release-check`. The repository does not publish a new NuGet package in this release workflow.

| Path | Purpose |
| --- | --- |
| src/GaussianSplat.Core | Model loading, camera import, selection, sorting, GLB playback |
| src/GaussianSplat.StereoKit | Renderers, shared viewer, scene sessions and interaction |
| samples/Viewer, samples/Viewer.Android | Linux and Quest hosts |
| samples/GaussianArt.Core, samples/GaussianArt | Procedural geometry and GLB export |
| tests, tools | Regression checks, selection tools and benchmarks |

## Limits and evidence

GLB supports an uncompressed Gaussian subset (SH0, node TRS); no dynamic Gaussian selection for GLB. Separate transparent render sessions are not globally depth-sorted. Passthrough does not provide real-world occlusion. Scene replacement can temporarily need both old/new resources; no full scene persistence. Direct grab uses approximate bounds. Dynamic selection remains the v0.1.5 Screen Area path (2,097,152 input records limit, up to 300,000 reservation ceiling), not predictive head-motion selection. SPZ and other compressed formats are not included. Linux does not gain the unified Quest UI. Quest 2 qualitative checks were reported during dev1–dev12; no new controlled FPS benchmark is claimed. Historical v0.1.5 measurements do not characterize multi-model performance.

External scans are not bundled or downloaded by the viewer. Check their licenses before use or redistribution. See [release notes](RELEASE_NOTES.md), [release checklist](docs/V016-RELEASE-CHECK.md), [camera formats](docs/CAMERA_FORMATS.md), [third-party notices](docs/THIRD-PARTY-NOTICES.md).

MIT license. [StereoKit](https://github.com/StereoKit/StereoKit) · [KHR_gaussian_splatting](https://github.com/KhronosGroup/glTF/tree/main/extensions/2.0/Khronos/KHR_gaussian_splatting).
