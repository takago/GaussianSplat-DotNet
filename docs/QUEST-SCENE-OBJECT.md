# Quest unified viewer: Scene and Object (dev11)

> Historical design notes: current Object presets and load policy are in [v0.2.1 Object quality](V021-OBJECT-QUALITY.md).


The main panel separates Select Scene (one background, replaced only after a
successful load) and Add Object (additional independently grabbable instances).
Passthrough stays at the top, including minimized mode. The current background
and object list are separate. Select a loaded entry for Transform. Quality is global and applies after restart.
No Scene removes only the background, without deleting its source file.
Objects retain their render sessions, poses, visibility and animation state
when the background changes. A failed/cancelled preparation leaves the old
background in place. The previous background and new renderer may coexist
briefly during replacement; this can require extra transient memory.

## Background camera controls (dev12)

When a Scene is loaded, its capture-camera index and name appear immediately
below the background row in the main panel. Previous/Next wrap around the
camera list. First view returns to the first capture; Return to camera
re-aligns the current capture after manual adjustments. These controls work
without selecting the Scene, including while an Object is selected. Only
background placement is changed; Object world transforms and animation state
are retained. Camera jumps exit the background overview and use the existing
level alignment and selection refresh. A single capture shows only Return
to camera; without camera metadata, No capture cameras is shown. Transform
still provides precise scene positioning and scaling. The non-unified UI
retains its existing camera controls.

## Model files

New uploads can explicitly specify the category:

```sh
make quest-push-scene MODEL=train.splat
make quest-push-scene MODEL=train.cameras.json
make quest-push-object MODEL=magic-circle.glb
```

The model root contains `scenes/` and `objects/`. Camera sidecars must be in the
same folder as their scene. Supported model extensions in either folder are
PLY, SPLAT and GLB; sidecars are never shown as loadable models. Select Scene
lists only `models/scenes/`; Add Object lists only `models/objects/`. Flat
files and previous online samples are no longer shown in the unified picker,
including any alternate or legacy list. They are not moved or deleted. To
show a model in the picker, upload it to the appropriate category as above.
For compatibility with older explicit launch commands and benchmark scripts,
`make quest-push MODEL=...` still writes to the root and `make quest-dynamic
MODEL=...` searches the flat root first, then the two new folders. If both
categorized folders contain the same name and no flat copy exists, use the
in-headset picker to avoid ambiguity. The legacy viewer is unchanged.

Scene defaults to Dynamic for PLY/SPLAT; Object defaults to Fixed. GLB clips
are auto-detected. Load options retains explicit render overrides for PLY/SPLAT.
The total reservation and four-instance limit still apply; when replacing a
background, only that background's reservation is released. New models use the
shared startup quality preset, constrained by available budget. An oversized
GLB is rejected rather than partially loaded in the unified viewer. Existing
Linux dynamic and legacy Quest paths remain available.

## Verification

Run `make viewer-scene-test`, `make dynamic-test`, `make quest-apk`, and
`make quest-install`. With two objects present, replace the background while
an object is selected; verify only the background changes. Try a failed or
cancelled replacement, remove the background with No Scene, and grab the
objects with passthrough enabled. Verify categorized uploads appear only in their respective menus and flat
files/old online samples do not appear in either menu. Test full model count and insufficient budget. The patch tests do not
replace actual Android rendering and resource-lifetime verification.
