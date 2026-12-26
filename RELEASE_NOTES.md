# GaussianSplat-DotNet v0.2.0 — Server connectivity

Adds optional remote content retrieval from GaussianSplat-Server v0.1.0 without changing the local rendering, selection, shaders, quality presets or model formats of v0.1.9.

- Shared Linux (`--server-viewer`) and Quest remote model picker, Scene/Object catalogue search, thumbnail preview, download progress/cancellation and local cache.
- Multiple server profiles, optional Bearer authentication, per-server TLS certificate validation (enabled by default), explicit development HTTP/TLS overrides, ES256 signature policies Required/Optional/Disabled and trusted public key import.
- Verify manifest identity and asset digests/lengths before cache promotion and loading; reuse verified cached bytes. Cache hits still require server access. No automatic trust of remotely supplied signing keys.
- SPZ v4 and compatible Gaussian GLB; preserve animation, matching camera files, existing local models and GaussianArt sources.

## Developer evidence and limits

The developer confirmed download and display on Quest using dev1 with the Linux-hosted server. A high-density Object appeared sparse compared with SuperSplat. Static Objects still use Fixed uniform sampling under the existing budget; the cause has not been isolated by a controlled comparison. Dynamic Object selection/quality experiments are deferred to v0.2.1. No new XR FPS or transfer benchmark is claimed. No claim of independent device verification of every signature policy, GLB, TLS or cache scenario is made from this report alone. See [release checklist](docs/V020-RELEASE-CHECK.md).

The cache has no automatic quota, offline catalogue, rollback/freshness protection or automatic repair. API keys are stored locally in plaintext; avoid distributing administrator keys and use validated HTTPS. The companion server's Docker deployment is not verified. Only trusted model sources should be used; signing is not a geometry safety guarantee.

## Upgrade

App ID unchanged; versionCode 21 upgrades v0.1.9 and v0.2.0-dev1 when signed with the same key. APK: `GaussianSplat-Viewer-v0.2.0-arm64.apk`. No uninstall, retransfer, cache reset or GaussianArt migration required. See [README](README.md), [Quest guide](QUEST.md), [server integration](docs/V020-DEV1-SERVER.md) and [release checklist](docs/V020-RELEASE-CHECK.md).
