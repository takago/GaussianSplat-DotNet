# v0.2.3-dev12: central-priority Scene experiments

Based on dev11. No changes to Object, shader, projection, source decoding,
async GPU upload, default selection policy, or quality presets. This is an
opt-in experiment, not a default change or a memory optimization release.

## Policy

- Weight2: original dev11 32 x 20 tiles, 75% quota, sqrt(candidate count)
  times smooth center weight with peak parameter 2, then global score fill.
- Weight4 / Weight8: identical except peak parameter 4 / 8.
- CenterFirst50/75/90: first reserve floor(current budget * percent / 100)
  candidates whose projected centers are in the central half of each dimension
  (25% image area, 16 x 10 tiles). Quotas are capped by eligible counts;
  remaining budget is distributed as in Weight2 (75% tile quota of the
  remainder, then global score fill). The center may receive additional IDs.
  No candidate is duplicated, no new projection pass; existing top-K heaps.
- This is a lower bound on *centered candidates* when sufficient eligible
  candidates exist, not on actual pixel coverage. Near-plane clipping,
  opacity, ellipses crossing tiles and occlusion still affect images.
- Live prefetch reserve (up to 10%) is deducted first; center quota is based
  on the remaining current-view budget. Retention and margin are unchanged.
  No gaze tracking or adaptive switching. Old numeric enum values unchanged.

## PC

`make build` runs CoreSmoke (including quota, shortfall, saturation, heap
parity, static/live parity and prefetch tests). Run
`python3 tools/check-dev12-evaluate.py` for synthetic Python checks.

```
python3 tools/dev12-evaluate.py \
  --test-room ~/Downloads/test_room.spz \
  --test-room-cameras ~/Downloads/test_room.cameras.json \
  --real-room ~/Downloads/room.splat \
  --train ~/Downloads/train.splat \
  --out test-logs/v023-dev12 --no-build
```

Use actual filenames, e.g. `real-room.splat` or `model.cameras.json` if
appropriate. The test-room camera is the first supplied 3DGS camera, with
synthetic local yaw 0,-45,+45 degrees, same position and intrinsics. The
existing train cameras use first/middle/last. Use `--real-room-cameras PATH`
if available. Otherwise real-room uses four **hypothetical** origin poses:
inspect Full images before interpreting results, or supply explicit
`--real-room-views yaw,pitch,x,y,z ...`. Origin does not guarantee a valid
view. Reference captures use the existing source-unit near/far .2/200.

The default run uses 50k and radius 2, compares all seven modes including
Dynamic against independent full-render black/white reference pairs.
`--counts 50000 100000` or `--modes LiveWeight2 LiveCenterFirst75` narrow or
expand. `--plan` prints commands without making output directories.
`--live-modes Weight2 CenterFirst75` adds actual asynchronous live timing
on reference cameras. `--skip-static --live-modes ...` runs timing only
(use a new output directory). Real-room live timing is skipped without
camera JSON. Timing does not measure temporal image quality.

`central-comparison.csv` reports matched equal-budget views, central and
peripheral gap, central IoU proxy, central PSNR, select time and deltas vs
Weight2. Existing background-signal verification remains conservative;
no rank is reported for unverified views (which can include opaque scenes).
Raw per-view CSV and reference/candidate images remain on disk. `*-lite.tar.gz`
contains numeric data, logs and camera metadata only, not models or images.

## Quest

```
bash tools/quest.sh build
bash tools/quest.sh install
bash tools/quest.sh scene-start Weight2 50000 2 0.75
bash tools/quest.sh scene-start CenterFirst75 50000 2 0.75
```

Choose the same scene and reference camera in the viewer. Other modes:
ScreenArea, Weight4, Weight8, CenterFirst50, CenterFirst90. The command
sets candidate Object selection consistently; the Scene mode is a
session-only override. Launcher and previous A/B commands are unchanged.
PC viewer supports `--candidate-selection --scene-selection CenterFirst75`.
Verify startup log `scene_selection=...`. Compare center holes, peripheral
black areas, head-turn tracking, FPS/P95/P99 and memory; center quality
alone is not sufficient for acceptance. No default adoption until measured.
