# v0.2.3-dev7 — experimental Scene size correction

Base: dev6. Static developer-only captures, not live Scene policy. No Object policy,
shader, remote, signature, format, or UI changes. No original photograph needed.

Run:

```sh
make dev7-evaluation-test
python3 tools/dev7-evaluate.py --room ~/Downloads/test_room.spz --train ~/Downloads/train.splat --out test-logs/scene-v023-dev7
```

The default uses 50k, radius 2, reject20, 8 room views and the existing 10 train
reference views. 8 modes including 3 unchanged controls, 324 captures including
Full. `--plan` validates inputs; `--resume --no-build` resumes identical builds.
`make build` runs CoreSmoke (including new SceneScaleSmoke) before building the Viewer.
Numeric-only archive: `test-logs/scene-v023-dev7-lite.tar.gz`.

| Mode | Selection | Correction |
|---|---|---|
| Dynamic | existing | none |
| CenterTileCoverageFineFast | dev6 4x/75% | none |
| CenterTileCoverageFineWeight2 | dev6 2x/75% | none |
| DynamicAdaptive | Dynamic | isotropic, cap 2 |
| TileFineAdaptive | FineFast | isotropic, cap 2 |
| TileWeight2Adaptive | Weight2 | isotropic, cap 2 |
| TileWeight2Tangential | Weight2 | preserve shortest axis if anisotropic, cap 2 |
| TileWeight2Structure | Weight2 | conservative plane/color gate, cap 1.5 |

The experimental correction uses a 64^3 cubic grid in source coordinates and
27-cell neighborhoods. Accumulate original and selected alpha-area scores. Use
sqrt(original / selected), clamped to [1, cap]. This is a local area-deficit
proxy, not visibility, exact overlap, or a fitted surface. All source records
contribute to neighborhood statistics (including offscreen records); therefore
some deficits may be overestimated. If all eligible candidates were selected,
correction is bypassed. Center, rotation, color and opacity unchanged. Tangential
preserves the shortest axis for splats whose longest/shortest ratio exceeds 1.5.
Structure additionally requires at least 8 neighboring centers, summed RGB
variance <= .015, and center covariance along the shortest axis / trace <= .08.
These are heuristic thresholds, not an exact plane detector. The projection
Jacobian bounds dilation conservatively against reject20 with a 1% margin for
the captured view; this is not a guarantee for other viewpoints or all GPU
rounding. Original oversized splats are not repaired. Local statistics are
built per capture; selected-area aggregation depends on the chosen IDs. Live
reuse, caching, temporal stability, GPU fill-rate and Quest memory are untested.

Reports: `scale-comparison.csv` pairs each correction with its own unchanged
selector and requires identical SHA-256 of sorted IDs/count/eligible. Missing
scale stats fail parity. Invalid background views are excluded from image metric
deltas. `SceneScale` logs expanded/guard-limited count, mean/max length factor,
ratio of summed 3D alpha-area scores (not projected pixels), analysis/apply ms.
`model_ms` includes correction; do not evaluate cost using `select_ms` alone.
Compare central/whole-frame gaps, PSNR, false coverage, spread and worst train
views; inspect actual images. Do not adopt on gap reduction alone. No production
change before live performance and regression checks. Source files unchanged.
