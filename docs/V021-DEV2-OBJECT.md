# v0.2.1-dev2 — fixed Object area selection

Build on dev1; see [dev1 experiment guide](V021-DEV1-OBJECT.md) for capture, logging, guards and memory measurement. User device feedback: Importance filled holes better than Uniform; 100k gave about 30 FPS. Compare at 50k, not by increasing budget. This is an opt-in experiment; no default policy, UI, Scene, GLB, SPZ, renderer, server or Dynamic/Directional changes. Removing the JSON restores the existing default (Uniform for Fixed).

For a Gaussian with axes a,b,c (vectors, columns of R diag(sigma)), scores are:

- `Importance`: alpha * abs(det(A)), unchanged.
- `ImportanceArea`: alpha * abs(det(A))^(2/3).
- `SurfaceArea`: alpha * (|a × b| + |b × c| + |c × a|). For orthogonal axes this is alpha*(sigma_x*sigma_y + sigma_y*sigma_z + sigma_z*sigma_x). Not exact ellipsoid surface area or a visibility measure. It does not penalize a thin third axis as strongly as volume does.

Scores use double intermediates, original axes and existing bounded top-K heap. Earlier source ID breaks exact ties; output sorted in source order. Rotation and uniform scaling do not change the ideal ranking (apart from floating point roundoff). All modes bypass selection if valid count fits budget, normalize from the full source, and retain only the selected model after load. Other rankings, including legacy loader Importance, remain unchanged. Same 50k does not guarantee same FPS: projected area and overlap change fill cost. New scores are only evaluated on load, not each frame.

## Quest A/B/C

```bash
make object-experiment-test
make build
make quest-apk
make quest-install
bash tools/quest.sh object-experiment Importance false
bash tools/quest.sh dynamic-start first_3d.ply 50000 2 0.70
```

Load only the target Object, confirm effective budget/retained=50000 and radius=2 in ObjectExperiment log. Use identical model (same cached SPZ or same PLY), scale, pose, guard, render resolution, and background. If the model is already loaded, remove and load again. With another terminal `make quest-log | tee gsplat-v021-dev2.log`, record settled FPS/P95/P99 and rotate/scale by hand. Change the mode without restarting:

```bash
bash tools/quest.sh object-experiment ImportanceArea false
# Remove/reload the same Object.
bash tools/quest.sh object-experiment SurfaceArea false
# Remove/reload the same Object.
bash tools/quest.sh object-experiment-clear
```

First compare visible holes, face/details, side/back and speed, then repeat a preferred mode with Scene+Object if useful. Prefer Importance if alternatives offer no clear gain. Do not change radius or resolution in this initial comparison. On PC, dev1 `--object-capture` also accepts both new modes. Compare against matching Full images at yaw 0/90/180, same background/radius/guard. The full-model or GPU reference must still be measured on a real system; score retention alone is not image quality. No Hybrid or new Dynamic features until evidence warrants it.

## Tests

`make object-experiment-test` checks mock ADB settings and runs CoreSmoke including volume/area synthetic examples, source-ID tie order, full budget bypass, cancellation, rotated axes, independent full-sort oracle, both heaps, JSON and fixed-load integration. `make build`, `make quest-apk`, and actual device tests are required. The v0.2.0 publish script remains unchanged; do not use it for dev2.

## Offline observation (external first_3d.ply, not bundled)

NumPy approximation using the source PLY's log scales, sigmoid opacity and loader opacity cutoff (1/255); ideal orthogonal axes rather than C# float quaternion transformations. 935,385 eligible of 1,048,576 records; budget 50,000:

| Method | Volume-score retained | Surface-score retained | Median largest sigma | ID overlap with Importance |
|---|---:|---:|---:|---:|
| Importance | 79.34% | 45.73% | 0.007433 | 100% |
| ImportanceArea | 78.95% | 45.87% | 0.006935 | 90.83% |
| SurfaceArea | 78.99% | 46.06% | 0.007253 | 91.92% |

SurfaceArea exchanges about 4,040 of 50,000 IDs compared with Importance. The score changes are modest; visible improvement is not guaranteed. No render, SPZ, or FPS measurements are implied by these statistics.
