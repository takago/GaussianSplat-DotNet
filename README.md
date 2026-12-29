# GaussianSplat-DotNet

**v0.2.3 — interactive Gaussian splatting for Linux and Meta Quest.**
Pure C# model processing and CPU sorting, HLSL rendering, StereoKit 0.3.11. No dependency on Unity, MotionAI or VoiceEngine. [日本語](README.ja.md)

- PLY/SPLAT/SPZ v4 (extension-free): fixed or view-dependent Screen Area selection; self-contained Gaussian GLB: static geometry and node TRS animation.
- Predictive Screen Area selection for dynamic scenes: Directional prefetch, shared Jacobian projection and fixed-capacity top-K heap; Fast/Legacy, Dual camera and OFF remain available to developers through settings and the library API.
- Quest: one background Scene and independently movable Objects (up to four instances total), direct hand grabbing, capture-camera navigation, optional OpenXR passthrough.
- Two bundled animated GaussianArt GLBs; no generator or server needed.
- Shared renderer library and Linux viewer; existing explicit legacy and benchmark routes remain available.

## Linux quick start

Install .NET 10 SDK, make, bash, Python 3, NumPy and working graphics drivers.

```sh
make build
./run.sh /path/to/model.spz --dynamic --max 50000 --radius 2
./run.sh /path/to/model.glb --controls
./test.sh robot
```

Use `./run.sh --help` for options; `--inspect` reads metadata without graphics.

## Quest quick start

Install the .NET 10 Android workload, Android SDK/JDK and ADB; enable Quest developer mode. For the published APK use the same signing key for updates. Build/install locally with:

```sh
make quest-apk
make quest-install
make quest-push-scene MODEL=/path/to/train.spz
make quest-push-scene MODEL=/path/to/train.cameras.json
make quest-start
```

The app icon opens the unified viewer. Select **Select Scene** for the background and **Add Object** for objects. Select a loaded model for Transform; pinch visible objects directly. The background's camera buttons are always in the main panel when capture cameras exist. Passthrough remains accessible even with the panel minimized.

The two bundled art samples are available directly under **+ Add Object**.

Use `No Scene` for passthrough-only backgrounds. Scene replacement retains Objects. Open **Quality** for three global presets: Fast (30k / 60%), Balanced (50k / 75%), High (100k / 75%, default). Selecting a preset saves it for the next launch; restart to apply both budget and resolution together. Current models and their allocations stay unchanged until restart. Object quality is selected independently when loading each Object: Fast/Balanced/High/Ultra (30k/50k/75k/100k on Quest 2; twice these budgets on Quest 3/3S). LocalCoverageFineAdaptive fixed selection is the default for PLY/SPLAT/SPZ Objects in the unified Viewer. All valid Gaussians are retained without scale correction if they fit. Scenes use AdaptiveRoundedRect, keeping the wide Weight2 view unless a central alpha-coverage proxy improves enough by concentrating the budget. Local and server pickers show source Gaussian counts before loading (not the retained draw count). Object choices are reduced to distinct feasible budgets; small models use Full automatically, and GLB is all-or-error. See [Object quality policy](docs/V021-OBJECT-QUALITY.md). Exact old Balanced/High Viewer presets are upgraded to High at startup; old Fast upgrades to Fast. Other saved settings and explicit launch overrides remain valid, and nonmatching values appear as Custom. Files are not rewritten automatically. Choose High in Quality and restart to adopt the new defaults from a custom configuration. All three presets use radius 2, interval 0.20 s, Directional prefetch, Jacobian and Fixed Heap. The optional capacity controls are collapsed by default. Four instances maximum; capacity and device memory can limit loading. See [Quest operation](QUEST.md) and [sample models](docs/SAMPLE_MODELS.md).

APK: `dist/GaussianSplat-Viewer-v0.2.3-arm64.apk`; app ID `jp.takago.gaussiansplat.viewer`.

## GaussianArt samples

```sh
./run.sh --server-viewer
./run.sh samples/GLB/magic-circle.glb --controls
./run.sh samples/GLB/magic-circle-namuamidabutsu.glb --controls
```

Both samples are tracked, with original 12-second animations. See [sample notes](samples/GLB/README.md). The former generator remains in the [v0.2.1 source tag](https://github.com/takago/GaussianSplat-DotNet/tree/v0.2.1/samples/GaussianArt).

## Library / development

Use project references to `src/GaussianSplat.Core` and `src/GaussianSplat.StereoKit`; the host supplies the compiled Gaussian shader. See [library guide](docs/LIBRARY.md), `make library-build`, and `make release-check`. The repository does not publish a new NuGet package in this release workflow. See [source layout and maintenance notes](docs/V018-REFACTORING.md).

| Path | Purpose |
| --- | --- |
| src/GaussianSplat.Core | Model loading, camera import, selection, sorting, GLB playback |
| src/GaussianSplat.StereoKit | Renderers, shared viewer, scene sessions and interaction |
| samples/Viewer, samples/Viewer.Android | Linux and Quest hosts |
| samples/GLB | Bundled Gaussian GLB assets |
| tests, tools | Regression checks, selection tools and benchmarks |

## Limits and evidence

GLB supports an uncompressed Gaussian subset (SH0, node TRS); no dynamic Gaussian selection for GLB. Separate transparent render sessions are not globally depth-sorted. Passthrough does not provide real-world occlusion. Scene replacement can temporarily need both old/new resources; no full scene persistence. Direct grab uses approximate bounds. Dynamic selection still scans the source (2,097,152 input records limit, up to 300,000 reservation ceiling). Directional prefetch anticipates rotation, not translation or pure roll; predictions may miss. CPU selection is not GPU projection or measured display latency. Full covariance precomputation, new SIMD projection and spatial indexing are deferred. Only extension-free SPZ v4 is supported among compressed formats; high SH is validated but rendered as SH0. The opt-in Linux `--server-viewer` uses the unified panel; ordinary Linux CLI paths remain unchanged. High-density static Objects use adaptive fixed selection within the remaining budget; fine details can still be lost. Adaptive Scene coverage is a CPU approximation, not a guarantee of hole-free rendering. Use a matching camera JSON, especially for generated indoor Scenes. Dynamic Object remains a development-only experiment. Quest 2 dev8 logs confirm Jacobian/Fixed operation; measurements are observational, not a controlled comparison against v0.1.6. See [selection design and results](docs/V017-SELECTION.md).

External scans are not bundled; server downloads are explicit. Check their licenses before use or redistribution. See [release notes](RELEASE_NOTES.md), [release checklist](docs/V023-RELEASE-CHECK.md), [camera formats](docs/CAMERA_FORMATS.md), [third-party notices](docs/THIRD-PARTY-NOTICES.md).

MIT license. [StereoKit](https://github.com/StereoKit/StereoKit) · [KHR_gaussian_splatting](https://github.com/KhronosGroup/glTF/tree/main/extensions/2.0/Khronos/KHR_gaussian_splatting).

## SPZ v4

```sh
make spz-test                       # .NET 10, Python 3, zstd CLI
make build
./run.sh test-logs/spz-fixtures/demo.spz --max 50000
./run.sh test-logs/spz-fixtures/demo.spz --dynamic --max 50000
make quest-apk
make quest-install
make quest-push-object MODEL=test-logs/spz-fixtures/demo.spz
make quest-start
```

`GaussianModel.Load`, `DynamicGaussianSource.Load`, the shared Viewer and categorized Quest uploads accept `.spz`. Default decode coordinates are RDF; the sidecar must match the decoded world. Older gzip SPZ and extensions are explicitly rejected. See [conversion, tests and benchmark guide](docs/V019-DEV2-SPZ.md) and [v0.1.9 results](docs/V019-RESULTS.md). Linux full-load measurements on train (1,026,508 records): SPLAT 31.33 MiB / 137.01 ms / 167.3 MiB peak RSS; SPZ 15.92 MiB / 143.66 ms / 135.3 MiB peak RSS (three-run medians, warm/unflushed OS cache, no GPU). Quest 2 train.spz loaded and displayed successfully in developer testing; no new measured XR FPS or latency is claimed.

## Server connectivity

Use the [server integration guide](docs/V020-DEV1-SERVER.md) for the new unified Linux/Quest server picker, ES256 verification, cache, explicit development transport overrides and profile transfer. Run `make remote-test` before building. Existing formats, Scene rendering, and server trust rules remain unchanged. [GaussianSplat-Server](https://github.com/takago/GaussianSplat-Server) v0.1.0 is the companion server. The developer confirmed a remote model download and display on Quest. See [release checklist](docs/V023-RELEASE-CHECK.md) for remaining verification and limits.

Historical development-only Object selection comparison (v0.2.1-dev2): see [SurfaceArea experiment](docs/V021-DEV2-OBJECT.md).

## Bundled GaussianArt samples

The unified desktop and Quest Viewer include two offline animated GLBs,
`magic-circle.glb` and `magic-circle-namuamidabutsu.glb`. Open **+ Add Object**
and select **Sample: Astral** or **Sample: Nembutsu**. No generator or server is required.

### Adaptive Scene selection

The standard interactive Viewer uses AdaptiveRoundedRect and keeps legacy algorithms available. `bash tools/quest.sh start` uses the normal settings; `baseline-start` and `candidate-start` retain their historical A/B meanings (ScreenArea and Weight2). Explicit comparison: `bash tools/quest.sh scene-start AdaptiveRoundedRect 100000 2 0.75`. For Scene data, keep the matching `name.cameras.json` next to `name.spz`, `.ply` or `.splat`. See [v0.2.3 design and tests](docs/V023-RELEASE-CHECK.md).
