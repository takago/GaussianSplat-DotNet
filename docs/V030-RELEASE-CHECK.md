# v0.3.0 release checklist

Base: v0.2.14-dev16-fix2 plus release preparation and license fixes. Maintainer reported success for `make release-check`, StereoKit desktop basic and voice dialogue with VoiceEngine v0.4.0, and Unity desktop non-voice source installation before this release preparation. Do not infer acceptance of the new UPM, all voice tools, Android APK, Windows or SRD from those results.

## Prepare (local only)

Use a clean named branch descending from the official v0.2.13 tag, .NET 10, a pinned official SPZ reference Python environment, and GitHub CLI for eventual publication. Include the bundled `samples/GLB/summoning-circle-flat.glb` in tracked source. If it was ignored in a local checkout, regenerate using `python3 samples/GLB/flatten-circle.py`, inspect it and commit it before prepare.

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

`prepare` reruns release-check (now including AIWorldSmoke), independent SPZ parity, the normal build, StereoKit voice-enabled build (0.4.1), and UPM packaging. It records the commit and SHA-256 hashes and prints a disposable local Git URL for the exact UPM. It does not write to GitHub. The normal tarball is `dist/jp.takago.gaussiansplat-0.3.0.tgz`. An optional Quest Viewer APK and notices can be included by adding `--with-apk` to **both** prepare and publish; the default does not build or distribute a new APK.

## Accept exact prepared UPM

- [ ] Fresh Unity 6 URP project, no old source install, old UPM, VoiceEngine or MotionAI required. Install the local Git URL printed by prepare (or exact tarball). No compile/duplicate assembly errors.
- [ ] Import Examples; `GaussianSplat > Samples > Install bundled models`; then test Robot animation. In another scene, attach GaussianAIWorldExample to a GameObject, assign the Gaussian shader, use MainCamera, run normal Play. Test Hub and LLM settings and local robot.
- [ ] Hub search, white cat generation, move/rotate/scale/remove, 200k/500k static quality reload, optional effects, stop Play during loading. Confirm no private keys or external models included.
- [ ] Independent controller / GaussianWorldApiSmoke in a clean scene without the GUI; confirm public API events and shutdown.
- [ ] Review exact NuGet dependency license texts and bundled GLB provenance (docs/THIRD-PARTY-NOTICES.md and docs/UPM-NOTICES). Do not redistribute Sony SDK, private datasets or keys.
- [ ] If including APK, test the exact prepared APK on Quest, verify matching signing identity/versionCode and keep notices alongside it.

## StereoKit voice regression (required)

```sh
dotnet run -c Release -p:AIWorldVoice=true --project samples/StereoKit.AIWorld -- --hub
```

- [ ] Test speech recognition, spoken response, interruption, and at least one generation and object operation with VoiceEngine v0.4.1. Test blank and explicit supported transcription model with the actual server. For Gateway profile defaults use OpenAI-Compat-Gateway v1.6.0 or later.
- [ ] Review the exact normal UPM tarball and source release notices; dependency package updates must retain required notices. Confirm authority to distribute project assets. No VoiceEngine binaries or Sony SDK are included in the standard UPM.

Unity voice, exhaustive voice tool coverage, new Quest builds and SRD stereo rendering remain separate acceptance items. The experimental Unity voice and SRD samples are not represented as hardware-tested. Record actual environment and results locally without secrets.

## Publish (explicit, after acceptance)

```sh
bash publish.sh publish --unity-verified --voice-verified --licenses-reviewed
# Only if prepare --with-apk was used and exact APK was tested:
# bash publish.sh publish --with-apk --device-verified --unity-verified --voice-verified --licenses-reviewed
```

The ordinary UPM is always attached; `--with-upm` remains an accepted compatibility option. Publication creates source tag `v0.3.0`, standalone Git UPM tag `upm-v0.3.0` and a regular GitHub release. It atomically fast-forwards main and upm, preserving the existing upm history, and refuses an unexpected main or tag collision. No existing tags are overwritten and no force-push is used. The release asset and Git UPM tree are from the same prepared tarball. If an operation fails after tag creation or push, inspect refs and release state before retrying; do not delete/force existing public tags. The ordinary install URL after publication is `https://github.com/takago/GaussianSplat-DotNet.git#upm-v0.3.0`.

## Experimental voice variant (not automatically published)

```sh
python3 tools/unity-package.py --voice-package "$HOME/Downloads/jp.takago.voiceengine-0.4.1.tgz"
```

Builds `dist/jp.takago.gaussiansplat-0.3.0-voice.tgz`. Install the matching official VoiceEngine tarball first, then this variant in a separate fresh Unity project. Do not import the ordinary and voice variants together; the voice variant uses VoiceEngine's Unsafe DLL. Unity binding/runtime and model selection are not yet verified. See samples/Unity.AIWorld/DEV16.ja.md and samples/Unity.SRD/README.md.
