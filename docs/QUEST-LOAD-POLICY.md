# Unified Quest load policy (dev9)

> Historical design notes: current Object presets and load policy are in [v0.2.1 Object quality](V021-OBJECT-QUALITY.md).


> Historical development notes. For current v0.1.6 operation see [Quest guide](../QUEST.md) and [GaussianArt sample](https://github.com/takago/GaussianSplat-DotNet/tree/v0.2.1/samples/GaussianArt/README.md).

Choose a model file, then Scene (background) or Object (grabbable). The
normal picker no longer cycles through rendering modes. PLY/SPLAT Scene is
Dynamic even if it fits within the current budget; Object uses Fixed source
IDs even if it must be reduced to fit. GLB uses existing automatic Fixed or
Animated clip detection in either placement. Scene/Object does not change
GLB animation or implement GLB view-dependent selection.

Load options exposes one-load rendering overrides for PLY/SPLAT (placement
default, Fixed, Dynamic, count-based Auto). A different file or placement
clears the override. To change a loaded instance's backend, select it and
use Replace selected model in Load options; this reloads the instance and
does not preserve unsaved transform or playback state. Save Home first if
necessary. Other scene entries remain loaded. The existing camera and Home
options remain available. The initial placement suggestion still follows
the presence of a usable camera candidate; users can choose either button.

## Refactoring

- `ViewerRenderPolicy.ForPlacement` centralizes CPU-only mode selection.
- `DynamicViewer.Loading.cs` owns picker state, file selection, CPU worker
  preparation and frame-thread load completion. An immutable `LoadRequest`
  captures path, mode, placement, add/replace, Home, quality and camera data.
- Scene session ownership, renderer allocation limits, direct grabbing,
  passthrough, XR startup and GPU shader/selection algorithms are unchanged.
- The reset resolution for unified Quest is now 0.70, consistent with dev8.
  Existing saved presets remain untouched until explicitly saved.
- Desktop dynamic-only policy is unchanged.

## Verification

Run `make viewer-scene-test`, `make test`, `make dynamic-test` and
`make gaussianart-test`, then build/install the Quest APK. `release-check`
now also depends on the scene smoke tests. Check the following on Quest:

1. Open via the app icon. Load train.splat as Scene: Dynamic; add a magic
   circle as Object: Animated. Confirm the train remains in the scene.
2. Load a small PLY/SPLAT as Scene (Dynamic), then as Object (Fixed).
3. Verify a manual override in Load options and that switching placement
   resets it. GLB does not offer a manual override.
4. Cancel a load and try an invalid file; verify the existing scene stays.
5. Test direct pinch selection, hide/show/remove, minimize and passthrough.

Patch application does not substitute for compilation or headset tests.
