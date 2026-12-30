# v0.2.4 release checklist

Base: v0.2.3 plus subsequent README update. Hub: v0.7.1. No rendering algorithm changes intended.

- [ ] `make samples-build`: all six samples build; CPU demo passes.
- [ ] Linux: Object, Scene with matching camera sidecar, Animation, existing Viewer and LibraryHost.
- [ ] Hub: search, signed download, cache, display. TextTo3D: explicitly authorized generation, polling and display; resume a known job without resubmission. No credentials in sources/logs/APK.
- [ ] `bash publish.sh prepare`: existing release tests, official SPZ oracle, desktop and APK builds pass.
- [ ] Install the exact prepared APK (`bash tools/quest.sh install`); check startup/relaunch, SPZ/PLY/SPLAT/GLB, scene camera, object grab, animation, passthrough and existing Hub access on available Quest hardware. See [previous regression checklist](V023-RELEASE-CHECK.md).
- [ ] Record actual results, device coverage and limitations below. Do not claim untested platforms or mark a failed test as passed. Review documentation and third-party licensing.
- [ ] `bash publish.sh publish --with-apk --device-verified` only after required checks.

## Results

Record observations here before final prepare/publish. If this document changes after prepare, commit and rerun prepare (the script binds the APK hash to HEAD).
