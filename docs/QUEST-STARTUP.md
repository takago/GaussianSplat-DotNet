# Quest startup (dev8)

> Historical development notes. For current v0.1.6 operation see [Quest guide](../QUEST.md) and [GaussianArt sample](https://github.com/takago/GaussianSplat-DotNet/tree/v0.2.1/samples/GaussianArt/README.md).

The unified viewer is now the default Android Activity path. On a cold start
from the Quest app icon, it opens the same viewer as `make quest-dynamic`,
with no preselected model. The file picker is initially available. Choose a
PLY, SPLAT or self-contained Gaussian GLB already in the model directory.
The old renderer remains available explicitly; performance and train preview
routes retain their previous options and implementation.

| Launch | Route |
| --- | --- |
| Quest app icon (cold start) | Unified, no requested model |
| `make quest-start` | Unified, no requested model |
| `make quest-dynamic MODEL=train.splat COUNT=50000 RADIUS=2 SCALE=0.7` | Unified, requested model and explicit overrides |
| `make quest-legacy` | Previous Viewer, including its bundled demos |
| `make quest-live` | Existing performance preview |
| `tools/quest.sh preview-start 50000 2 false` | Existing offline train preview |

`make quest-start`, `make quest-legacy` and explicit test launches force-stop
an existing app process first, so stale SingleTask intent extras cannot choose
the wrong viewer. This clears unsaved scene state. The app icon may resume an
already running session normally; exit the old session for a fresh launch.
No XR lifecycle, manifest, package identity or renderer changes are required.
Explicit `dynamic_viewer=true` keeps its old precedence; `false` remains an
opt-out for older callers. `live_preview` and `train_preview` remain explicit
non-default routes.

## Quality precedence

Explicit COUNT/RADIUS/SCALE intent extras override a valid saved
`dynamic-quality.json`, which overrides the Quest-only fresh defaults:
50,000 budget, radius 2, render scale 0.70. The aggregate reservation cap
starts at max(75,000, startup budget), limited by the existing budget policy.
Scene defaults to Dynamic for PLY/SPLAT; Object defaults to Fixed. GLB
automatically detects animation. Passthrough OFF remains the startup default. A corrupt preset is
ignored as before. The saved preset is not migrated or overwritten on launch;
use Settings / Save startup settings to keep the desired render scale.
Desktop defaults are unchanged. The scene list itself is not persisted.

## Device check

Build/install over the existing APK (do not uninstall). Stop the previous
session with `make quest-stop`, then open the app icon with the headset alone.
Check for the new main panel and Passthrough at the top; select existing models
and verify direct object picking. `make quest-log` shows `Unified Quest viewer`
and `Startup quality` for this path. Test `make quest-start`, explicit dynamic
launch, `make quest-legacy`, and `make quest-live` separately. The bundled
legacy demos remain in the old viewer; push any desired demo GLB into the
unified model directory using `make quest-push MODEL=...`.

`python3 tools/check-quest-default-launch.py` tests adb arguments with a mock;
it does not execute C# or OpenXR. Run `make dynamic-test` and the device checks.
