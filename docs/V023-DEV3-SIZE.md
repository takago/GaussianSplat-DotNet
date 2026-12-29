# v0.2.3-dev3 — fixed Object scale experiments

Apply after dev2. Production Object remains SurfaceArea; Scene, GLB, shader, server and UI are unchanged. These modes are experimental, not release defaults.

| Mode | Selection and correction |
| --- | --- |
| SurfaceArea | Production baseline |
| LocalCoverageFine | dev2 baseline, 128 grid |
| LocalCoverageUltraFine | 256 grid, same rank penalty, compact sorted candidate array |
| LocalCoverageFineScale125 / 150 / 200 | Exactly Fine IDs; all three principal axes multiplied by 1.25 / 1.5 / 2 |
| LocalCoverageFineAdaptive | Fine IDs; 64-grid 3x3x3 neighborhood, sqrt(total alpha-area / retained alpha-area), clamped to [1,2] |
| LocalCoverageFineTangential | Same local factor; shortest axis preserved for anisotropic splats (max/min sigma > 1.5), otherwise isotropic |

Scale is covariance-axis dilation (sigma multiplier, covariance multiplier squared), not radius truncation. Center/color/opacity/normalization unchanged; full-count model untouched. Area is a proxy, not true coverage; shortest axis is not a measured normal. Adaptive arrays are bounded to 4 MiB plus the selected model; correction time included in `model_ms`. More overlap can increase fill cost and blur, so look at IoU, PSNR, false coverage as well as hole rank. False coverage is a proxy fraction of reference-background pixels (sensitivity >= .9) which become candidate sensitivity < .5. No opacity compensation, no new shader or renderer dependency.

## Linux desktop automated comparison

```
make object-quality-matrix-test object-experiment-settings-test
make test
python3 tools/object-quality-matrix.py ~/Downloads/test_room.spz ~/Downloads/test_yosi.spz \
  --out test-logs/object-v023-dev3 --profile quick --counts 50000 \
  --modes SurfaceArea LocalCoverageFine LocalCoverageUltraFine \
  LocalCoverageFineScale125 LocalCoverageFineScale150 LocalCoverageFineScale200 \
  LocalCoverageFineAdaptive LocalCoverageFineTangential --radii 2.0 --performance
```

144 capture processes (2 models × 4 views × 9 modes including Full × 2 backgrounds). On successful quality completion, run 16 fixed-object sweeps, each 11 views × (2s warmup + 4s measure), including standard and near yaw orbits. Keep desktop window focused, do not move simulator camera, same display refresh and GPU conditions. Sweep uses asynchronous sorting and production renderer Draw, not synchronous screenshot path; callback intervals include rendering/present and CPU work, vsync may limit FPS; not direct GPU timing or Quest prediction. Quality `index.html` and `summary.csv`, performance `performance/summary.csv` and per-view/frame CSV. `--resume --no-build` resumes the same quality command; successful sweeps with matching settings/build/files are reused. If sweeps interrupted after quality, rerun separately:

```
python3 tools/object-performance-matrix.py test-logs/object-v023-dev3
```

To narrow down to a few modes and near views, use a separate output dir, `--views 0,0,1 90,0,1 180,0,1 270,0,1 0,0,0.6 90,0,0.6`, and `--modes` with the chosen modes and baseline. Near viewpoints may cross geometry; interpret Full reference accordingly. Use a common reference/guard/radius and same counts. No automatic production adoption based on a single ranking. C# build and actual GPU tests required.
