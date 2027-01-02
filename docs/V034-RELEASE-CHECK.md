# v0.3.4 release checklist

Base: published v0.3.3. Maintainer reported success for `make release-check`, StereoKit desktop basic and voice dialogue with VoiceEngine v0.4.0, and Unity desktop non-voice source installation before this release preparation. Do not infer acceptance of the new UPM, all voice tools, Android APK, Windows or SRD from those results.

This release intentionally changes C# namespaces and component/file names. Use a fresh project; do not assume previous scenes or Prefabs can be upgraded. Verify the GSdnt Add Component categories and all renamed sample scripts.

## Prepare (local only)

Use a clean named branch descending from the official v0.3.3 tag, .NET 10, a pinned official SPZ reference Python environment, and GitHub CLI for eventual publication. Include the bundled `samples/GLB/summoning-circle-flat.glb` in tracked source. If it was ignored in a local checkout, regenerate using `python3 samples/GLB/flatten-circle.py`, inspect it and commit it before prepare.

```sh
mkdir -p samples/External/voiceengine-packages
gh release download v0.4.1 --repo takago/VoiceEngine-DotNet \
  --pattern 'VoiceEngine.Core.0.4.1.nupkg' \
  --pattern 'VoiceEngine.StereoKit.0.4.1.nupkg' \
  --dir samples/External/voiceengine-packages --skip-existing
make release-check
make unity-package
bash publish.sh prepare
```

`prepare` reruns release-check (now including AIWorldSmoke), independent SPZ parity, the normal build, StereoKit voice-enabled build (0.4.1), and UPM packaging. It records the commit and SHA-256 hashes and prints a disposable local Git URL for the exact UPM. It does not write to GitHub. The single tarball is `dist/jp.takago.gaussiansplat-0.3.3.tgz`. An optional Quest Viewer APK and notices can be included by adding `--with-apk` to **both** prepare and publish; the default does not build or distribute a new APK.

## Accept exact prepared UPM

- [ ] Fresh Unity 6 URP project, no old source install, old UPM or bundled MotionAI DLLs. Install official VoiceEngine v0.4.1 Git UPM first, then the local Git URL printed by prepare (or exact tarball). Verify only one Unsafe DLL is included by these packages. No compile/duplicate assembly errors.
- [ ] Before Play or importing Examples, open `GSdnt > Connection Settings`, save and reload Hub/LLM/Realtime settings; test each endpoint with no microphone or generation. Verify masked keys are not serialized into a scene or project files; invalid settings and timeout are handled without leaking secrets. Verify saved settings persist into Play and environment overrides are documented.
- [ ] Create both `GSdnt > Samples > World Demo (Text)` and `(Voice)` in new scenes. Confirm existing modified scenes prompt for save; robot and flat-circle models are installed without overwriting files; check camera, AudioListener, World Root, dedicated AudioSource, no automatic voice connection. Press Play and test the local robot and Hub generation; voice requires Start voice. Confirm `GameObject > GSdnt > World` adds only a controller to an existing scene and can be undone. Import Examples separately for Robot animation and existing sample regressions.
- [ ] In the SDK-free Unity project, import SRD Local and SRD Voice too; leave `GAUSSIANSPLAT_SRD` undefined and verify no compile errors and normal World/voice operation. Remove stale copies from Assets (or move them outside Assets) before reimporting. Do not keep duplicate versions of Examples or SRD scripts. On a separate SDK-equipped project, opt in with the define for SRD hardware acceptance.
- [ ] Hub search, white cat generation, move/rotate/scale/remove, 200k/500k static quality reload, optional effects, stop Play during loading. Confirm no private keys or external models included.
- [ ] Independent controller / GSdnt.WorldApiSmoke in a clean scene without the GUI; confirm public API events and shutdown.
- [ ] Review exact NuGet dependency license texts and bundled GLB provenance (docs/THIRD-PARTY-NOTICES.md and docs/UPM-NOTICES). Do not redistribute Sony SDK, private datasets or keys.
- [ ] If including APK, test the exact prepared APK on Quest, verify matching signing identity/versionCode and keep notices alongside it.

## StereoKit voice regression (required)

```sh
dotnet run -c Release -p:AIWorldVoice=true --project samples/StereoKit.AIWorld -- --hub
```

- [ ] Test speech recognition, spoken response, interruption, and at least one generation and object operation with VoiceEngine v0.4.1. Test blank and explicit supported transcription model with the actual server. For Gateway profile defaults use OpenAI-Compat-Gateway v1.6.0 or later.
- [ ] Review the exact unified UPM tarball and source release notices; dependency package updates must retain required notices. Confirm authority to distribute project assets. No VoiceEngine binaries or Sony SDK are included in the standard UPM.

Exhaustive voice tool coverage, new Quest builds and SRD stereo rendering remain separate acceptance items. Unity voice basic acceptance is required; SRD samples remain experimental. Record actual environment and results locally without secrets.

## Publish (explicit, after acceptance)

```sh
bash publish.sh publish --unity-verified --unity-voice-verified --voice-verified --licenses-reviewed
# Only if prepare --with-apk was used and exact APK was tested:
# bash publish.sh publish --with-apk --device-verified --unity-verified --unity-voice-verified --voice-verified --licenses-reviewed
```

The unified UPM is always attached; `--with-upm` remains an accepted compatibility option. Publication creates source tag `v0.3.4`, standalone Git UPM tag `upm-v0.3.4` and a regular GitHub release. It atomically fast-forwards main and upm, preserving the existing upm history, and refuses an unexpected main or tag collision. No existing tags are overwritten and no force-push is used. The release asset and Git UPM tree are from the same prepared tarball. If an operation fails after tag creation or push, inspect refs and release state before retrying; do not delete/force existing public tags. The GaussianSplat install URL after publication is `https://github.com/takago/GaussianSplat-DotNet.git#upm-v0.3.4`.

## Unity voice acceptance (required)

- Install VoiceEngine v0.4.1 first (`https://github.com/takago/VoiceEngine-DotNet.git#upm-v0.4.1`), then the exact prepared GaussianSplat UPM. No extra package generation or sample import for the voice API.
- Create the Voice demo using the menu (or add `GSdnt.Voice` manually). Confirm the dedicated AudioSource and one AudioListener. Verify no mic or connection starts before Start voice.
- Test recognition, spoken response, interruption, generation grant, one Hub generation and object move/remove. Test blank and explicit transcription model. Stop Play and verify cleanup.
- Verify no assembly errors, including ZstdSharp decoding SPZ v4 with the VoiceEngine-supplied Unsafe. Check licensing for the new exact archive and independently distributed VoiceEngine package. Record actual results; do not assert acceptance for untested features.
