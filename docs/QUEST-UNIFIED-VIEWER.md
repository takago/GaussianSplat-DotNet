# Unified Quest Viewer — development candidate

> Historical design notes: current Object presets and load policy are in [v0.2.1 Object quality](V021-OBJECT-QUALITY.md).


> Historical development notes. For current operation see [Quest guide](../QUEST.md) and [GaussianArt sample](https://github.com/takago/GaussianSplat-DotNet/tree/v0.2.1/samples/GaussianArt/README.md).

This change layers per-model dispatch above the existing renderers. The normal
`make quest-start` path and legacy reference/train previews are unchanged. The
Quest `make quest-dynamic` entry now opts into the unified UI; Linux's existing
`--dynamic` path stays dynamic-only. The dev3
[optional passthrough mode](QUEST-PASSTHROUGH.md) is available for Quest testing.
The dev5 [multi-model viewer](QUEST-MULTI-MODEL.md) adds independent Quest
instances and Add / Replace / Select controls. Shared transparency sorting and
VRM are not added. The original single-model flow below remains a regression test.

## Build and try

```sh
make test
make dynamic-test
make quest-apk
make quest-install
make quest-dynamic MODEL=train.splat COUNT=50000 RADIUS=2 SCALE=0.75
# In Models: Scene, Auto, matching camera, Load selected model.
make quest-push MODEL=samples/GaussianArt/output/magic-circle.glb
# In the same running app: Models -> Refresh -> magic-circle.glb -> Object -> Replace selected model.
# Alternatively: make quest-dynamic MODEL=magic-circle.glb
make quest-log
```

APK build uses the existing package ID, signing procedure and development version
metadata. No release is published; use the same signing key to retain app files.
Do not uninstall to switch render modes.

## Selection rules

- PLY/SPLAT Auto: count eligible records after loading; all if within budget,
  existing Screen Area Dynamic backend otherwise. Explicit Fixed chooses evenly
  spaced eligible IDs once; explicit Dynamic keeps the original selection path.
- Both PLY/SPLAT modes use the full-source normalization and camera placement.
  The current 2,097,152 source-record limit remains, even in explicit Fixed.
  Use the legacy viewer for files outside this limit.
- GLB: Auto only, static vs animated based on clips. Existing uncompressed SH0
  GLB loader and GltfPlayer are used; no camera sidecar or fit trim for GLB.
  Load budget applies before normalization, so excess GLB splats are sampled by
  the existing loader. Increase budget and reload if small parts disappear.
- `Render: Auto (change)` cycles Auto / Fixed / Dynamic for PLY/SPLAT before
  loading. A new model selection starts at Auto; choices are not persisted.
- Fixed/Animated budget changes apply on next model load. Radius and tight bounds
  update live. Dynamic budget changes retain the existing capacity constraint;
  `Selection: frozen` freezes Screen Area selection, not the Fixed backend.
- Animated has play/pause, restart, and next clip. Pause retains the animation
  time; restart retains play/pause state. Model grab uses rest bounds.
- CPU loading uses a worker. GPU creation, pose, draw and disposal are on the XR
  frame thread. GLB load cancellation is checked before/after parsing, not inside
  the existing loader. Current model stays until CPU load and replacement
  renderer construction succeed; peak memory can include two models during a
  switch. Resource lifetime follows existing StereoKit wrappers/finalizers.

## Regression checklist (device verification required)

1. Train, Auto -> Dynamic: matching camera, scene scale, Home, Overview,
   head movement, monitor, 50k budget, no regression against v0.1.5.
2. Switch to transferred magic-circle.glb in the same running process: Animated,
   inspect independent rotation, pause/resume, restart, grab and scale.
3. Switch to a small PLY/SPLAT: Fixed and all eligible records under budget;
   reload train explicitly Fixed, then Dynamic. Fixed mode is not expected to
   match large-scene dynamic quality. Switch back to train Auto.
4. Cancel and reject a broken GLB; prior model remains visible. Repeat model
   switches and exit/relaunch; check memory, Android logs, FPS and P95/P99.
5. Verify original `quest-start`, `quest-live` and Linux normal/dynamic modes.
   The new mock-ADB and CoreSmoke tests are not hardware validation.
