# v0.2.3-dev5 — static Scene coverage experiments

Base: dev4. This patch is an experiment, not a release. No changes to Object defaults, live Scene selection, prefetch, renderer, shaders, network/security, XR or quality presets. Scene-only modes are separate from ObjectSelectionMode and cannot be set via object-experiment.json. No new dependency. Build runs CoreSmoke (including new scene tests).

## First experiment

```bash
python3 tools/object-quality-matrix.py ~/Downloads/test_room.spz \
  --kind scene --out test-logs/scene-v023-dev5 \
  --profile quick --counts 50000 --radii 2.0 --guards reject20 \
  --modes Dynamic CostZero CostHigh CenterWeighted TileCoverage CenterTileCoverage CenterTileCoverageFine
```

128 independent GPU capture processes: 8 views, 7 candidates and Full, black/white. Full includes all valid records with the same renderer/guard. Reuses the dev4 cameras (decoded source coordinates, fit size 8, 60° vertical FOV, near .05 world units). Origin/offset are hypotheses, not recovered camera poses. Use `--plan` to preview, `--resume --no-build` after interruption. Do not mix results across code versions. The default build includes C# tests; `--no-build` is only for an already-built dev5. Do not send private model data to a remote service.

| Mode | Algorithm |
|---|---|
| Dynamic | Exact existing static selection, CostPenalty=1 |
| CostZero | Existing selector, CostPenalty=0 |
| CostHigh | Existing selector, CostPenalty=4 |
| CenterWeighted | Existing eligible scores multiplied by a smooth center weight, max 4 |
| TileCoverage | 16×10 projected-center tiles, 75% quota pool weighted by sqrt(candidate count), 25% global fill |
| CenterTileCoverage | Same, tile weights multiplied by center weight |
| CenterTileCoverageFine | Same, 32×20 tiles |

The experimental ranking uses the existing projection/clip/opacity/oversize tests, Jacobian and fixed heap. A projected center outside the image with an overlapping footprint is assigned to the nearest edge tile. Tiles are **not** occlusion-aware, exact ellipse overlap or reference alpha measurements. Quota pool visits the highest existing scores per tile, allocates using weight/(assigned+1) with deterministic ties, then fills with global scores among unselected records. No change to Gaussian attributes. Saturation retains every eligible record. The sort can add O(E log E) work and an O(E) temporary array for E eligible records, unlike baseline top-K. Not yet suitable for live/Quest until measured. Center weighting is a camera-axis heuristic, not eye tracking. Tile quotas and weights are initial test choices, not production tuning.

## Evaluate

Open `index.html`, inspect Full positions, holes, all/center/tile spread, color and false coverage. `comparison.csv` is per-view; `summary.csv` retains ordinary aggregates. `matched-scene-comparison.csv` includes common-view metrics and delta vs Dynamic: only groups with every planned mode/view present; excludes views without verified background signal, out-of-bounds cameras, missing metrics or unequal actual counts. Exact-budget and equal-count shortfalls are separate subsets. Fully opaque views can legitimately have zero background signal; they are flagged conservatively, not asserted to be invalid renderings. Subset rankings are not all-view rankings. Review excluded views in images and CSV. Compare select_ms and peak RSS; this does not measure live FPS, GPU completion, or temporal stability. No claims for 50k vs 100k until verified.

If promising, repeat with 30k/75k/100k, additional views (`--profile standard` or `--views yaw,pitch,x,y,z ...`) and train with its actual camera positions. Then evaluate per-frame live selection, margins, directional prefetch, retention, stereo, memory and GPU cost before any default change. More direct alpha/overlap optimization or adaptive scale is deferred until simple quota results justify it. Object Adaptive remains an experimental candidate, not a new default.

```bash
make object-quality-matrix-test
make test
```

The first command uses a fake process/PPM and verifies report wiring, not real GPU output. The second requires .NET and tests deterministic IDs, count saturation, baseline parity, cost controls, cancellation and tile spread. No SDK or GPU verification is implied by the patch itself.

## Required train regression alongside room (revised dev5)

```bash
python3 tools/dev5-evaluate.py \
  --room ~/Downloads/test_room.spz \
  --train ~/Downloads/train.splat \
  --out test-logs/scene-v023-dev5
```

Use the **original** full train.splat (not a previously selected 50k subset), and a camera file matching its source coordinate system. By default the runner uses all ten bundled `samples/ViewCheck/train.cameras.json` views and 1280x712 for train (approximately its native aspect ratio); room retains the eight dev4 interior views and 1280x800. Override `--train-cameras` with the matching original 3DGS JSON if needed, or use `--train-indices 0 3 6 9` for a shorter trial. Do not reuse the bundled poses for unrelated geometry or a transformed model. The reference path uses supplied camera positions, rotation and focal lengths, rescales intrinsics to output dimensions, and uses .2/200 source-unit clip distances for both selection and capture (scaled with model normalization for rendering). A camera outside the center bounds is not disqualified in this path. The room hypothesis-camera path remains unchanged.

Default: 128 room + 160 train black/white capture processes at 50k, 2 sigma, reject20. Both phases use all seven modes and independent Full references. Build once, then run each matrix, even if one returns a capture error; `run-status.json` records return codes. The manifest includes the camera JSON hash and indices. `--plan` validates the inputs and prints the capture plans without rendering, `--resume --no-build` resumes matching manifests. `--counts 30000 50000 75000 100000` is optional for later trials. The two models have separate reports: `room/index.html`, `train/index.html`, and `train/regression-vs-dynamic.csv` gives matched per-view signed differences against current Dynamic (positive gap delta = worse; negative PSNR delta = worse). Missing baseline/unequal counts/unverified background are explicit and not scored. Do not use the mean to hide a poor individual train view. Inspect both image sets, worst views, select_ms, RSS and count shortfalls before choosing candidates. No automatic acceptance threshold or live performance claim is made; static train views do not replace dynamic/Quest regression with prediction, stereo and user motion. No production path is changed.
