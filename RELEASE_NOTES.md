# GaussianSplat-DotNet v0.1.6

## Highlights

- Unified Quest viewer is the default app-icon launch: fixed/dynamic/animated models, one background Scene and multiple Objects.
- Separate Scene/Object file catalogs and upload commands, transactional background replacement, main-panel camera navigation.
- Optional OpenXR passthrough, minimized controls, direct object pinch selection and independent manipulation.
- Simplified main/detail panels, placement-based rendering policy, separated load lifecycle and scene/session management.
- GaussianArt procedural generation and two animated Gaussian GLB samples, including Namu Amida Butsu.
- Expanded regression checks for placement, catalog, camera navigation, grab math, scene reservations and GLB generation.

Quest 2 qualitative user checks during dev1–dev12 include magic-circle playback, passthrough, train plus magic circle, direct object interaction and improved UI. This is not a controlled performance benchmark or a comprehensive long-run test. The final APK must be verified separately before publication.

## Upgrade

Keep the app ID and signing key. Upload scenes and matching camera sidecars using `make quest-push-scene`, objects using `make quest-push-object`. Flat files remain on device but no longer appear in standard pickers. The previous explicit legacy and performance routes remain available. New Quest presets use scale 0.70; saved settings take precedence. Linux renderer/viewer paths remain available.

## Known limitations and deferred work

No global cross-model transparency sort, real-world occlusion, whole-scene persistence, dynamic GLB selection, predictive head-motion selection, SPZ, SVG parser or LLM generation. Temporary memory demand can increase during scene replacement. External scans and generated GLBs are not included. This release is the intended base for later predictive prefetch and SPZ development.

See [README](README.md), [Quest guide](QUEST.md), [release checklist](docs/V016-RELEASE-CHECK.md), and [third-party notices](docs/THIRD-PARTY-NOTICES.md).
