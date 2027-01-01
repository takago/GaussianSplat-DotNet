# Developer samples / 開発者向けサンプル集

GaussianSplat-DotNet v0.2.13 provides shared Gaussian data processing, StereoKit rendering and Unity 6 URP Object rendering. Viewer applications are optional reference hosts. Use .NET 10 and StereoKit 0.3.11 for the .NET samples; see [Unity integration](../docs/UNITY.md) for the separate UPM/source install.

Viewerは総合応用例です．C#の最小コードからHub経由の生成までのサンプルを用意しています．

| Sample | Purpose / 目的 |
|---|---|
| [Core.Basic](Core.Basic/Program.cs) | CPU loading, center bounds, RGBA, covariance, grayscale / 読み込み・解析・加工 |
| [StereoKit.Object](StereoKit.Object/Program.cs) | Adaptive fixed selection and direct grab / Object描画・操作 |
| [StereoKit.Scene](StereoKit.Scene/Program.cs) | Adaptive scene selection, prefetch, reference-camera placement / Scene描画 |
| [StereoKit.Animation](StereoKit.Animation/Program.cs) | GLB clip 0, looped / GLBアニメーション |
| [StereoKit.Hub](StereoKit.Hub/Program.cs) | Search, select UUID, verify and display / 検索・取得・描画 |
| [StereoKit.TextTo3D](StereoKit.TextTo3D/Program.cs) | Prompt to Hub, poll, verify, load and display / 自然言語から生成・自動描画 |
| [StereoKit.ImageTo3D](StereoKit.ImageTo3D/README.md) | JPEG/PNG to Hub Idol / 画像から生成 |
| [StereoKit.Simple](StereoKit.Simple/README.md) | Direct renderer C# example / 最小描画例 |
| [Unity.Simple](Unity.Simple/README.md) | Runtime add/replace/remove / 最小C#例 |
| [Unity.Object](Unity.Object/README.md) | Local SPZ/PLY/SPLAT / Object描画 |
| [Unity.Animation](Unity.Animation/README.md) | Gaussian GLB animation and preview / GLBアニメーション |
| [Unity.Hub](Unity.Hub/README.md) | Verified Object catalogue / Hub取得 |
| [Unity.TextTo3D](Unity.TextTo3D/README.md) | Prompt to Object / 自然言語から生成 |
| [Unity.ImageTo3D](Unity.ImageTo3D/README.md) | File/camera snapshot to Object / 画像から生成 |

The existing [StereoKit.Viewer](StereoKit.Viewer/),
[StereoKit.Viewer.Android](StereoKit.Viewer.Android/) and
[StereoKit.LibraryHost](StereoKit.LibraryHost/) are the full reference apps and original
minimal embedding example. `GLB` and `ViewCheck` are data/verification assets, not apps.

[StereoKit.Shared/SampleHost.cs](StereoKit.Shared/SampleHost.cs) contains the actual StereoKit lifecycle,
CPU preparation on a worker, frame-thread renderer construction, Object interaction,
Scene placement and GLB playback. Read it alongside each entry point. It is sample
infrastructure, not a new public library API. [StereoKit.Shared/HubSamples.cs](StereoKit.Shared/HubSamples.cs)
uses the existing `RemoteClient`; [../src/GaussianSplat.Core/Remote/HubGeneration.cs](../src/GaussianSplat.Core/Remote/HubGeneration.cs)
shows the additional REST generation calls, not a replacement download client.

## Build / ビルド

From the repository root on Linux, with .NET 10 installed. The release already uses the final sample project names.

```bash
bash samples/build-examples.sh
```

This builds eight .NET projects and runs the Basic synthetic demo. It does not start a GPU,
connect to a Hub or submit a job. For the existing shader asset, run:

```bash
make build
ASSETS="$PWD/samples/StereoKit.Viewer/bin/Release/net10.0/Assets"
```

For now a matching compiled shader is supplied explicitly. Independent shader packaging
and NuGet are subsequent work, not claimed as implemented by this patch.

## Local samples / ローカルデータ

```bash
dotnet run -c Release --project samples/Core.Basic -- --demo
dotnet run -c Release --project samples/Core.Basic -- /path/to/object.spz 100000
dotnet run -c Release --project samples/StereoKit.Object -- /path/to/object.spz "$ASSETS"
dotnet run -c Release --project samples/StereoKit.Scene -- /path/to/room.spz /path/to/room.cameras.json "$ASSETS"
dotnet run -c Release --project samples/StereoKit.Animation -- samples/GLB/robot-animated.glb "$ASSETS"
```

Append `--xr` to a rendering command for a compatible desktop OpenXR runtime; otherwise
it uses the StereoKit simulator. Pinch an Object with one hand to move/rotate and two to
scale (if the runtime provides tracked or simulated hands). Scene requires a matching
camera sidecar in the decoded model coordinate system. The first camera is aligned to
head position and estimated vertical; the model is not necessarily metric. The sample
Scene budget is 100k; Object/Animation use 50k. The sample does not set the XR runtime render resolution. Full Viewer device-specific budgets and
multi-model UI are intentionally not duplicated. On Android/Quest these projects are not
standalone APKs yet; the existing `StereoKit.Viewer.Android` remains the tested integration path.

Basic loads up to the explicit limit (default 100k); source count and loaded count may
differ. The reported bounds refer to centers, not ellipsoid extents. Axes are columns of
`R*diag(sigma)`, covariance is `A*A^T`, RGBA.W is alpha. Grayscale is an illustrative
weighted RGB calculation on stored channels, not a color-managed transform. It creates a
new in-memory array, does not export SPZ, and does not modify the loaded model. The loader
renders SH0; it is not a lossless higher-SH editor. See [formats and cameras](../docs/CAMERA_FORMATS.md)
and [library guide](../docs/LIBRARY.md).

## Hub setup / Hubの接続設定

Use [GaussianSplat-Hub](https://github.com/takago/GaussianSplat-Hub) v0.7.3 for
keyless HTTPS; older signed deployments (v0.7.1+) remain compatible. TLS validation
defaults to ON and uses the runtime/platform CA store. Install your private CA through
the OS. Optional accepts unsigned content but rejects bad signatures and requires a
separately trusted P-256 public key for signed content. Set
`GS_HUB_SIGNATURE=required|optional|disabled` to choose a policy. If unset, an existing
`GS_HUB_PUBLIC_KEY` implies Required for compatibility; without a key it is Optional.
Never trust a signing key automatically from an unauthenticated connection.

```bash
export GS_HUB_URL=https://hub.example.org
export GS_HUB_SIGNATURE=optional
# Set GS_HUB_PUBLIC_KEY to a trusted PEM path if models are signed.
read -rsp 'Hub API key: ' GS_API_KEY; echo
export GS_API_KEY
```

The API key is optional only for a Hub configured for public reads. Generation needs the
Hub administrator key. Never put it in an APK, a repository, an argument or a shared log.
Use a private cache (`GS_HUB_CACHE` optional, default `~/.cache/gaussiansplat-samples`).
For a trusted SSH tunnel to localhost only, set `GS_HUB_URL=http://127.0.0.1:27750` and
explicitly opt in with `GS_HUB_ALLOW_LOOPBACK_HTTP=1`. Remote plain HTTP is not
supported by these environment helpers. On a controlled development LAN only,
`export GS_HUB_VERIFY_TLS=0` explicitly disables HTTPS certificate checking for
this client; it does not disable ES256 or content hashes. A warning is printed.
This permits interception of keys and requests; prefer a trusted private CA.
Unset `GS_HUB_VERIFY_TLS` to restore verification; unset `GS_API_KEY` when finished.

```bash
dotnet run -c Release --project samples/StereoKit.Hub -- list object 'robot'
dotnet run -c Release --project samples/StereoKit.Hub -- list scene '' 6
# Copy an actual UUID from the listing into MODEL_ID.
dotnet run -c Release --project samples/StereoKit.Hub -- show object "$MODEL_ID" "$ASSETS"
```

`show scene` uses the verified camera sidecar if present, otherwise an overview placement.
Only model UUIDs and a fixed origin are used; filenames from display names are not used.
RemoteClient verifies manifest identity, ES256 and all asset hashes, including cached bytes.

## TextTo3D / 自然言語から生成して描画

Configure the generators and external AI services on Hub, not in this application.
The app discovers models and refreshes stale service registrations automatically.
Supported in this first example: `idol` (Object), `unisharp` (Scene), `gaussianart-static`
and `gaussianart-animated` (Art). Circle-specific inscription models are not included in
this free-prompt example. Mock choices are explicitly labeled.

```bash
dotnet run -c Release --project samples/StereoKit.TextTo3D -- list
# Set SERVICE_ID to the actual UUID for the chosen model above.
# Explicit submission: consumes Hub/AI resources, possibly billed.
dotnet run -c Release --project samples/StereoKit.TextTo3D -- generate \
  "$SERVICE_ID" gaussianart-animated 'Magic circle' \
  '青白く輝く円がゆっくり回転する魔法陣' "$ASSETS"
```

Use `idol` or `unisharp` and the corresponding registered service ID for Object or Scene.
The prompt is sent as `source_prompt` for image generators and `prompt` for free Art.
The app opens a StereoKit window, displays the job state, polls on a background worker,
verifies and downloads the checked result, then draws it in the same window. An animated
GLB starts looping automatically. There is no manual file transfer and no direct LLM or
image provider API call. Generation is initiated from the CLI in this first sample; an
in-window prompt editor or Android APK is not included yet.

The job ID is printed as soon as it is known. The `Cancel wait` button or closing the app
stops local waiting, **not** the Hub job. Resume without submitting another request:

```bash
dotnet run -c Release --project samples/StereoKit.TextTo3D -- resume "$JOB_ID" "$ASSETS"
```

If submission times out before an ID is returned, inspect Hub job history first. Never
blindly retry a POST. To actually cancel the server job, use the Hub UI or its documented
cancel API. No automatic POST retry or cancellation. Polling is bounded to 30 minutes;
requests have 30-second JSON timeouts. Existing RemoteClient applies its own download limits.

See [Hub API](https://github.com/takago/GaussianSplat-Hub/blob/v0.7.1/docs/API.md),
[AI service setup](https://github.com/takago/GaussianSplat-Hub/blob/v0.7.1/docs/AI-SERVICES.md),
and [security](https://github.com/takago/GaussianSplat-Hub/blob/v0.7.1/docs/SECURITY.md).

## Validation / 確認

- Run `bash samples/build-examples.sh` and `make release-check`.
- Check the three local renderer samples with the same files/settings as v0.2.3.
- Check that a signed Hub model opens and cache reuse works; use a wrong trusted key to
  confirm refusal. Never weaken production settings for a test.
- Explicitly submit a free Art job on a test Hub, save its job ID and verify `resume` does
  not create another job; check an Object and a Scene when providers are available.
- Check closing during load and rendering. The fixed renderer follows v0.2.3's
  `CompleteSort` lifecycle; deterministic GPU resource release is not changed here.
- Linux/StereoKit, live Hub generation and Quest device verification must be recorded
  separately. Passing a source check or CPU demo does not verify rendering.

Development source: Takago Laboratory, Kanazawa Institute of Technology.
See the repository LICENSE and third-party notices for asset redistribution terms.

## Direct C# examples (Unity)

- [StereoKit.Simple](StereoKit.Simple/README.md): direct Core + StereoKit use without SampleHost or Viewer.
- [Unity.Animation](Unity.Animation/README.md): Unity 6 URP authoring preview and GLB animation.
- [Unity.Simple](Unity.Simple/README.md): add, replace and remove animated GLBs at runtime using C#.
- [Unity dev2 setup and validation](../docs/UNITY-DEV2.md).

## Unity static Objects

See [Unity.Object](Unity.Object/README.md) for local SPZ/PLY/SPLAT, quality presets,
Editor preview and asynchronous C# loading. `Unity.Animation` and `Unity.Simple`
use the same component. This development path retains the StereoKit projects.

## Unity Hub samples

The UPM Examples sample and existing source installer include [Unity.Hub](Unity.Hub/README.md),
[Unity.TextTo3D](Unity.TextTo3D/README.md), and [Unity.ImageTo3D](Unity.ImageTo3D/README.md).
Use a trusted HTTPS Hub connection. Object-only for now; existing StereoKit
Scene support is unchanged. A [StereoKit.ImageTo3D](StereoKit.ImageTo3D/README.md)
console entry point submits a local photograph. The generation API is now in
shared Core, not sample-only. Test the compatibility assembly with:

```bash
dotnet run -c Release --project tests/UnityHubSmoke
dotnet run -c Release --project tests/RemoteSmoke
python3 tools/check-unity-install.py
```

These tests do not require a live Hub or GPU. Live Unity/Hub TLS, camera and
rendering checks are separate. See [dev4–dev5 notes](../docs/V025-DEV5-HUB.md).

### Generation discovery and naming

TextTo3D and ImageTo3D use `HubGeneration.DiscoverAsync` to automatically
check stale Hub service registrations and `ResolveAsync` to refresh the selected
model before submitting. Advertised unavailable models stay visible; Hub 0.7.1
may omit expired models entirely, in which case service status is shown instead.
The examples append local timestamps by default; Unity has an opt-out checkbox,
StereoKit uses `GS_HUB_APPEND_TIMESTAMP=0`. Core Submit methods preserve exact names.
No automatic job retries.

## Gaussian Summoning

See [summoning sample](../docs/SUMMONING.md) for the local/Hub rise and fade preview.

### Hub prompt refinement

Text-to-image-to-3DGS requests omit `refine_prompt`. With Hub v0.7.7 or later, the Hub automatically refines when a Hub LLM is assigned; older Hubs keep their existing default. No extra client UI or credentials are needed. Direct image uploads and GaussianArt are unchanged. For explicit refinement comparisons use Hub WebUI or REST.

## Gaussian AI World (v0.2.14-dev1 foundation)

See [shared World foundation](GaussianAIWorld.Shared/README.md) for the new
sample-only registry, asynchronous operation contracts, Hub adapter and tool schemas.
This is not yet a runnable XR sample. Run `dotnet run -c Release --project tests/AIWorldSmoke`
for CPU-only development checks. Existing samples and release workflows are unchanged.
