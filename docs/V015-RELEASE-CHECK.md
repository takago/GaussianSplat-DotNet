# v0.1.5 release candidate checklist

Version metadata 0.1.5 / Android code 13; base v0.1.4. This candidate is not device-verified. Run from a clean branch with .NET 10 SDK and Android workload.

```sh
make release-check
make build
./run.sh ~/Downloads/train.splat --dynamic --max 50000
make quest-apk
make quest-install
make quest-push MODEL=~/Downloads/train.splat
make quest-push MODEL=samples/ViewCheck/train.cameras.json
make quest-dynamic MODEL=train.splat COUNT=50000 RADIUS=2 SCALE=0.75
make quest-log
```

- [ ] CoreSmoke and C#/Python legacy selection parity; Python math/profile/fixture checks.
- [ ] Linux dynamic with no camera JSON, arbitrary SPLAT and PLY, resize window, change FOV via CLI, change model and transform, show no geometry when all out of view, recover on return. Save/load settings, fixed mode, malformed/oversized input, exit during loading/selection.
- [ ] Quest: with a matching sidecar confirm `Screen Area (v0.1.4 intrinsics)` and reference level alignment; without a sidecar confirm `Screen Area (configured intrinsics)`, object and scene navigation, scale-dependent clipping and coverage. Check fast head rotation, model switching, panels, settings, exit/relaunch/system pause.
- [ ] Compare v0.1.4 train `make quest-live` on the same device/settings to `quest-dynamic` with sidecar. Record mean/P95/P99, select/prepare/commit/sort ms, retention, request age, selected count, thermal and memory trend over 10–30 minutes. Do not claim performance parity without measured evidence.
- [ ] Ordinary Linux and Quest static SPLAT/PLY, GLB static/animated, old fixed and live train previews, and Quest XR relaunch. Review v0.1.4 checklist too.
- [ ] Review docs and evidence, license/signing/distribution, commit fixes. No bundled external scans.

```sh
bash publish.sh --check-origin
bash publish.sh prepare
# install and test the exact prepared APK before publishing
make quest-install
# ONLY after completing manual checks:
bash publish.sh publish --with-apk --device-verified
```

`prepare` executes automated regressions/builds, records HEAD and APK hash; no push. The attestation is manual, not an automated device test. Existing remote release protection, SSH/Git settings, ancestry checks and atomic push are retained. Do not publish if builds or real device regressions fail.

- [ ] RC1 fix5: verify removed CAMERA modes are rejected and both calibrated and uncalibrated models use Screen Area.

- [ ] RC1 fix6: launch/recenter with head tilted, then stand upright; check estimated scene up remains fixed, camera position and heading are retained, and previous/next camera transitions do not tilt the scene. Test manual Pitch/Roll and near-vertical gaze.

- [ ] RC2: select Scene and Object for train/room; confirm near-hand placement and pinch grab; Save/Go Home across restart with different horizontal head heading; overview return; load cancellation and old-model preservation.
- [ ] Verify INRIA, transforms and COLMAP text fixtures with real matching model data; reject malformed/unsupported camera input; ensure unrelated shared JSON is not silently applied.
- [ ] Download Chili Salmon Bowl trial on Linux and Quest; verify cancellation, failed transfer, checksum mismatch, existing-file handling, deletion and local model selection.
- [ ] Refresh catalogue after publishing `catalog/samples.json`; verify invalid manifest and offline cache fallback. Verify Train/Room are source-guide only.
- [ ] `make library-build` and run LibraryHost; verify host integration without viewer UI.
- [ ] Fresh/default interval 0.2 s; verify saved quality overrides; compare train and room with fix6 under matched settings.
