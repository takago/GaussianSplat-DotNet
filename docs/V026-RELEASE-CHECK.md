# v0.2.6 release checklist

Base: published v0.2.5 (b9532e8d8407a5b45aa03e335fcc731cf332034f), Hub v0.7.1.
Scope: binary license notices and opt-in development TLS bypass; Unity desktop
and existing StereoKit/Quest regression. No Unity Scene/XR/multi-view performance claims.

## Automated preparation

- [ ] Clean committed release tree, correct origin, .NET 10 SDK, Android workload,
  Android SDK/JDK and pinned SPZ reference venv.
- [ ] `bash publish.sh prepare`: all release tests including UnityCoreParity,
  UnityHubSmoke, RemoteSmoke, sample builds, installer/UPM layout mocks,
  official SPZ oracle, desktop build, APK build, APK notices archive and actual local UPM archive.
- [ ] Record HEAD, APK hash, UPM hash and APK notices hash printed by prepare. No push yet.

## Manual Unity test (actual archive, not mock)

- [ ] Update existing source-installed project with `install.sh --update`;
  existing scene references, .meta GUIDs and models remain.
- [ ] New separate Universal 3D project: install the prepared tgz in Package
  Manager, import Examples, no compiler/plugin/shader errors, create Robot
  animation, preview and Play; verify bundled models and Runtime load menu.
- [ ] SPZ/PLY/SPLAT Object, GLB playback, replacement and deletion; quality
  presets and cancellation. Full may be slow; no performance guarantee.
- [ ] Hub Object list, verified download and wrong-key refusal. TextTo3D and
  ImageTo3D (both JPEG/PNG file picker and camera capture), repeated names,
  stale registration recovery and informative error/status. Resume an accepted
  job without submitting a second one. Use authorized test Hub resources.
- [ ] With a controlled self-signed HTTPS development Hub, default TLS rejects
  an untrusted certificate; `GS_HUB_VERIFY_TLS=0` permits a connection with a
  visible Console warning; wrong/missing ES256 key is still rejected. Restore
  normal verification after testing. No Unity XR/IL2CPP support claim.
- [ ] Check editor and player build separately if claiming the latter. Do not
  include Unity XR, Quest/IL2CPP or multi-view claims without dedicated tests.

## Existing StereoKit/Quest

- [ ] Linux Object/Scene/Animation/Simple/Hub and generation smoke; existing
  Viewer and LibraryHost work. Use matching reference camera for Scene.
- [ ] Install the prepared APK (`make quest-install`), verify launch/relaunch,
  SPZ/PLY/SPLAT/GLB, Scene camera, Object grab, passthrough and existing Hub
  access on available Quest hardware. See V023-RELEASE-CHECK.md.

## Publication

- [ ] Review all upstream dependency and asset licenses. UPM includes restored
  NuGet notices and nuspecs plus version-pinned full license texts under
  `docs/UPM-NOTICES`. APK distribution includes a separate notices ZIP.
  Read its `REVIEW.txt`, verify actual linked native and runtime pack versions
  and their notices (including any additional Android/NDK libraries), and supply
  missing required notices under `docs/APK-NOTICES` before redistributing.
  Inspect Bouncy Castle's Apache-derived BZip2 attribution and bundled GLB
  provenance. The collectors do not certify legal completeness.
- [ ] No keys, private datasets, external models or generated DLLs tracked.
- [ ] Record actual results/platforms; if changing any tracked file, commit
  and run prepare again; test the exact final artifacts before publish.
- [ ] `bash publish.sh publish --with-apk --with-upm --device-verified --unity-verified --licenses-reviewed`
  only after all applicable checks. Source-only publication omits the asset
  flags; no unverified binary upload. Nothing is pushed automatically.

## Results

Development user reports: Unity desktop local/Hub Objects and Camera/ImageTo3D
worked through dev6. Final v0.2.6 compile, import, APK, UPM, TLS and notice review must be
recorded for the new artifacts; v0.2.5 results do not certify v0.2.6.
Record actual device, Unity version, test commands and limitations here.
