# v0.2.3-dev2 — experimental spatial Object selection

Base: v0.2.2 plus the v0.2.3-dev1 Object quality matrix patch. No release/version change. Normal Object stays Fixed SurfaceArea; Scene, HLSL, GLB/animation, server and quality presets are untouched. This patch only adds opt-in fixed selections to the existing Object experiment/capture path. The full valid source is used for normalization and discarded after fixed model construction. No source attributes are modified.

## Motivation

The supplied desktop dev1 matrix at 50k and 2 sigma shows approximately 48% central gap proxy for room (SurfaceArea), while yosi is much better. Changing the radius (truncation, not covariance) from 2 to 3 had little effect on room. The next experiment tests whether better spatial distribution helps without increasing count.

## Algorithms

Use cubic center cells based on the longest extent of all valid source centers. Sort candidates by cell, descending existing SurfaceArea score and ascending source ID. The score remains alpha times the sum of three principal-plane projected areas. Three experimental modes:

- `SpatialSurfaceArea`: 64 cells per longest edge. Reserve ceil(K/2) for spatial coverage; first choose the top representative of each occupied cell (or the best representatives if the reserve is smaller than the occupied-cell count). Spend remaining reserve on local scores S/rank, then fill the remaining budget by global SurfaceArea among unselected IDs.
- `LocalCoverage`: 64 cells per longest edge. Choose top K by S/rank, where rank is the one-based SurfaceArea rank within the cell. This models diminishing returns from locally dense selections, not actual overlap.
- `LocalCoverageFine`: same as LocalCoverage with 128 cells per longest edge.

The grid is axis aligned, so the selected set can depend on source coordinate orientation and outliers; it is independent of the viewer's changing pose. It is not a screen-space coverage optimizer, a visibility estimator, a merge, or a covariance correction. It does not guarantee that selected centers cover the visible surface. Full bypass, deterministic ties, sorted unique IDs, cancellation checks and existing heap variants are retained. The compact candidate array costs about 16 bytes per source record (about 25 MiB for room), plus temporary heaps and a bool array for SpatialSurfaceArea. The sort is O(N log N); it is not interruptible while Array.Sort is executing, with cancellation checked immediately before/after. No per-frame selection work is introduced by these fixed modes. Load time and peak RSS may increase; measure them rather than assume improvement.

## Automatic desktop experiment

```sh
make object-quality-matrix-test object-experiment-settings-test
python3 tools/object-quality-matrix.py \
  "$HOME/Downloads/test_room.spz" "$HOME/Downloads/test_yosi.spz" \
  --out test-logs/object-v023-dev2 \
  --profile quick --counts 50000 \
  --modes SurfaceArea SpatialSurfaceArea LocalCoverage LocalCoverageFine \
  --radii 2.0
```

80 capture processes, 32 candidate pairs and 8 full pairs. Build is included and runs CoreSmoke (new tests for exact counts, representative/rank behavior, independent LINQ oracle, heap parity, cancellation, degenerate/tied scores, fixed load and unchanged defaults). Use a fresh output directory; dev1 results cannot be resumed with a new binary. A second run with `--profile standard` and a different output path uses 12 views per model, including oblique and near views. Use `--resume --no-build` only for the same unchanged run. Compare mean and worst-view central gaps, interior gaps, spread, PSNR, silhouette proxy, selection time and peak RSS; examine overlay images for tradeoffs. Static captures do not measure FPS or live rotation. Do not use an experiment as the production default without real GPU evidence. Test on Linux before any Quest APK/device work.

## Preliminary independent SPZ calculation (not renderer output)

A NumPy reproduction using decoded center/alpha/log-scale values, ideal orthogonal axes and stable IDs, 50k, reports the fraction of occupied 64-grid center cells still occupied by selected IDs and the retained sum of SurfaceArea scores. No quaternion floating-point parity or pixel coverage is implied. The input SPZ files are not bundled.

| Mode | room cells | room score | yosi cells | yosi score |
|---|---:|---:|---:|---:|
| SurfaceArea | 29.94% | 23.53% | 85.95% | 54.23% |
| SpatialSurfaceArea | 100.00% | 21.83% | 100.00% | 53.96% |
| LocalCoverage | 97.57% | 17.98% | 98.76% | 52.62% |
| LocalCoverageFine | 73.79% | 19.05% | 95.84% | 52.44% |

These are center occupancy proxies, not hole rates. More occupied cells could have worse screen coverage if selected splats are small or hidden. Prefer the measured GPU quality, not these scores. Full 64-grid occupancy is 8,180 cells for room and 8,358 for yosi.

## Stop gates

The Python matrix mock and mock adb tests were run during patch preparation. .NET SDK and real GPU were not available in that environment, so the C# tests/build and image evaluation must be run on the user's PC. If the existing fixed methods are still best, retain SurfaceArea. Only after observing the comparison, consider true multi-view screen-space residual-alpha coverage, anisotropic scale compensation or merging. No new runtime dependencies.
