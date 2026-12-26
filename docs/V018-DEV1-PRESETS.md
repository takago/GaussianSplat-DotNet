# v0.1.8-dev1 — simplify viewer quality

> Historical candidate notes. See [v0.1.8 release checklist](V018-RELEASE-CHECK.md) for the current workflow.

Based on the v0.1.7 release source archive. This candidate changes the shared dynamic Viewer presentation and its startup quality policy, not projection, ranking, prefetch, renderer, shader, JSON schema or public library APIs.

- Fast: 30k per model, 60% XR resolution, initial total cap 75k.
- Balanced: 50k, 70%, 75k (fresh default).
- High: 75k, 100%, 100k (25k headroom for objects; device performance unverified).
- All use radius 2, interval 0.20 s, Directional, Jacobian, Fixed Heap and the v0.1.7 recommended tuning. Non-XR desktop resolution remains native.
- Quality is global, available without a model. Clicking a preset explicitly saves the complete DynamicQuality record. Active startup quality is immutable for the current session; even models loaded after saving use the current session's settings. Restart to apply; no implicit restart or model unload. Scene state is not persisted. Existing saved settings are untouched until a preset is selected. Explicit launch overrides take precedence; any nonmatching record is labelled Custom.
- Removed per-model budget/radius/selection switches from the normal dynamic Viewer UI. Existing library and JSON controls remain available, as do legacy/performance launch paths. Total cap adjustment remains under More capacity options (session-only).

## Before release

1. `make test`, `make viewer-scene-test`, `make dynamic-test`, `make dev8-test`, `make build`, `make quest-apk`.
2. Install over v0.1.7 without uninstalling; verify model files, Home and existing JSON remain. Select Fast, Balanced, High separately; check the active/next-launch labels. Save a different preset while an object is selected; current models and subsequent loads before restart must retain the active configuration.
3. Restart using app icon after exit or `make quest-start` (no explicit extras). Check Startup quality in `make quest-log` for expected budget/scale/kernel/heap/prefetch. Verify High leaves at least 25k capacity after loading a 75k scene; try adding objects and capacity adjustments.
4. Verify scene replacement, background cameras, direct grab, animation, passthrough, visibility, model loading cancellation and Linux dynamic viewer. Compare Balanced against v0.1.7 under the same view and settings. Test Fast/High on the target device; do not assume they meet a particular FPS target.
5. Check Custom settings, explicit command-line overrides, and a save failure. Review docs and device results before preparing the final release; publishing is disabled in this candidate.
