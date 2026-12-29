# GaussianSplat-DotNet v0.2.3 — adaptive coverage

- Unified Viewer Objects (SPZ/PLY/SPLAT): LocalCoverageFineAdaptive selection and bounded load-time size correction; retain all valid attributes when the model fits its budget.
- Interactive Viewer Scenes: AdaptiveRoundedRect retains the broad Weight2 selection when adequate, otherwise compares rounded-rectangle alternatives using an approximate central alpha deficit. Existing directional prefetch, retention, fast Jacobian projection and asynchronous upload remain.
- Default High preset: 100,000 Scene Gaussians, 2 sigma, 0.20 s selection interval, XR resolution 75%. Lower Fast and Balanced presets remain. Non-XR display remains at full resolution. Object presets and device detection remain.
- Old exact Fast/Balanced/High Viewer presets are upgraded in memory; custom JSON and explicit options remain supported. Library defaults and enum values are preserved.
- Separate production quota helpers from developer experiments; keep comparison methods and automation. Scene scale correction and Gaussian merging remain experiments, not the default.
- Keep SPZ v4, PLY/SPLAT, animated GLBs, multi-model operations, passthrough, server cache and trust settings. Matching camera sidecars are strongly recommended.

Development evidence: Quest 2 observations with dev14 showed improved central continuity in the generated test_room Scene at 100k/75% and a good broad view in train. At 50k more holes remained; higher render scales reduced performance. Object yosi improved in the earlier adaptive comparison. These are qualitative device observations, not a controlled FPS or memory benchmark of the final build. Adaptive selection is a CPU proxy and may not work equally well for all models. Quest 3/3S performance is not established by these observations.

Android application ID unchanged, versionCode 29. Upgrade with the same signing key. APK: `GaussianSplat-Viewer-v0.2.3-arm64.apk`. See [release checks](docs/V023-RELEASE-CHECK.md) and [design](docs/V023-DEV14-ADAPTIVE-ROUNDED.md).
