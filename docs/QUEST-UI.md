# Quest unified viewer — dev9 UI and load policy

> Historical design notes: current Object presets and load policy are in [v0.2.1 Object quality](V021-OBJECT-QUALITY.md).


> Historical development notes. For current v0.1.6 operation see [Quest guide](../QUEST.md) and [GaussianArt sample](https://github.com/takago/GaussianSplat-DotNet/tree/v0.2.1/samples/GaussianArt/README.md).

Describes the unified viewer (the default since dev8; see [startup](QUEST-STARTUP.md)).
Dev9 simplifies loading and separates the load lifecycle. Existing scene/session ownership, render
backends, shaders, aggregate reservations, XR lifecycle and passthrough host
are retained. The legacy Quest viewer (`make quest-legacy`) and Linux dynamic UI stay available.

## Everyday operation

- The existing Passthrough toggle is the first control in the main window,
  independent of model selection. Minimize panel closes detail windows and
  leaves the passthrough toggle and Expand panel visible. Rendering and
  animation continue. Expand before cancelling a load or exiting.
- The main window lists loaded instances in stable ID order. Select by name
  (the `>` prefix marks the selected instance); Hide/Show affects only the
  adjacent instance. A fresh pinch on a visible Object with Hand grab enabled
  selects and grabs it directly, even with the main panel minimized. Scene
  backgrounds, hidden objects and grab-disabled objects are excluded. A grab
  stays with one object until released; two hands still manipulate that object.
  The model list and open detail panel follow selection on the next frame.
  Overlaps use approximate oriented rest bounds, preferring actual bounds,
  then closest center, then lower instance ID. This is not per-splat picking.
  Panel interactions take priority via StereoKit UI.IsInteracting. Automatic
  selection is suspended during model loading. Manual selection remains available.
- `+ Add / load model` opens a refreshed file picker. Choose Object/Scene,
  check the camera for scenes, then Load selected model (first instance) or
  Add to scene. Scene defaults to Dynamic for PLY/SPLAT, Object to Fixed,
  regardless of count; GLB detects static/animated automatically. The render
  label is informational. Load options contains explicit placement-default,
  Fixed, Dynamic and count-based Auto overrides for PLY/SPLAT, along with
  replacement, Restore Home and camera selection. A manual override is reset
  when a new file or different placement is chosen. Changing the override
  affects the next load only; existing instances are not reloaded. Source files are
  never removed by Remove selected / Confirm remove.
- Pause/Play, Restart, Next clip (when applicable), Bring to hand, Overview
  and Return to camera remain available for the selected model.
- Transform, Quality, Settings, Monitor and the file picker are mutually
  exclusive secondary windows. They default to the left of the user; the
  main window defaults to the right. Recenter panels restores these positions.
  A successful load closes all secondary windows. Existing panels can be
  moved using StereoKit's window handles.
- Transform retains existing movement direction conventions and Home controls.
  Unified translation step can be as small as 1 cm, rotation increment 1
  degree, and Object scale increment .01. The displayed world position is
  informational, not a new coordinate-frame or anchor feature.
- Quality adjusts the selected instance; dynamic-only controls are shown
  only for the dynamic engine. Save settings retains the existing shared
  startup-preset semantics; it does not save the entire scene.
- Settings contains aggregate cap and render resolution. The cap is still
  session-only. Resolution is a global next-start setting; Save startup
  settings saves the new resolution to the startup preset (initial effective
  quality, or the last explicitly saved quality preset) rather than adopting
  an arbitrary selected object's budget. Restart to apply resolution.
  A command-line SCALE override still takes precedence at the next launch.
- Monitor shows total selected visible Gaussians and the existing selected
  renderer diagnostics. The draw count is not pixel coverage. No new claim
  about cross-instance transparency or throughput is made.

## Acceptance on Quest

1. Install without uninstalling and launch the train as in dev5.
2. Toggle Passthrough before loading, during loading, after loading, and
   minimized. Verify the model state and clip are not reset. Expand again.
3. Add a magic circle; confirm the train remains, the picker closes, and both
   rows are in the main panel. Select each in turn; order and visibility must
   remain stable. Grab the magic circle and change its 1 cm movement step.
4. With train selected, pinch an inactive magic circle directly; verify it
   becomes selected without a panel press. Add a second object and alternate
   pinches; test overlap, two-hand scaling, release, hidden/grab-disabled
   objects, and pinching UI. Repeat with the panel minimized and passthrough
   on. Scenes must not become selected by pinching.
5. Open Transform -> Quality -> Monitor -> Settings -> Files; at most one
   secondary panel is visible. Minimize with a secondary panel open.
6. Hide/show either model, cancel and then confirm removal, try replacement
   through Load options, and test a cancelled/failed load. Check other models
   are preserved. Recenter and repeat with passthrough enabled.
7. Save a different resolution while the magic circle is selected, then
   restart without SCALE. Check the initial model budget is not unintentionally
   replaced by the magic circle's reservation. Compare FPS and logs to dev5.

Patch application and static inspection are not C# compilation or XR testing.
Run `make test`, `make dynamic-test`, `make quest-apk`, `make quest-install`.
