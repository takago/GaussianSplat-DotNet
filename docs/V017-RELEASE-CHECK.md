# v0.1.7 release checklist

Do not publish until the committed candidate passes local tests and the exact versioned APK has been checked. The dev8 device logs are not final-APK verification.

1. Apply the release delta to the tested dev8 work tree; review the entire cumulative diff from v0.1.6. Commit the intended changes only (exclude external models, logs, build artifacts, secrets). `bash publish.sh --check-origin` checks fetch/push identity and connectivity.
2. `bash publish.sh prepare` runs `make release-check` and builds the APK. It records the exact HEAD and APK SHA256; no push. Resolve any failure before continuing. Optional real-model parity/benchmark: `GSPLAT_DEV8_MODEL="$HOME/Downloads/train.splat" make test` (synthetic views; no timing threshold).
3. `make quest-install`, `make quest-start` with the same signing key. No model re-transfer or uninstall needed if files remain. Check app icon cold launch and v0.1.7 log, train/room with matching cameras, scene navigation, object add/remove, no scene, passthrough, direct pinch and two-hand scaling, animated GLB/GaussianArt, failed/cancelled load and exit/relaunch. Check Linux PLY/SPLAT and GLB paths too.
4. Check saved settings are retained. In Quality choose Reset quality then Save settings if migrating to the recommended preset; verify Jacobian, Fixed, Prefetch ON, Directional, profile OFF, with current render scale unchanged. Verify the fallback modes and that OFF/Directional/Dual switch without a crash. Confirm normal stationary selection, rapid turns, stop/reversal, selection after moving a scene, and no unexpected blank views. Monitor FPS, select_ms, request_age_ms, empty_results and discarded. Check detailed diagnostic opt-in on desktop if needed. Do not equate FPS with coverage or display latency.
5. Check version code 15, app ID, signing compatibility, APK SHA256, README/third-party rights and clean working tree. No external scans or generated GLBs are published.

```sh
bash publish.sh publish --with-apk --device-verified
```

This explicitly publishes the prepared commit and APK; it requires remote main at the locally verified v0.1.6 base (e0edf75 prefix, exact resolved tag commit and ancestry). The script atomically pushes main/tag, never force-pushes or overwrites a release. If release creation fails after a successful push, inspect the remote before any retry. Local development branch is retained.
