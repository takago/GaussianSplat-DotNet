# v0.2.1-dev3 — production Object quality policy

Based on dev2. The Quest 2 test favored SurfaceArea and found 100k / 100% visually good but slower. Normal PLY/SPLAT/SPZ Object loads now use fixed SurfaceArea (all valid records if within effective budget), without retaining the CPU source. Scene stays on Dynamic; GLB stays static/animated with all records required. No shader, SPZ, remote verification, cache, grab, or prediction implementation changes.

## Device and budgets

Android supplies `Build.Model` and `Build.Device`; exact case-insensitive names/codenames (hollywood/eureka/panther) are recognized. Conflicting recognized values or unknown devices use the baseline policy. Linux unified viewer also uses baseline. No user-facing device selector.

| Preset | Quest 2 / fallback | Quest 3 / 3S |
| --- | ---: | ---: |
| Fast | 30,000 | 60,000 |
| Balanced (initial) | 50,000 | 100,000 |
| High | 75,000 | 150,000 |
| Ultra | 100,000 | 200,000 |

Initial total reservation: 100k / 200k, or startup Scene budget if larger. The existing 300k maximum, 4-model limit and dynamic source record limit are unchanged. Quest 3 values are provisional; GPU performance is not proportional to count. Total reservation is not a frame-rate guarantee. Global Scene budget, render scale, radius, and saved JSON are unchanged. This intentionally increases initial aggregate capacity to make Ultra available even from Balanced global quality.

Choose an Object file locally or download a server model. Pick a preset, review the displayed remaining and effective budget, then Add Object. If the cap is smaller than the requested preset, the picker explicitly says so; the effective budget is the minimum. Small models may use fewer records. GLB is not downsampled: it fails if all records cannot fit. Remove another model or raise the existing session cap if necessary. Quality belongs to the loaded session; selecting another Object does not change it. A new selection starts at Balanced. Changing a preset does not reselect an already loaded model; remove and add again. The old Load options panel has been removed; Scene camera and Restore Home controls remain. Existing manual Object algorithm comparisons are still available via `object-experiment.json`.

## Development override and test

Clear any prior experiment before testing the standard policy:

```sh
bash tools/quest.sh object-experiment-clear
make viewer-scene-test
make object-experiment-test
make build
make quest-apk
make quest-install
make quest-start
```

Explicit `dynamic-start MODEL COUNT RADIUS SCALE` preserves COUNT as the initially selected Custom Object budget (not doubled); the four normal presets remain available. Linux `--server-viewer --max N` behaves similarly. JSON algorithm override remains independent of the budget; remove it to use production SurfaceArea.

Check `make quest-log`: `Quest device`, `ViewerDevice`, `ObjectLoad` (profile, preset, requested, effective budget, retained, mode, selection time, upload times), FPS/P95/P99 and aggregate reservations. Validate local PLY/SPZ and remote SPZ, small full-fit Object, all four presets, concurrent Scene+Objects, animated GLB and rejected insufficient-budget GLB, cancel/failure preserving loaded models, grab/rotation and passthrough. Quest 3/3S classification and FPS still require device testing. CPU-only policy smoke tests exercise both device families and fallback, exact overrides and shared reservation. C# build and real GPU/device tests are required before a release.
