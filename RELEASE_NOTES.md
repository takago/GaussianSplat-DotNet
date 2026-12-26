# GaussianSplat-DotNet v0.2.1 — Object quality and load-time presets

Improves high-density static Object rendering while preserving the existing Scene pipeline and server integration.

- Fixed SurfaceArea selection for PLY/SPLAT/SPZ Objects replaces uniform sampling when the valid source exceeds the load budget. All valid records are retained when they fit. Selection runs at load time, not every frame.
- Per-Object Fast / Balanced / High / Ultra quality, independent of the global Scene quality and XR render scale. Quest 2 and fallback budgets are 30k / 50k / 75k / 100k; Quest 3/3S are automatically detected and provisionally use twice these values. Initial aggregate reservations are 100k / 200k respectively (subject to explicit startup settings and the existing 300k ceiling).
- Source Gaussian counts in local and server lists. Load choices are filtered by source count and remaining reservation. Full is offered when feasible; a single choice needs no quality selection button. GLB remains all-or-error with automatic animation detection.
- Retain the developer-only comparison modes and reproducible PC captures. Separate production selection from experiment configuration and encapsulate asynchronous picker metadata caching.
- Preserve Directional Scene prefetch, Jacobian projection, Fixed Heap, async selection, local formats, direct grab, passthrough, GaussianArt and v0.2.0 server signature/TLS/cache behavior.

## Evidence and limits

During development, Quest 2 testing reported improved density with Importance versus Uniform, and a preference for SurfaceArea. SurfaceArea at 100k and 100% render scale was reported visually good but slower; Importance at 100k was reported around 30 FPS. These are developer observations, not a controlled benchmark or a final-build verification. No Quest 3/3S FPS measurements are available; doubled budgets are provisional, not a promise of equivalent FPS. Source metadata precedes filtering, and reduced budgets may still lose detail. The existing 300k aggregate ceiling, dynamic-source limit and per-instance transparency sorting remain. No new renderer, SPZ encoder or server changes are required.

## Upgrade

App ID unchanged; Android versionCode 27 upgrades v0.2.0 (21) and dev1–dev5 builds when signed with the same key. APK: `GaussianSplat-Viewer-v0.2.1-arm64.apk`. No uninstall, cache deletion or model migration needed. Clear any development selection override with `bash tools/quest.sh object-experiment-clear` to use the normal SurfaceArea policy.

See [README](README.md), [Quest guide](QUEST.md), [Object quality policy](docs/V021-OBJECT-QUALITY.md), [server integration](docs/V020-DEV1-SERVER.md), and [release checklist](docs/V021-RELEASE-CHECK.md).
