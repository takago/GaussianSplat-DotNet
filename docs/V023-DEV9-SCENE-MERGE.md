# v0.2.3-dev9: experimental source-space merge

Only `--scene-capture` and the desktop evaluation tools use this experimental path. Live Scene, Object, GPU shaders, file formats, signed downloads, and UI are unchanged. No image, training, or external service is required. Keep the original file; the reduced array is in memory only.

## Algorithm

- Bounded greedy disjoint pairing (one pair per record per pass), fixed source ordering, up to six passes (512/256/128 cells per longest bounding-box dimension, alternating half-cell offset), 32 preceding candidates per cell. It is not an exhaustive neighbor search.
- RGB max component difference <= 0.075, alpha difference <= 0.25, longest-axis ratio <= 2.5. Very close duplicates are permitted; other pairs must be thin (short/mid <= 0.65), have aligned short axes (absolute dot >= 0.96), have limited displacement in the normal directions and bounded tangential separation. These are experimental heuristics, not surface segmentation.
- Compute weighted mean and covariance, including between-center covariance, weighted by alpha times the sum of three projected principal-plane areas. Symmetric 3x3 Jacobi eigenvectors recover orthogonal axes. Reject candidates if resulting short axis exceeds 1.35 times the larger original short axis or long axis exceeds 1.8 times the larger original long axis. Bounds apply per merge, not globally across repeated passes.
- Color is a weighted mean; opacity uses approximate alpha-area mass divided by the representative's area, clamped to 1. This is not exact alpha compositing, especially for overlapping opaque splats. The number of saturated merges is logged. The source model and its original normalization and bounds are preserved.
- Requested 75%, 50%, 25% *retained* counts are lower bounds, not guaranteed. The code does not relax safety thresholds to meet a target. If few pairs qualify, a target may miss by a wide margin. No uniform dropping or model-name-dependent behavior is used.

## Evaluation

```
make dev9-evaluation-test
python3 tools/dev9-evaluate.py --room ~/Downloads/test_room.spz --train ~/Downloads/train.splat --out test-logs/scene-v023-dev9
```

432 capture processes (18 cameras, 11 candidates + original Full, two backgrounds). Use `--plan` to validate inputs and `--resume --no-build` for an interrupted run. `--modes Dynamic CenterTileCoverageFineWeight2 Merge75Full Merge75Dynamic Merge75Tile` is a smaller first experiment; use a distinct output directory for a different mode list. Every capture independently recomputes reduction; this is intentionally not an optimized persistent preprocessing pipeline. The standard per-capture timeout is 240 s. The reduction is timed separately from selection, and hash time is excluded. Reduced model hashes must match across all cameras, backgrounds and selection modes at a given target on the same host. The comparison does not require equal count for reduced Full, and does require equal actual count for deltas vs the original bounded selection. Image PSNR can be measured even when background-sensitivity metrics are not verifiable. All comparisons use the *original* Full rendering, with the same camera and projection guard. The common matrix's automatic cross-mode ranking is disabled for these mixed-budget experiments.

Reports: `room/merge-summary.csv`, `train/merge-summary.csv`, detailed `merge-comparison.csv`, common `index.html` and the automatic `scene-v023-dev9-lite.tar.gz`. Keep image files locally. The Python tests verify covariance reconstruction using a translation of the math, and report/diagnostic checks. CoreSmoke checks run with `make build`; actual C# and GPU validation require .NET and a graphical desktop. Do not infer real-time XR performance from static renders. Full rendering of large models may require substantial GPU memory.
