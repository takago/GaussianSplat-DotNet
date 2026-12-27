# GaussianSplat-DotNet v0.2.2 — bundled animated art samples

- Bundle the original Astral Resonance and Nembutsu (南無阿弥陀仏) animated
  Gaussian GLBs in the desktop and Quest Viewer. In Add Object, select
  Sample: Astral or Sample: Nembutsu without generation or a server.
- Keep the original 12-second node animations, GLB loader, renderer, and
  server distribution API. Existing user models and settings are not migrated.
- Remove the old sample-only C# GaussianArt generator, CLI, generator smoke
  tests and Make targets. The original code remains in the v0.2.1 tag;
  future generation belongs to an optional Python service, not this Viewer.
- Replace generator-dependent tests with loader/playback regression checks;
  verify the bundled assets against the APK contents.

Android application ID unchanged, versionCode 28. Upgrade with the same signing
key. APK: `GaussianSplat-Viewer-v0.2.2-arm64.apk`.

No new renderer or performance claim. The Python GaussianArt service is not
part of this release. See [sample notes](samples/GLB/README.md),
[third-party notices](docs/THIRD-PARTY-NOTICES.md) and
[release checks](docs/V022-RELEASE-CHECK.md).
