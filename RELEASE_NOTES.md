# GaussianSplat-DotNet v0.2.5 — Unity 6 URP and Hub generation

- Unity desktop backend with shared C# Core: SPZ v4 / PLY / SPLAT Objects,
  uncompressed Gaussian GLB node animation, Editor initial-pose preview,
  asynchronous add/replace/remove, adaptive fixed Object selection and quality presets.
- Unity Hub Object catalogue, pinned ES256 verification and SHA-256 asset checks;
  TextTo3D and ImageTo3D (local JPEG/PNG or camera snapshot). Explicit submission,
  automatic stale-service refresh for Hub v0.7.1, timestamp naming and job errors.
  TLS certificate checking defaults to ON; controlled development environments
  can explicitly set `GS_HUB_VERIFY_TLS=0`. Content signatures remain mandatory.
- StereoKit gains the shared generation API and ImageTo3D / Simple C# examples.
  Existing Linux and Quest renderer, adaptive Scene selection and Viewer behavior retained.
- Source installer preserves existing Unity GUIDs. New local UPM tarball build
  with optional importable Examples; see [Unity guide](docs/UNITY.md).
  No public Unity registry or new NuGet feed. Version-pinned third-party license
  texts accompany the UPM package; APK notices are distributed alongside the APK.
- Unity Scene dynamic selection/prefetch, Unity XR/Quest IL2CPP and multi-view
  performance are deferred. Unity desktop is the intended initial target.
  Hub's persistent service discovery fix belongs to a subsequent Hub release.

Android versionCode 31. APK: `GaussianSplat-Viewer-v0.2.5-arm64.apk`.
Keep the accompanying `GaussianSplat-Viewer-v0.2.5-NOTICES.zip` with the APK.
UPM: `jp.takago.gaussiansplat-0.2.5.tgz` (when reviewed and attached).
See [release checklist](docs/V025-RELEASE-CHECK.md) for actual verification scope.
