# GaussianSplat-DotNet v0.2.8 — Git URL installation for Unity

Based on [v0.2.7](https://github.com/takago/GaussianSplat-DotNet/releases/tag/v0.2.7).

- Unity Package Manager can install the versioned Git package from
  `https://github.com/takago/GaussianSplat-DotNet.git#upm-v0.2.8`.
- The dedicated `upm` branch contains the exact prepared UPM files, compiled
  compatibility DLL, dependencies, notices, shader and examples. No binaries
  are added to main. The source and UPM refs are pushed atomically without force.
- `publish.sh prepare` prints a local Git URL for testing before publication.
- The tgz remains available with `--with-upm`; Git publication is automatic.
- No changes to rendering, Hub API, authentication or TLS policy. Android
  application ID is unchanged; versionCode 34.

See [release checklist](docs/V028-RELEASE-CHECK.md) and
[Unity guide](docs/UNITY.md). Actual Unity/Quest tests and license review are
required before publication.
