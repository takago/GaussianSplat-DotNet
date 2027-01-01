# Unity 6 URP integration / Unityへの組み込み

GaussianSplat-DotNet v0.3.3: local static Object models (SPZ v4 without
extensions, PLY, SPLAT), Gaussian GLB node animation, initial-pose authoring
preview, asynchronous model replacement, Hub Object retrieval with hash checks,
TextTo3D and ImageTo3D. The shared .NET Standard 2.1 compatibility assembly
uses Core source; do not import the .NET 10 Core DLL alongside it.

Target: desktop Unity 6 Universal 3D (URP), with development user testing on
Linux 6000.7.1f1. Quest/IL2CPP, XR stereo, multi-camera/display performance,
Scene-specific adaptive selection and prefetch, other render pipelines and
WebGL are **not verified/supported targets** for this Unity release.
StereoKit's existing Linux/Quest Scene support is independent and retained.

## New project: UPM package / 新規プロジェクト

1. Create a Universal 3D (URP) project in Unity 6. URP must already be installed
   and configured; the package leaves the Editor-specific URP version alone.
2. Unity: Window > Package Management > Package Manager > + > Install package
   from git URL. Install VoiceEngine first and GaussianSplat second, as two separate entries (Git must be on PATH):

   ```text
   https://github.com/takago/VoiceEngine-DotNet.git#upm-v0.4.1
   https://github.com/takago/GaussianSplat-DotNet.git#upm-v0.3.3
   ```

   The dedicated UPM tag is published with the matching source release. Use the
   versioned tag, not `main` or the moving `upm` branch. To update, change the
   versioned Git URL. The package contains the compatibility DLL, restored managed dependencies, two World API DLLs, scripts, shader, metadata, notices and Examples.
   Unity's Newtonsoft dependency is resolved by UPM, not copied as a DLL.
3. Select GaussianSplat-DotNet > Samples > Examples > Import. Use the
   GaussianSplat > Samples > Robot animation menu and press Play. The menu
   copies the missing bundled models to `Assets/StreamingAssets/GaussianSplatDotNet`
   without overwriting existing files. `Install bundled models` does the same
   explicitly; Runtime load (C#) uses these models as well.

Do not combine the UPM package and the legacy source installation, or import
multiple versions of the Examples sample in one project. Duplicate DLLs/classes
may break compilation. The UPM package is a new installation route, not a
GUID-preserving migration of old scenes. Keep the source-install route below
for a project that already uses it. Use a new disposable project to test UPM.
For AI World, configure Hub, text LLM and Realtime voice in **GaussianSplat > AI World Connection Settings** before Play. Choose **GaussianSplat > Samples > Gaussian AI World (Text)** or **(Voice)** to create a new demo scene without importing Examples. The menu copies only missing bundled models. In an existing scene use **GameObject > GaussianSplat > World Controller** and the Inspector; no existing cameras or display SDK objects are replaced. The voice demo starts its microphone only after Start voice.

The single UPM includes the World controller, voice runtime and SRD samples. Importing SRD samples without Sony SDK is safe by default. To activate them, install Sony SDK, import SRD Local (and SRD Voice if needed), and add `GAUSSIANSPLAT_SRD` to Player Scripting Define Symbols. Remove stale imported SRD sample copies before reimporting an updated package. VoiceEngine is a required package dependency but no audio connection starts unless requested. VoiceEngine owns Unsafe 6.1.2; the GaussianSplat UPM must not include another Unsafe DLL. Unity package manifests cannot resolve Git-to-Git package dependencies automatically, so install the two Git URLs explicitly. Remove imported legacy Voice Dialogue sample scripts before upgrading. See the [World guide](../samples/Unity.AIWorld/DEV16.ja.md). Do not source-install AI World on top of the full UPM.

The package is distributed through Git, not a Unity registry. For offline use,
get the `jp.takago.gaussiansplat-0.3.3.tgz` release asset, or build it:

```sh
git clone --branch v0.3.3 https://github.com/takago/GaussianSplat-DotNet.git
cd GaussianSplat-DotNet
make unity-package
```

The archive is `dist/jp.takago.gaussiansplat-0.3.3.tgz`. Local tarball installation
may be restricted by Editor package security policy; use the Git URL normally.
For maintainer acceptance before publication, `bash publish.sh prepare` prints a
local Git URL pointing to the same prepared package files. Test that URL in a
fresh URP project with VoiceEngine v0.4.1 installed before attesting Unity acceptance.

## Existing project: source installer / 既存プロジェクト

Install `com.unity.nuget.newtonsoft-json` 3.2.2 in an existing URP project.
Close the Editor. From the repository root, use either:

```sh
bash samples/Unity.Animation/install.sh /path/to/UnityProject
# Or update an existing source installation:
bash samples/Unity.Animation/install.sh --update /path/to/UnityProject
```

Update preserves existing `.meta` files, user model files and unrelated files,
and backs up the managed directories outside Assets. It builds the managed
DLLs with .NET 10. It does not modify project settings or package dependencies.

## Basic C# / 最小コード

Add a `GaussianSplatPlayer` via GameObject > Gaussian Splat > Gaussian Object,
choose a local model and assign the GaussianSplat/Unity/AnisotropicURP shader.
Use ordinary GameObject Transform. The Editor shows the initial pose, and Play
mode plays GLB clips. Absolute local paths or paths relative to StreamingAssets
are supported on desktop. For a player build, assign the shader as a serialized
reference rather than depending on Shader.Find (shader stripping).

```csharp
using GaussianSplat.Unity;
using UnityEngine;

public sealed class MyObject : MonoBehaviour
{
    public Shader gaussianShader;
    async void Start()
    {
        try
        {
            var model = await GaussianSplatPlayer.CreateAsync(
                "GaussianSplatDotNet/robot-animated.glb", gaussianShader,
                transform, destroyCancellationToken);
            model.transform.localPosition = Vector3.zero;
            model.Play();
        }
        catch (System.OperationCanceledException) { }
        catch (System.Exception e) { Debug.LogError(e.Message); }
    }
}
```

For a static object pass `quality: GaussianObjectQuality.Balanced`. Replace
with `await model.LoadAsync(path, destroyCancellationToken)` or destroy with
`Destroy(model.gameObject)`. Keep calls on Unity's main thread. CPU decode runs
on a worker; upload and mesh creation run on the main thread. Large loads may
stall frames. Full allows at most 1,048,576 records and is not a performance
recommendation. GLB animation is the supported uncompressed Gaussian extension
subset, not ordinary mesh GLB or skinning.

## Hub / 生成・取得

Use Hub v0.7.10+.
For normal desktop Unity use, open **GaussianSplat > Hub Settings** (no sample
import or terminal environment variables required to open this window).
Add a server, enter its HTTPS URL and API key, select **Test connection** and
**Save / active server**. Multiple profiles and StereoKit `servers.json` import
are supported. Import replaces the editable draft only after confirmation;
Save commits the selected profile and list. The input file is not changed.

Hub Objects, Text to 3D and Image to 3D include load-time quality presets,
Custom Gaussian limits and Reload displayed Object. See the
[load quality guide](https://github.com/takago/GaussianSplat-DotNet/blob/v0.3.3/docs/UNITY-HUB-BUDGET.md).

New GUI profiles default to TLS verification ON. Under Advanced security settings, only change transport options for deliberate development use. Any insecure transport requires confirmation.

Settings are shared by the current OS user across desktop Unity projects,
not written to Assets, project manifests, scenes, prefabs or EditorPrefs.
On Linux the file is `~/.config/GaussianSplat-DotNet/Unity/hub-profiles.json`
(directory mode 0700, file 0600); on Windows it is under LocalApplicationData,
and macOS under `~/Library/Application Support/GaussianSplat-DotNet/Unity/`.
Before using dev8, back up old settings and remove `signature` and `publicKeyPem` fields from each profile or create new profiles. The current Unity reader rejects unknown fields.
Keys are plaintext protected by local file permissions, not encrypted or stored
in a credential vault. Other processes running as the same user can read them.
Do not distribute this file or a private import file. Desktop Unity/Mono file
permissions and TLS behavior require actual platform testing.

Hub Objects, Text to 3D and Image to 3D resolve the active profile on first use
and retain it for that component lifetime. Stop Play mode and restart (with
scene reload enabled) or recreate the sample component after switching servers;
never reuse a job UUID from another Hub. Do not edit settings concurrently in
multiple Editors without reloading the latest saved file first.

For CLI/automation, environment variables remain supported as a fallback when
there are no saved profiles. A malformed settings file is not silently ignored.
`GaussianHubClient.FromEnvironment()` explicitly uses the environment;
`GaussianHubClient.FromSettings()` uses the saved profile then fallback, and
`GaussianHubClient.FromProfile(profile)` uses a caller-supplied profile.

Configure the environment of the Unity Editor process only for that fallback:

```sh
export GS_HUB_URL=https://hub.example.org
read -rsp 'Hub API key: ' GS_API_KEY; echo
export GS_API_KEY
```

TLS certificate and hostname validation are enabled by default through the
runtime HTTP handler and platform trust store. Install your organization's CA
through the OS; Caddy or another reverse proxy may terminate TLS at the Hub.
SHA-256 asset checks and model decoding/validation remain mandatory. Explicit loopback HTTP for a trusted SSH
tunnel requires `GS_HUB_ALLOW_LOOPBACK_HTTP=1`. Do not put admin keys
in Unity scenes/prefabs, release assets or client builds for untrusted users.

For a controlled development LAN with a self-signed HTTPS certificate only:

```sh
export GS_HUB_VERIFY_TLS=0  # explicit opt-in before launching Unity
# unset GS_HUB_VERIFY_TLS  # restore normal TLS checks, then restart Unity
```

For custom C# use `ServerProfile.VerifyTls = false` (object initializer).
This changes only the specific HTTP client; it does not change Unity's or the
OS's global TLS policy or permit HTTP. The Unity Console warns when unauthenticated transport is selected. A TLS bypass permits server impersonation and interception of API keys, prompts, images and job responses. It cannot guarantee content origin in that case. The runtime HTTP handler must actually
support the platform trust store and per-client callback; verify desktop Unity.
On Quest/Android, system roots and user-added roots are different; the default
Android application trust configuration does not automatically trust user-added
CAs on modern Android. No new trust-anchor override or bundled CA is supplied.
Verify the actual device trust store. Unity
XR/IL2CPP is not verified.

For environment fallback, launch Unity from that environment. Choose Hub Objects, Text to 3D (Hub) or
Image to 3D (Hub) under GaussianSplat > Samples, then Play. Discovery refreshes
stale Hub v0.7.1 registrations; the selected service is resolved again before
one explicit POST. The default name suffix is local `yyyyMMdd_HHmmss_fff`;
it is not a mathematical uniqueness guarantee. No automatic job retry.
ImageTo3D selects a JPEG/PNG file or captures a local camera snapshot, previews
it, and sends only when Generate is pressed. File picker is Editor-only;
standalone desktop samples accept a path. Local cancellation stops waiting,
not the server job; resume by UUID without resubmitting.

```csharp
using var hub = GaussianHubClient.FromSettings();
var model = await hub.CreateAsync(objectId, gaussianShader, ct: ct);
```

`objectId` is a Guid from the verified Object catalogue; `ct` is a cancellation
token. To display a result returned by this client's `Objects.WaitAsync` or
`Objects.DownloadAsync`, call `hub.DisplayDownloadedAsync(file, shader, ct: ct)`.
Do not pass a fabricated or independently downloaded file to the convenience API.
Generation APIs use the same `HubGeneration` and `HubObjects` Core
classes as StereoKit. See the repository's [sample source](https://github.com/takago/GaussianSplat-DotNet/tree/v0.3.3/samples).
The Editor, UPM package import, Hub live requests and Quest regression are
manual tests, separate from `make unity-test` (CPU and mock package checks).

## 日本語の補足

既存のdev版を利用している場合は `install.sh --update` を使い，UPMを重ねて
導入しないでください．新しいURPプロジェクトではPackage ManagerのGit URL
インストール機能から VoiceEngine（`https://github.com/takago/VoiceEngine-DotNet.git#upm-v0.4.1`）を先に追加し，`https://github.com/takago/GaussianSplat-DotNet.git#upm-v0.3.3`
を指定し，ExamplesをImportします．
UnityではObject・GLBアニメーション・Hub経由の生成を対象とし，Scene向け
動的選別やQuest・多視点型ディスプレイの実機検証は今後の課題です．

## Gaussian Summoning

See [summoning sample](SUMMONING.md) for the local/Hub rise and fade preview.

### Hub prompt refinement

Text-to-image-to-3DGS requests omit `refine_prompt`. With Hub v0.7.7 or later, the Hub automatically refines when a Hub LLM is assigned; older Hubs keep their existing default. No extra client UI or credentials are needed. Direct image uploads and GaussianArt are unchanged. For explicit refinement comparisons use Hub WebUI or REST.
