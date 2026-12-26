# GaussianSplat-DotNet v0.1.8

Usability and maintenance release based on v0.1.7. The existing projection, ranking, predictive selection, rendering and model formats are unchanged.

## Changes

- Global Quality presets: Fast (30k / 60% XR), Balanced (50k / 70% XR, recommended), High (75k / 100% XR). Select to save, then restart the viewer to apply; current model allocations stay unchanged until restart. High has a 100k initial scene cap; Fast and Balanced have 75k. High can be slow on Quest 2.
- Remove per-model algorithm switches from the normal Viewer UI. All three presets use Directional prefetch, Jacobian, Fixed Heap, radius 2 and a 0.20 s selection interval. Existing JSON and explicit launch overrides retain their behavior (Custom if not matching a preset). Advanced scene capacity remains optional.
- Separate selection orchestration, legacy/optimized projection kernels, quality settings, model source, renderer prediction/selection and statistics into focused files. Separate independent CPU test groups. No new dependencies, public API changes or hot-loop changes.
- Preserve scene/object handling, direct grab, capture camera navigation, passthrough, animated GLB and GaussianArt. Existing library defaults remain unchanged.

## Upgrade and verification

Same Android application ID and signing policy; version code 17 (also upgrades dev1's code 16). Install over the existing app with the same key. Existing files and settings remain. APK: `GaussianSplat-Viewer-v0.1.8-arm64.apk`.

See [README](README.md), [Quest guide](QUEST.md), [release checklist](docs/V018-RELEASE-CHECK.md) and [refactoring notes](docs/V018-REFACTORING.md). No new performance claim is made. SPZ, covariance precomputation, new SIMD and new spatial indexing are outside this release. External model data are not bundled.
