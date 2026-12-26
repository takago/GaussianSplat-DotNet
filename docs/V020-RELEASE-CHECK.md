# v0.2.0 release checklist

Base: v0.1.9 `71b23ba9daa619a4ec3ad81dfe4a404035fd4f1c` plus dev1. This is a network-integration release, not an Object quality change. Developer report: Quest remote download/display succeeded; a high-density Object appeared sparse relative to SuperSplat. The Fixed sampling hypothesis is unconfirmed. Defer quality experiments to v0.2.1, and preserve GaussianArt sources.

## Prepare (no push)

Use .NET 10/Android SDK, zstd CLI, NumPy and the pinned SPZ reference environment (see [v0.1.9 guide](V019-DEV2-SPZ.md)). From a clean named branch:

```sh
source ~/spz-reference-venv/bin/activate
bash publish.sh --check-origin
bash publish.sh prepare
```

This runs the full previous release checks, `make remote-test` (including actual Python-produced JWS fixture, rejection, cache and transport checks), independent SPZ reference parity and the Linux/Quest builds. The prepared HEAD and APK SHA-256 are recorded. No skipped/failed test is a pass.

## Manual final-build checks

- Install the prepared APK (`make quest-install`, `make quest-start`); same signing key, version 0.2.0/code 21. Do not uninstall or delete data. Verify cold launch/relaunch and local PLY/SPLAT/SPZ/GLB, Scene camera navigation, grab, presets, passthrough and multiple models.
- Start the companion server on Linux with the existing data/key; use a trusted profile with Required signature policy and pinned public key. Test remote Scene and Object; include an animated Gaussian GLB and a matching camera sidecar. Repeat download and confirm cache hit. Check connection/search, cancel, and server outage during transfer: current scene must remain usable. Verify Linux `--server-viewer` too.
- Check the other signature modes with a temporary test server/unsigned item. Do not alter the production signing key. Test trusted HTTPS and explicit per-profile development bypass if available; label untested conditions as such. No credentials in logs. Never treat content signing as TLS authentication. Check `make remote-test` for tamper/redirect rejection. Review known limits in the [integration guide](V020-DEV1-SERVER.md).
- High-density Object gaps are a known non-gating quality limitation; crashes, corrupt downloads, unexpected acceptance of invalid signatures, failures to preserve existing data and regressions of local supported formats are release blockers.
- Review license and tracked files; `servers.json`, private keys, model cache, external data and build artifacts must stay untracked. Docker testing of the companion is deferred; not a claim of Docker verification.

## Publish

```sh
bash publish.sh publish --with-apk --device-verified
```

Only pass the flag after checking the final build. The script checks exact v0.1.9 ancestry, HEAD/APK digest and remote origin/fetch/push identity (SSH 443 and URL rewriting supported). Pushes main/tag atomically only if remote main still equals v0.1.9, then creates the GitHub release. No force push or overwrite. Inspect remote if publication status is uncertain.
