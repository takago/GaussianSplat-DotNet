# v0.1.9 release checklist

Base: published v0.1.8 `b9cb2051c3160c97a0213070d581257a9700739c`. Review the cumulative source diff. Do not commit external scans, generated SPZ, credentials, APKs or test logs. The publisher verifies the exact tag, clean tree, version, app ID, tracked-file policy and remote identity (including SSH URL rewriting). It never force pushes.

## Prepare (no push)

Install .NET 10 SDK / Android workload, Android SDK/JDK, Python 3, NumPy, zstd CLI, ADB and GitHub CLI. Use the existing reference environment, or create it per [SPZ guide](V019-DEV2-SPZ.md) with Niantic commit `467602e5fb483717f1b83a7cc3b63a11d1f1b6ab`.

```sh
source ~/spz-reference-venv/bin/activate
bash publish.sh --check-origin
bash publish.sh prepare
```

`prepare` runs `make release-check`, synthetic SH0–4 official reference parity and `make quest-apk` (which also builds the Linux viewer). It records HEAD and APK SHA256 only after success. Stop on any failure. Verify official package provenance separately; the script uses the active Python environment and does not install packages. For real-model oracle comparison (if not already checked), run:

```sh
bash tools/spz-reference.sh "$HOME/Downloads/train.splat"
```

This regenerates only the generated `test-logs/spz-reference/converted.spz`, not the input or the existing `~/Downloads/train.spz`. Keep the successful comparison log. [Measured evidence](V019-RESULTS.md) does not substitute for these checks.

## Manual final-build tests

- Linux: inspect and display demo.spz, train.spz with matching camera data, fixed/dynamic routes; compare against original SPLAT at equal settings. Smoke-test PLY/SPLAT/animated GLB. Review any orientation, missing geometry or color regression.
- Quest: `make quest-install`, `make quest-start`; confirm version 0.1.9 / code 19 and existing app data. No uninstall or retransfer of existing models is needed. Verify cold app-icon launch, exit/relaunch, train.spz Scene, capture-camera navigation, Add Object with SPZ, direct grab, Scene replacement retaining Objects, passthrough, existing PLY/SPLAT/GLB/GaussianArt, Quality presets and restart behavior. If needed, `make quest-push-object MODEL=test-logs/spz-fixtures/demo.spz`.
- Check cancellation, malformed-file failure without losing the existing scene, and repeated loading. Review `make quest-log` for errors. Compare SPZ and SPLAT under the same Balanced preset and similar views; no numerical FPS claim is required unless measured. Do not claim higher-SH rendering or support for older/extension-bearing SPZ.
- Review license notices, README, release notes, and final APK. Check the recorded HEAD and APK SHA256. Only certify `--device-verified` after the manual checks pass. Document remaining non-gating limitations separately.

## Publish

```sh
bash publish.sh publish --with-apk --device-verified
```

This pushes HEAD to main and the annotated v0.1.9 tag atomically only when remote main still matches v0.1.8, then creates the GitHub release with the prepared APK. If the push or release creation has an uncertain status, inspect remote main/tag/release before retrying; never force push or overwrite an existing release. The local development branch is retained.
