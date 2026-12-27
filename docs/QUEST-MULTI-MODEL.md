# Quest multi-model viewer — dev5 candidate

> Historical design notes: current Object presets and load policy are in [v0.2.1 Object quality](V021-OBJECT-QUALITY.md).


> Historical development notes. For current v0.1.6 operation see [Quest guide](../QUEST.md) and [GaussianArt sample](https://github.com/takago/GaussianSplat-DotNet/tree/v0.2.1/samples/GaussianArt/README.md).

The unified Quest viewer supports independent model instances. The shared SK
frame loop and dev3 passthrough host are unchanged; the original render backends
and shader are reused. Linux `--dynamic` and Quest legacy launch paths remain
single-model. No XR restart is needed to add or select an instance.

## Build and run

```sh
make test
make dynamic-test
dotnet run -c Release --project tests/ViewerSceneSmoke/ViewerSceneSmoke.csproj
make quest-apk
make quest-install
make gaussianart-sample2
make quest-push MODEL=samples/GaussianArt/output/magic-circle-namuamidabutsu.glb
make quest-dynamic MODEL=train.splat COUNT=50000 RADIUS=2 SCALE=0.75
```

Use the already transferred train and matching camera sidecar. In the viewer:

1. Scene / Auto / matching camera / Load selected model.
2. Models -> Refresh -> magic-circle-namuamidabutsu.glb -> Object / Auto ->
   **Add to scene** (not Replace selected model). The train stays in the scene.
3. Scene objects shows both entries. Select #n changes which entry receives
   transform, quality, camera/home, visibility, animation and hand-grab controls.
4. Hide #n / Show #n affect only that instance. Remove selected releases that
   session and selects another entry if present. It never deletes source files.
5. Add / replace from files opens the file list. Add to scene retains existing
   entries; Replace selected model replaces just the selected one. The initial
   load still uses Load selected model. Duplicate paths are permitted and have
   distinct instance IDs. Turn Restore Home off to place a duplicate separately.
6. Test Passthrough ON/OFF. Hide the train to see the physical surroundings with
   the magic circle; dense train Gaussians may obscure the passthrough.

## Resource policy

- At most four instances; default aggregate GPU reservation 75,000 Gaussians.
  Startup COUNT raises the initial ceiling if larger than 75,000. The scene
  panel Cap -25k / Cap +25k adjusts the total (25k–300k, never below existing
  reservations) without resizing existing models; this is not persisted.
  Each additional load requests at least the original startup per-model budget,
  limited by remaining aggregate capacity. The file picker displays both the
  add and replace budgets before loading.
- Dynamic reserves allocated capacity even if current selection is smaller,
  Fixed/Animated reserve the actual loaded count. Hidden entries retain their
  reservations. Removing an entry releases its logical reservation; actual
  native reclamation follows the existing StereoKit wrapper lifetime.
- A 50k train leaves 25k available, enough for the existing magic circles.
  Adding a GLB that would be sampled down is rejected, preserving its details.
  Replacement retains the existing GLB sampling behavior. Existing models stay
  visible during CPU loading, cancellation or validation failure.
- Combined retained Dynamic source records may not exceed the original source
  limit (2,097,152). Transient CPU load and GPU replacement peak memory can be
  higher than steady state. This is not a guaranteed memory or frame-rate cap.
- The quality panel adjusts the selected instance only. Dynamic budget remains
  bounded by its original allocation; changing a fixed/animated next-load
  budget requires a replacement load. Resolution still requires restart; Save
  settings uses the existing single startup settings file. Home is still keyed
  by file and Object/Scene, not by instance. Scene arrangements are not saved.
- Hidden animations keep their playback clock; hidden instances skip updates
  and draws. Background and object submissions use a common view; there is no
  global Gaussian sort across instances. StereoKit controls mesh ordering.
  Intersecting transparent models and VRM occlusion may be incorrect.

## Regression and acceptance (real hardware required)

- Compare train-only FPS and selection with dev3. Add sample1 and sample2
  separately; verify train remains while animation runs, and background updates
  as the head moves. Select each entry; only its transform changes.
- Pause/resume selected magic circle, switch selection to train and back; verify
  its pose, visibility, quality and playback state survive. Hide/show, remove,
  cancel a load, reject an invalid model or a budget overflow. Remaining entries
  must remain visible. Test duplicate files, replace-only-selected and exit.
- Log `Scene ... models=... visible=... N=... reserved=...` with `make quest-log`.
  N is selected Gaussian count submitted by visible sessions, not pixel coverage.
  Record FPS/P95/P99 and memory for train-only, train+magic, magic-only and MR.
- The separate budget smoke test covers reservation arithmetic without any XR
  dependencies. Actual rendering, native memory, transparency, and performance
  need device validation. No claim of correct cross-model occlusion or 72 FPS.

VRM co-rendering, global transparency sort, automatic budget redistribution,
scene serialization and further GaussianArt generators are deferred.

For the dev6 UI, see [Quest UI](QUEST-UI.md). The scene list now lives in the
main panel, total cap in Quality / More capacity options, and Replace selected model in Load options.
