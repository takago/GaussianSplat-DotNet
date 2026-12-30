# GaussianSplat-DotNet v0.2.5 — Unity 6 URP and Hub generation

- Unity desktop backend with shared C# Core: SPZ v4 / PLY / SPLAT Objects,
  uncompressed Gaussian GLB node animation, Editor initial-pose preview,
  asynchronous add/replace/remove, adaptive fixed Object selection and quality presets.
- Unity Hub Object catalogue, pinned ES256 verification and SHA-256 asset checks;
  TextTo3D and ImageTo3D (local JPEG/PNG or camera snapshot). Explicit submission,
  automatic stale-service refresh for Hub v0.7.1, timestamp naming and job errors.
- StereoKit gains the shared generation API and ImageTo3D / Simple C# examples.
  Existing Linux and Quest renderer, adaptive Scene selection and Viewer behavior retained.
- Source installer preserves existing Unity GUIDs. New local UPM tarball build
  with optional importable Examples; see [Unity guide](docs/UNITY.md).
  No public Unity registry or new NuGet feed.
- Unity Scene dynamic selection/prefetch, Unity XR/Quest IL2CPP and multi-view
  performance are deferred. Unity desktop is the intended initial target.
  Hub's persistent service discovery fix belongs to a subsequent Hub release.

Android versionCode 31. APK: `GaussianSplat-Viewer-v0.2.5-arm64.apk`.
UPM: `jp.takago.gaussiansplat-0.2.5.tgz` (when reviewed and attached).
See [release checklist](docs/V025-RELEASE-CHECK.md) for actual verification scope.
