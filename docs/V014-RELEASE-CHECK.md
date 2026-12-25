# v0.1.4 release candidate checklist

The rc1 branch uses final 0.1.4 metadata (Android version code 12), so the APK tested is the exact APK published. No renderer algorithms or XR lifecycle changes relative to dev7; rc1 adds a tested launch alias, documentation and release tooling. Keep the ordinary viewer default and all comparison profiles. No push until explicitly requested.

## Build and local verification

```sh
bash publish.sh --check-origin
bash publish.sh prepare
```

Prepare runs `make release-check` (CoreSmoke, Python and C# selection parity, profile mocks, mathematical checks, fixture validation) and `make quest-apk` (Linux/shader build, Android publish and APK asset check). It records the commit and APK SHA256. It does not install, tag or push. Check the source diff, docs, APK and third-party notices. Confirm signing key and distribution authorization for bundled assets before public release. Optional actual model parity:

```sh
python3 tools/compare-view-selection.py ~/Downloads/train.splat \
  --cameras samples/ViewCheck/train.cameras.json --camera-indices 0 2 5 9 \
  --counts 50000 --radii 2 3
```

## Manual tests before public release

- [ ] Linux static SPLAT/PLY, GLB static and animated fixtures (`./test.sh static`, `./test.sh robot`).
- [ ] `make quest-install` on Quest 2; ordinary viewer starts, models render, panel interaction works, GLB animation and existing projection guards remain functional.
- [ ] `make quest-live`: 50k/2σ/75%, penalty 1; verify `v0.1.4`, `cost_penalty=1.00`, `project_fast=False`, `update=True`, `display=2160x1188` (runtime-dependent dimensions). Turn head slowly and quickly; confirm no persistent offset and acceptable quality.
- [ ] `./tools/quest.sh perf-start live75` as comparison; `./tools/quest.sh perf-start recommended true` for panel controls and Exit; confirm same settings and no crash.
- [ ] Fixed preview with previously generated correct subset; `make quest-stop` then `make quest-start` to test relaunch, normal Exit and system menu return. Verify logs for unexpected runtime errors.
- [ ] At least 10 minutes of recommended live preview; observe stability, performance, thermal behavior and memory trend. No sustained 72 FPS requirement. Report limitations honestly.
- [ ] Review source, license/third-party notices, release notes and the exact built APK. Keep external datasets out of release.

Optional research (not required for experimental publication): repeated controlled view path, multi-view PSNR/MAE for cost penalty, alternative projection benchmark. See `docs/V014-DEV7.md` for commands. Do not claim these as completed without measurements.

## Publish (explicit, after manual checks)

```sh
bash publish.sh publish --with-apk --device-verified
# Or omit --with-apk for source only.
```

The flag is a human attestation, not an automated device test. Script verifies clean source, prepared HEAD/APK hash, origin fetch/push identity (including SSH URL rewrites), remote main ancestry and absence of an existing tag/release. It pushes main/tag atomically without force, then creates an experimental GitHub pre-release. If release creation fails after push, inspect remote tag/release manually. Existing release assets are not overwritten. No automatic uninstall. If source changes, rerun prepare and test the new APK.
