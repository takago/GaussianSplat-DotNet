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
make quest-dynamic MODEL=train.splat CAMERA=reference COUNT=50000 RADIUS=2 SCALE=0.75
# compare explicit head approximation separately
# make quest-dynamic MODEL=train.splat CAMERA=head COUNT=50000 RADIUS=2 SCALE=0.75
make quest-log
# after exiting and stopping, actual stereo candidate
make quest-dynamic MODEL=train.splat CAMERA=stereo COUNT=50000 RADIUS=2 SCALE=0.75
```

- [ ] CoreSmoke and C#/Python legacy selection parity; Python math/profile/fixture checks.
- [ ] Linux dynamic with no camera JSON, arbitrary SPLAT and PLY, resize window, change FOV via CLI, change model and transform, show no geometry when all out of view, recover on return. Save/load settings, fixed mode, malformed/oversized input, exit during loading/selection.
- [ ] Quest head fallback first; confirm startup with valid eye dimensions, actual stereo provider reports `OpenXR stereo`, otherwise record fallback. Check actual eye dimensions, position alignment, asymmetric edge visibility, near/far handling, fast head rotation and translation. Test object and scene navigation and all panels, quality save/reload, resolution restart, model switching, bad model loading, exit/relaunch/system pause. No persistent stale selection/geometry.
- [ ] Compare v0.1.4 train `make quest-live` on same device and settings to new head and stereo dynamic paths; camera framing differs (new path fits whole model), so use equivalent views where possible. Record mean/P95/P99, select/prepare/commit/sort ms, retention, request age, selected count, thermal and memory trend over 10–30 minutes. Do not claim exact parity or improved FPS without measured evidence.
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

- [ ] RC1 fix4: compare reference mode against `quest-live`, confirm the logged camera mode, use view roll ±90 without losing the camera position, and verify head fallback for a model without matching JSON.
