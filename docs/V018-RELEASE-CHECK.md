# v0.1.8 release checklist

1. Verify that the branch is based on the local published `v0.1.7` tag (release commit prefix `8e3b835`), and review the cumulative diff, including dev1 preset changes. Commit only the reviewed source; exclude models, logs, secrets and build products. `bash publish.sh --check-origin` verifies both fetch and push identity and connectivity.
2. `bash publish.sh prepare` runs all release regression targets and builds the versioned APK, then records the exact HEAD and APK SHA256. No push occurs. All checks must pass. Optional real-model A/B parity: `GSPLAT_DEV8_MODEL="$HOME/Downloads/train.splat" make test`.
3. `make quest-install` and `make quest-start` install/start the prepared APK. Do not uninstall or retransfer already installed models. Verify version 0.1.8, code 17, the existing app ID and signing compatibility. Check app-icon cold launch and exit/relaunch.
4. In Quality, select each preset, verify active settings do not change until restart, verify the saved choice after restart and check the startup log for budget, scale, Jacobian, Fixed and Directional. Verify legacy/custom JSON and CLI overrides, and the optional session capacity limit. High may be slow; finish using Balanced or Fast on Quest 2. A restart does not persist unsaved scene placement.
5. Check train/room with matching cameras, Scene replacement while retaining Objects, camera navigation, no Scene, add/remove and visibility, single/two-hand direct grab, animated GLB/GaussianArt, passthrough, cancellation and error handling. Check Linux dynamic and fixed/GLB routes.
6. Compare v0.1.7 and 0.1.8 under matching quality and head motion (do not compare different presets); monitor FPS, selection times, first draw age and visual coverage. The refactor does not intend to change the ranking, rendering or latency. Resolve regressions before publishing. Review README and third-party rights, the APK SHA256 and clean Git status.

```sh
bash publish.sh publish --with-apk --device-verified
```

The script checks remote main against the exact local v0.1.7 base, verifies fetch/push identity, and atomically pushes main and the new tag without force. It does not overwrite an existing release. If GitHub release creation fails after push, inspect the remote and create the release manually if absent; do not rerun blindly.
