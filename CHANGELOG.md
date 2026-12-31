# GaussianSplat-DotNet v0.2.10 — Unity Hub Settings and model load quality

Based on [v0.2.9](https://github.com/takago/GaussianSplat-DotNet/releases/tag/v0.2.9).

- New Unity Editor window: GaussianSplat > Hub Settings. Register multiple
  servers, choose the active server, test a connection, and import StereoKit
  servers.json. API keys are masked and stored outside the project in a local
  user-private plaintext file (Unix directory 0700, file 0600).
- Hub Objects, Text to 3D and Image to 3D use the saved active profile, falling
  back to the existing environment convention if no profiles are saved. Each
  sample keeps its selected server for its current component lifetime.
- TLS checks remain enabled by default; new GUI profiles explicitly default
  to Disabled content signatures for verified HTTPS. Other signature policies
  remain available. No automatic TLS bypass or signature fallback.
- Hub sample quality presets and Custom Gaussian budgets are available in Play
  mode, with displayed/source counts and verified model reload without new jobs.
- Git UPM installation and automatic publication remain standard:
  `https://github.com/takago/GaussianSplat-DotNet.git#upm-v0.2.10`.
- No changes to the rendering engine, Hub server or network protocol. Android
  application ID is unchanged; versionCode 36.

See [release checklist](docs/V0210-RELEASE-CHECK.md) and [Unity guide](docs/UNITY.md).
