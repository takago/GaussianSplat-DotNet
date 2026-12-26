# GaussianSplat-DotNet

**v0.1.8 — interactive Gaussian splatting for Linux and Meta Quest.**
Pure C# model processing and CPU sorting, HLSL rendering, StereoKit 0.3.11. No dependency on Unity, MotionAI or VoiceEngine. [日本語](README.ja.md)

- PLY/SPLAT: fixed or view-dependent Screen Area selection; self-contained Gaussian GLB: static geometry and node TRS animation.
- Predictive Screen Area selection for dynamic scenes: Directional prefetch, shared Jacobian projection and fixed-capacity top-K heap; Fast/Legacy, Dual camera and OFF remain available to developers through settings and the library API.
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

The app icon opens the unified viewer. Select **Select Scene** for the background and **Add Object** for objects. Select a loaded model for Transform; pinch visible objects directly. The background's camera buttons are always in the main panel when capture cameras exist. Passthrough remains accessible even with the panel minimized.

```sh
make gaussianart-generate
make gaussianart-sample2
make quest-push-object MODEL=samples/GaussianArt/output/magic-circle.glb
make quest-push-object MODEL=samples/GaussianArt/output/magic-circle-namuamidabutsu.glb
```

Use `No Scene` for passthrough-only backgrounds. Scene replacement retains Objects. Open **Quality** for three global presets: Fast (30k / 60%), Balanced (50k / 70%, recommended), High (75k / 100%, may be slow on Quest 2). Selecting a preset saves it for the next launch; restart to apply both budget and resolution together. Current models and their allocations stay unchanged until restart. Existing settings and explicit launch overrides remain valid; nonmatching values appear as Custom. All three presets use radius 2, interval 0.20 s, Directional prefetch, Jacobian and Fixed Heap. The optional capacity controls are collapsed by default. Four instances maximum; capacity and device memory can limit loading. See [Quest operation](QUEST.md) and [sample models](docs/SAMPLE_MODELS.md).

APK: `dist/GaussianSplat-Viewer-v0.1.8-arm64.apk`; app ID `jp.takago.gaussiansplat.viewer`.

## GaussianArt

```sh
make gaussianart-test
make gaussianart-demo
make gaussianart-demo2
```

The two samples have independent animated layers, including a six-character Namu Amida Butsu ring. Generated GLBs are not tracked. See [sample usage](samples/GaussianArt/README.md) and [design notes](docs/GAUSSIANART.md).

## Library / development

Use project references to `src/GaussianSplat.Core` and `src/GaussianSplat.StereoKit`; the host supplies the compiled Gaussian shader. See [library guide](docs/LIBRARY.md), `make library-build`, and `make release-check`. The repository does not publish a new NuGet package in this release workflow. See [source layout and maintenance notes](docs/V018-REFACTORING.md).

| Path | Purpose |
| --- | --- |
| src/GaussianSplat.Core | Model loading, camera import, selection, sorting, GLB playback |
| src/GaussianSplat.StereoKit | Renderers, shared viewer, scene sessions and interaction |
| samples/Viewer, samples/Viewer.Android | Linux and Quest hosts |
| samples/GaussianArt.Core, samples/GaussianArt | Procedural geometry and GLB export |
| tests, tools | Regression checks, selection tools and benchmarks |

## Limits and evidence

GLB supports an uncompressed Gaussian subset (SH0, node TRS); no dynamic Gaussian selection for GLB. Separate transparent render sessions are not globally depth-sorted. Passthrough does not provide real-world occlusion. Scene replacement can temporarily need both old/new resources; no full scene persistence. Direct grab uses approximate bounds. Dynamic selection still scans the source (2,097,152 input records limit, up to 300,000 reservation ceiling). Directional prefetch anticipates rotation, not translation or pure roll; predictions may miss. CPU selection is not GPU projection or measured display latency. Full covariance precomputation, new SIMD projection and spatial indexing are deferred. SPZ and other compressed formats are not included. Linux does not gain the unified Quest UI. Quest 2 dev8 logs confirm Jacobian/Fixed operation; measurements are observational, not a controlled comparison against v0.1.6. See [selection design and results](docs/V017-SELECTION.md).

External scans are not bundled or downloaded by the viewer. Check their licenses before use or redistribution. See [release notes](RELEASE_NOTES.md), [release checklist](docs/V018-RELEASE-CHECK.md), [camera formats](docs/CAMERA_FORMATS.md), [third-party notices](docs/THIRD-PARTY-NOTICES.md).

MIT license. [StereoKit](https://github.com/StereoKit/StereoKit) · [KHR_gaussian_splatting](https://github.com/KhronosGroup/glTF/tree/main/extensions/2.0/Khronos/KHR_gaussian_splatting).

### Development candidate: SPZ v4 (dev1)

A CPU-only SPZ decoder candidate is available through `GaussianLoader.ReadSpz(Stream, ...)`. It is not yet integrated into file-path loading or the Viewer. Extension-free v4 only, SH0 rendering attributes. Run `make spz-test`; see [dev1 design, limits and official-reference tests](docs/V019-DEV1-SPZ.md). Build/runtime verification is pending.
