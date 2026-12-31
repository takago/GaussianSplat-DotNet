# GaussianSplat-DotNet v0.2.7 — Hub TLS and signature policy

Based on [v0.2.6](https://github.com/takago/GaussianSplat-DotNet/releases/tag/v0.2.6).

- Unity and the shared Hub object API support Required, Optional and Disabled
  content signatures. Optional rejects invalid or untrusted signatures.
- Use the platform/runtime trust store with normal HTTPS certificate and hostname
  verification. No new Hub-specific CA store, certificate or private key.
- Unity and StereoKit environment helpers share one policy. Without an explicit
  setting, existing pinned-key configurations stay Required and keyless
  configurations use Optional. See `GS_HUB_SIGNATURE` in the Unity guide.
- SHA-256, size and manifest checks, cache verification, model decoding, API
  authorization, origin restrictions and generation submission behavior are unchanged.
- The existing static Unity DisplayAsync API stays strict; use the client instance's
  DisplayDownloadedAsync with a result downloaded by that client.
- No rendering/selection changes. Android application ID is unchanged;
  versionCode 33. Confirm system CA access on actual desktop Unity and Quest.

Artifacts: `GaussianSplat-Viewer-v0.2.7-arm64.apk`,
`GaussianSplat-Viewer-v0.2.7-NOTICES.zip`,
`jp.takago.gaussiansplat-0.2.7.tgz`.

See [release checklist](docs/V027-RELEASE-CHECK.md). Do not publish
unverified binaries. Existing third-party and bundled model notices remain.
