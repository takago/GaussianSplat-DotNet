# GaussianSplat-DotNet v0.1.7

Predictive view-dependent Gaussian selection and CPU selection optimizations for Linux and Quest, based on v0.1.6's unified viewer.

## Changes

- Predict head motion and reserve up to 10% of the existing Gaussian budget for anticipated view changes. Directional is the recommended single-scan approximation; Dual camera and OFF are available.
- Faster CPU selection: shared perspective Jacobian rows and a fixed-capacity top-K heap. Legacy/Fast and Standard heap remain selectable for comparison and fallback. No new dependencies or GPU shader changes.
- New dynamic Viewer presets enable Directional prefetch, Jacobian and Fixed Heap. Existing saved settings and explicit library defaults remain compatible; use Reset quality and Save settings to adopt the new preset.
- Keep concise per-request selection diagnostics and optional profiling; verbose prediction comparisons are opt-in in the bundled Viewer.
- Preserve scene/object management, direct grab, passthrough, reference camera navigation, GaussianArt and existing PLY/SPLAT/GLB paths.

## Evidence and limitations

Quest 2 dev8 logs show successful Jacobian + Fixed operation on train.splat at 50,000 selected Gaussians and 0.75 render scale. With active prefetch and 50k results, the observed mean selection time was 302.7 ms (135 requests), compared with 320.2 ms for dev7 Fast + Fixed (79 requests). Head trajectories and thermal conditions were not controlled; these are not guaranteed speedups or a comparison against v0.1.6. No empty selections were reported by the periodic counters in those logs. Visual coverage, exact release APK and full regression checks require local verification. Directional prefetch does not anticipate translation or pure roll, and does not guarantee lower latency or higher FPS.

## Upgrade

Same Android application ID and signing key; application version code 15. Install over the existing app, retaining models and settings. APK: `GaussianSplat-Viewer-v0.1.7-arm64.apk`. External scan data are not bundled. No full covariance precomputation, new projection SIMD, spatial index or SPZ support in this release.

See [README](README.md), [Quest guide](QUEST.md), [selection design](docs/V017-SELECTION.md), [release checklist](docs/V017-RELEASE-CHECK.md) and [notices](docs/THIRD-PARTY-NOTICES.md).
