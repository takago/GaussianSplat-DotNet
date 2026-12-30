# GaussianSplat-DotNet v0.2.6 — maintenance release

Based on [v0.2.5](https://github.com/takago/GaussianSplat-DotNet/releases/tag/v0.2.5).

- Add version-pinned supplemental license texts to the Unity UPM distribution,
  including ZstdSharp, Zstandard, Unsafe and Bouncy Castle / Apache-derived BZip2.
- Package third-party notices and runtime inventory for the Quest APK in a
  separate ZIP; keep it with the APK when redistributing. Review the exact
  runtime and native dependencies as described in the release checklist.
- Unity and StereoKit Hub samples default to TLS certificate verification ON.
  Controlled development environments can opt out with `GS_HUB_VERIFY_TLS=0`.
  This does not disable the samples' pinned ES256 signature or SHA-256 checks.
  API keys and images may still be intercepted; prefer a trusted CA.
- No rendering or selection algorithm changes relative to v0.2.5. Unity desktop
  Object / GLB, Hub, TextTo3D and ImageTo3D remain the intended scope. Unity
  Scene dynamic selection, XR/IL2CPP and multi-view optimization remain deferred.
- No Hub server changes; Hub v0.7.1 remains supported.

Android versionCode 32; application ID unchanged.

- APK: `GaussianSplat-Viewer-v0.2.6-arm64.apk`
- APK notices: `GaussianSplat-Viewer-v0.2.6-NOTICES.zip`
- Unity UPM: `jp.takago.gaussiansplat-0.2.6.tgz`

See [release checklist](docs/V026-RELEASE-CHECK.md) and
[third-party notices](docs/THIRD-PARTY-NOTICES.md). The notices collector does
not certify legal completeness. UPM is locally built and unsigned; follow
Unity's project security policy and verify provenance before installation.
