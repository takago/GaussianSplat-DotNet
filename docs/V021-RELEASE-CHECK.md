# v0.2.1 release checklist

Base: published v0.2.0 commit `7e7061e6175d2a4d67bec1819e515232846a9fd1`. Final Android versionCode 27, same app ID and signing key. Companion server v0.1.0 unchanged.

## Prepare (does not push)

From the repository root on the release candidate branch, review committed changes, activate the existing SPZ reference environment (see [reference instructions](V019-DEV2-SPZ.md)), and run:

```sh
bash publish.sh --check-origin
bash publish.sh prepare
```

The script checks the exact base, clean tree, version and tracked files, runs `make release-check` (CoreSmoke, selection/projection, viewer scene/quality, SPZ, remote, GaussianArt, library build and mock ADB checks), official SPZ reference parity and APK build. It records HEAD and SHA-256 of the APK. Do not bypass failing checks.

## Final-build device checks

- Install the prepared APK with `make quest-install`; keep existing models, cache, settings and signing key. Clear selection experiment via `bash tools/quest.sh object-experiment-clear`, then `make quest-start`. Test cold launch and relaunch. Check `ViewerDevice` and `ObjectLoad` logs.
- On Quest 2, small source (e.g. 5k GLB) offers Full without quality buttons. Medium and large PLY/SPZ show source counts and only distinct feasible choices. Try Balanced and Ultra on the same large model; log actual retained counts, FPS/P95/P99 and observe density and direct grab. Verify unknown metadata fallback and budget/model-limit rejection; no need to modify real model data.
- With a Scene and multiple Objects, ensure remaining reservation is respected, scene camera/navigation, replacement, passthrough, grab, save/restore Home and animation remain usable. Test GaussianArt sample(s). Global Quality still applies after restart; Object quality is independent.
- Verify local PLY/SPLAT/SPZ/GLB and Linux ordinary viewer and unified `--server-viewer`. Remote list, download, cancel, cache hit, signed SPZ/GLB and camera sidecar with trusted key; verify tamper/transport tests via `make remote-test`. See [v0.2.0 checklist](V020-RELEASE-CHECK.md) for full server regression guidance. No credentials in logs.
- If a Quest 3/3S is available, check detected profile and doubled budgets; if not, explicitly record untested hardware. Do not present doubled budgets as measured performance. Verify no crashes, regressions, unexpected acceptance of signatures or data loss. Review tracked files and notes.

## Publish

Only after final build review and device tests:

```sh
bash publish.sh publish --with-apk --device-verified
```

The script checks prepared commit and APK digest, exact v0.2.0 ancestry, remote fetch/push identity and remote main before atomic push of main/tag. It never force pushes or overwrites existing releases. If release creation fails after a successful push, inspect remote status before retrying. Developer observations from prerelease builds are not final-device verification.
