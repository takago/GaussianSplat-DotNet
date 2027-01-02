# GaussianSplat-DotNet

**GSdnt** is the Unity menu and C# API name since v0.3.4. This development release intentionally breaks old scene/API names; use a fresh Unity project. The Git repository and UPM package ID are unchanged.

**v0.3.5 — a C# / HLSL Gaussian splatting library for StereoKit (Linux / Meta Quest) and Unity 6 URP (desktop).**
Shared C# data processing, CPU sorting, adaptive Object selection, GLB animation and verified Hub communication. StereoKit and Unity are separate backends; neither requires MotionAI. The Unity UPM requires VoiceEngine 0.4.1 for shared managed dependencies and optional voice APIs; the StereoKit renderer remains independent.

[日本語](README.ja.md) | [Previous Quest APK](https://github.com/takago/GaussianSplat-DotNet/releases/download/v0.2.13/GaussianSplat-Viewer-v0.2.13-arm64.apk) | [Release](https://github.com/takago/GaussianSplat-DotNet/releases/tag/v0.3.5) | [Library guide](docs/LIBRARY.md)

- PLY/SPLAT/SPZ v4 (extension-free): adaptive Scene and Object selection in the unified Viewer; self-contained Gaussian GLB: static geometry and node TRS animation.
- Predictive Screen Area selection for dynamic scenes: Directional prefetch, shared Jacobian projection and fixed-capacity top-K heap; Fast/Legacy, Dual camera and OFF remain available to developers through settings and the library API.
- Quest: one background Scene and independently movable Objects (up to four instances total), direct hand grabbing, capture-camera navigation, optional OpenXR passthrough.
- Two bundled animated GaussianArt GLBs; no generator or server needed.
- Shared renderer library and Linux viewer; existing explicit legacy and benchmark routes remain available.


## What is new in v0.3.5

v0.3.5 introduces ContentManager and distinct content/instance APIs, renames all eight LLM tools, and separates Samples and Demos in the Unity menu. Edit-mode connection settings, Inspector links and automatic text/voice scenes introduced earlier remain available. It retains v0.3.2 SDK-free SRD sample imports. It retains the unified Unity package introduced in v0.3.1: Content and voice APIs are included together. LLM sessions, voice connections, GUI and magic-circle effects remain optional at runtime. Use the Hub REST API with Hub v0.7.10 or later. A bare `ContentManager` starts no LLM or audio session.

| Sample | Target | Status before release packaging |
|---|---|---|
| [StereoKit.AIWorld](samples/StereoKit.AIWorld/README.md) | Linux desktop | Basic and voice dialogue tested by maintainer with VoiceEngine 0.4.0; 0.4.1 regression required before release |
| [Unity.AIWorld](samples/Unity.AIWorld/API.ja.md) | Unity 6 URP desktop | Non-voice source installation tested |
| [Unity.SRD](samples/Unity.SRD/README.md) | Sony SRD, Windows | Experimental, hardware not tested |

Unity voice requires acceptance of the exact v0.3.5 package; SRD stereo rendering remains unverified. Content is not a Quest APK; the separate existing Quest Viewer is retained. See the [Content guide](samples/Unity.AIWorld/DEV16.ja.md) and [release checklist](docs/V035-RELEASE-CHECK.md). The single UPM includes Content and voice APIs and both SRD samples. SRD samples can be imported without Sony SDK; only enable `GAUSSIANSPLAT_SRD` after installing the SDK (and importing SRD Local). Unity voice acceptance is required before v0.3.5 publication. SRD hardware remains experimental.

**Updating from an earlier release:** remove or back up previously imported SRD sample folders outside `Assets`, then reimport from v0.3.5. Do not keep duplicate versions of other imported samples. Unity package updates do not replace copied samples.


## Developer samples

The Viewer is a reference application, not a library dependency. See [C# examples](samples/README.md) for local models, animation, Hub access, TextTo3D and ImageTo3D. Build the .NET samples with `make samples-build`. Unity uses a separate .NET Standard 2.1 compatibility assembly and URP shader.

| Feature | StereoKit | Unity 6 URP |
|---|---|---|
| Static PLY / SPLAT / SPZ v4 Objects | Yes | Yes |
| Gaussian GLB node animation | Yes | Yes |
| Adaptive fixed Object selection | Yes | Yes |
| Dynamic Scene selection and prediction | Yes | Deferred |
| Hub verified retrieval / generation | Desktop samples; Viewer retrieval | Desktop Object samples |
| Quest | Existing StereoKit Viewer APK | Not verified |

## Unity quick start

Create a **Unity 6 Universal 3D (URP)** project. In Package Manager, select **+ > Install package from git URL**, then install VoiceEngine first and GaussianSplat second (two separate URL entries):

```text
https://github.com/takago/VoiceEngine-DotNet.git#upm-v0.4.1
https://github.com/takago/GaussianSplat-DotNet.git#upm-v0.3.5
```

For Content, open **GSdnt > Connection Settings** before Play, configure and save Hub plus Text LLM or Realtime voice, and use **GSdnt > Demos > Text Interaction** or **Voice Interaction**. These two demos need no Examples import. Press Play, then Start voice explicitly for the voice demo. Import **Examples** for the other renderer demos. For Hub access, open **GSdnt > Hub Settings**, enter the HTTPS URL and API key, test and save; no environment variables are needed. The optional tgz and local build route remain available in the [Unity guide](docs/UNITY.md). Choose **GSdnt > Samples > Robot animation**, then Play. Content Retrieval, Text to 3D and Image to 3D are available in the same menu. Use a fresh project for the renamed API; do not combine source and UPM installation methods.

```csharp
using GSdnt;
// Inside an async Unity main-thread method, with a shader reference:
var model = await Player.CreateAsync(path, gaussianShader);
await model.LoadAsync(otherPath);
```

The file paths may be local SPZ/PLY/SPLAT or supported GLB; `Destroy(model.gameObject)` removes the model. See the [Unity integration guide](docs/UNITY.md) for setup, full C# example, security and limitations. Hub generation is centralized in [GaussianSplat-Hub](https://github.com/takago/GaussianSplat-Hub) v0.7.10 or later. Models are checked before display. The initial Unity target is desktop, not Quest/IL2CPP or multiview XR.

## Content in an existing Unity application

In a fresh URP project with the standard UPM, add `ContentManager` to a GameObject and assign the Gaussian shader. Use the Content connection window before Play, or configure `ContentSettings` in Awake. `GameObject > GSdnt > Content Manager` adds a bare controller without replacing the current scene. Wait for `IsReady` and call from the main thread:

```csharp
var cat = await world.GenerateAndPlaceAsync("Cat", "A white kitten",
    new Vector3(0, 0, 2), generator: "idol");
world.ScaleInstance(cat.InstanceId, 0.5f);
await world.RemoveInstanceAsync(cat.InstanceId);
```

Use the [API guide](samples/Unity.AIWorld/API.ja.md) for initialization, namespaces, error handling and external tool registration. For a ready-to-use text chat demo, attach `ContentDemo` instead. Do not mix the full UPM with a source installation. Source-only use requires a matching v0.3.5 renderer and Content build in a separate project.

## Linux quick start

Install .NET 10 SDK, make, bash, Python 3, NumPy and working graphics drivers.

```sh
git clone --branch v0.3.5 https://github.com/takago/GaussianSplat-DotNet.git
cd GaussianSplat-DotNet
make build
./run.sh --server-viewer
./run.sh /path/to/model.spz --dynamic --max 100000 --radius 2
./run.sh /path/to/model.glb --controls
./test.sh robot
```

Use `./run.sh --help` for options; `--inspect` reads metadata without graphics.

## Quest quick start

Enable Quest developer mode and install ADB on your PC. Connect the headset by USB, download the [previous v0.2.13 APK](https://github.com/takago/GaussianSplat-DotNet/releases/download/v0.2.13/GaussianSplat-Viewer-v0.2.13-arm64.apk), and install it:

```sh
adb devices
adb install -r GaussianSplat-Viewer-v0.2.13-arm64.apk
```

Updating an existing installation requires the same signing key. To build from source instead, install the .NET 10 Android workload and Android SDK/JDK. Clone the repository for the build and model-transfer scripts:

```sh
git clone --branch v0.3.5 https://github.com/takago/GaussianSplat-DotNet.git
cd GaussianSplat-DotNet
```

Build/install locally if needed, and transfer models (transfer scripts also work with the published APK):

```sh
make quest-apk
make quest-install
make quest-push-scene MODEL=/path/to/train.spz
make quest-push-scene MODEL=/path/to/train.cameras.json
make quest-push-object MODEL=/path/to/object.spz
make quest-start
```

The app icon opens the unified viewer. Select **Select Scene** for the background and **Add Object** for objects. Select a loaded model for Transform; pinch visible objects directly. The background's camera buttons are always in the main panel when capture cameras exist. Passthrough remains accessible even with the panel minimized.

The two bundled art samples are available directly under **+ Add Object**.

Use `No Scene` to remove only the background. Scene replacement retains Objects. Legacy files directly under the flat models directory must be transferred to the appropriate categorized folder to appear in the normal picker.

[Quest operation](QUEST.md) · [Sample models](docs/SAMPLE_MODELS.md)

## Scene setup: cameras and rendering quality

### Camera position and orientation

**Keep a matching camera JSON beside each Scene model.** For example:

```text
room.spz
room.cameras.json
```

The same naming convention applies to PLY and SPLAT. Positions and orientations must be in the same world coordinate system as the decoded model (SPZ defaults to RDF). Prefer the generator's reference camera for generated Scenes when available. The model origin is not always a suitable viewpoint.

Without appropriate camera data, the initial viewpoint may be outside the space, below the floor or facing the wrong direction. A valid model can then appear broken. Transfer both files to Quest and select the corresponding camera in the Scene panel before judging quality. See [camera formats](docs/CAMERA_FORMATS.md).

### Flat surfaces and holes

**Broad, flat surfaces such as walls, floors and ceilings can show conspicuous holes when too few Gaussians are retained.** The effect depends on the source distribution, size, opacity, viewpoint and budget, and is not limited to one generator. Gaps can be especially visible on smooth surfaces.

AdaptiveRoundedRect retains the broad Weight2 selection when estimated central coverage is adequate, otherwise concentrating the budget in a rounded rectangular region. It improves central continuity in some Scenes but may reduce peripheral coverage. Its CPU coverage proxy cannot guarantee hole-free rendering.

In qualitative Quest 2 dev14 observations, a UniSHARP-generated indoor Scene showed better central continuity at 100k Gaussians and 75% XR resolution than at 50k; train retained a good broad view. Higher render scales reduced performance. These observations are not controlled final-release benchmarks or guarantees for other devices or models.

Check camera data and source quality first. If holes persist, try High or a larger budget within device limits. If FPS is too low, consider reducing render scale rather than immediately reducing the Gaussian budget. Increasing resolution alone cannot restore missing Gaussians.

## Quality settings

| Preset | Scene budget | XR scale |
| --- | ---: | ---: |
| Fast | 30,000 | 60% |
| Balanced | 50,000 | 75% |
| **High (default)** | **100,000** | **75%** |

Choose Quality and restart to apply the saved budget and resolution. Current allocations remain unchanged until restart. Non-XR Linux display uses full resolution. All presets use radius 2σ, interval 0.20 s, Directional prefetch, Jacobian and Fixed Heap.

Exact old Fast presets upgrade to Fast; exact old Balanced/High presets upgrade to High in memory. Other saved settings and explicit overrides remain valid and appear as Custom when not matching a preset. Files are not rewritten automatically. Choose High and restart to restore defaults.

### Object quality

| Preset | Quest 2 | Quest 3/3S (provisional) |
| --- | ---: | ---: |
| Fast | 30k | 60k |
| Balanced | 50k | 100k |
| High | 75k | 150k |
| Ultra | 100k | 200k |

Choose Object quality at load time. LocalCoverageFineAdaptive retains all valid Gaussians without scale correction if they fit. Only distinct feasible budgets are offered; small models use Full automatically and GLB must fit in full. Pickers show source counts, not retained draw counts. Capacity and device memory can limit loading. Optional capacity controls are collapsed by default. See [Object quality policy](docs/V021-OBJECT-QUALITY.md).

APK: `dist/GaussianSplat-Viewer-v0.3.5-arm64.apk`; app ID `jp.takago.gaussiansplat.viewer`.

## GaussianArt samples

```sh
./run.sh --server-viewer
./run.sh samples/GLB/magic-circle.glb --controls
./run.sh samples/GLB/magic-circle-namuamidabutsu.glb --controls
```

Open **+ Add Object** and select **Sample: Astral** or **Sample: Nembutsu**. No generator or server is required. Both samples are tracked, with original 12-second animations. See [sample notes](samples/GLB/README.md). The former generator remains in the [v0.2.1 source tag](https://github.com/takago/GaussianSplat-DotNet/tree/v0.2.1/samples/GaussianArt).

## Library / development

For StereoKit, use project references to `src/GaussianSplat.Core` and `src/GaussianSplat.StereoKit`; the host supplies the compiled Gaussian shader. See [library guide](docs/LIBRARY.md), `make library-build`, and `make release-check`. The repository does not publish a new NuGet package in this release workflow. See [source layout and maintenance notes](docs/V018-REFACTORING.md).

| Path | Purpose |
| --- | --- |
| src/GaussianSplat.Core | Model loading, camera import, selection, sorting, GLB playback |
| src/GaussianSplat.StereoKit | Renderers, shared viewer, scene sessions and interaction |
| src/GaussianSplat.Unity, src/GaussianSplat.Unity.Core | Unity runtime, Editor, URP shader and shared Core compatibility build |
| samples/Unity.* | Unity local and Hub-based examples |
| samples/StereoKit.Viewer, samples/StereoKit.Viewer.Android | Linux and Quest hosts |
| samples/GLB | Bundled Gaussian GLB assets |
| tests, tools | Regression checks, selection tools and benchmarks |

## Limits and evidence

The following Scene and XR limitations describe the existing StereoKit backend. For Unity-specific limits see [Unity guide](docs/UNITY.md). GLB supports an uncompressed Gaussian subset (SH0, node TRS); no dynamic Gaussian selection for GLB. Separate transparent render sessions are not globally depth-sorted. Passthrough does not provide real-world occlusion. Scene replacement can temporarily need both old/new resources; no full scene persistence. Direct grab uses approximate bounds. Dynamic selection still scans the source (2,097,152 input records limit, up to 300,000 reservation ceiling). Directional prefetch anticipates rotation, not translation or pure roll; predictions may miss. CPU selection is not GPU projection or measured display latency. Full covariance precomputation, new SIMD projection and spatial indexing are deferred. Only extension-free SPZ v4 is supported among compressed formats; high SH is validated but rendered as SH0. The opt-in Linux `--server-viewer` uses the unified panel; ordinary Linux CLI paths remain unchanged. High-density static Objects use adaptive fixed selection within the remaining budget; fine details can still be lost. Adaptive Scene coverage is a CPU approximation, not a guarantee of hole-free rendering. Use a matching camera JSON, especially for generated indoor Scenes. Dynamic Object remains a development-only experiment. Quest 2 dev8 logs confirm Jacobian/Fixed operation; measurements are observational, not a controlled comparison against v0.1.6. See [selection design and results](docs/V017-SELECTION.md).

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

Use the [Hub setup guide](samples/README.md#hub-setup--hubの接続設定) for the Linux/Quest server picker, verified asset downloads, cache and profile transfer. Run `make remote-test` before building. Existing formats and Scene rendering are unchanged. [GaussianSplat-Hub](https://github.com/takago/GaussianSplat-Hub), formerly GaussianSplat-Server, is the companion content generation, management and delivery project. Use Hub v0.7.10 or later; the old v0.2.0 server guide is historical. Keep TLS verification enabled in normal use. The developer confirmed a remote model download and display on Quest. See [release checklist](docs/V023-RELEASE-CHECK.md) for remaining verification and limits.

Historical development-only Object selection comparison (v0.2.1-dev2): see [SurfaceArea experiment](docs/V021-DEV2-OBJECT.md).

## Developer comparison modes

The standard interactive Viewer uses AdaptiveRoundedRect and keeps legacy algorithms available. `bash tools/quest.sh start` uses the normal settings; `baseline-start` and `candidate-start` retain their historical A/B meanings (ScreenArea and Weight2). Explicit comparison: `bash tools/quest.sh scene-start AdaptiveRoundedRect 100000 2 0.75`. For Scene data, keep the matching `name.cameras.json` next to `name.spz`, `.ply` or `.splat`. See [v0.2.3 design and tests](docs/V023-RELEASE-CHECK.md).

### Development Hub TLS and distribution notices

For Unity and StereoKit Hub samples, TLS uses the runtime/platform trust store by default. A keyless HTTPS setup needs only `GS_HUB_URL` and `GS_API_KEY` (where authentication is required); install the CA through the platform. Hub v0.7.10 uses manifest-only responses. SHA-256 and model validation remain mandatory. Only on a controlled development LAN, `GS_HUB_VERIFY_TLS=0` disables TLS validation per connection; restore with `unset GS_HUB_VERIFY_TLS`. Without authenticated TLS, content origin is not guaranteed. See [Unity guide](docs/UNITY.md) and [third-party notices](docs/THIRD-PARTY-NOTICES.md). Keep the APK notices ZIP with the APK when redistributing.

## Gaussian Summoning

See [summoning sample](docs/SUMMONING.md) for Unity and StereoKit.

### Hub prompt refinement

Text-to-image-to-3DGS requests omit `refine_prompt`. With Hub v0.7.7 or later, the Hub automatically refines when a Hub LLM is assigned; older Hubs keep their existing default. No extra client UI or credentials are needed. Direct image uploads and GaussianArt are unchanged. For explicit refinement comparisons use Hub WebUI or REST.

### Content

[Unity world/voice/UPM guide](samples/Unity.AIWorld/DEV16.ja.md) and [Unity.SRD](samples/Unity.SRD/README.md). Unity voice and SRD hardware acceptance remain pending.
