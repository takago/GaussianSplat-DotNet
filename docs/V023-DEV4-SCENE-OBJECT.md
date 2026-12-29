# v0.2.3-dev4: separate Object and Scene quality evaluation

Development diagnostics only, on top of dev3. No change to the production Object
policy (SurfaceArea), Scene Dynamic Screen Area, shaders, device budgets, server,
GLB or XR UI. `test_yosi.spz` is an Object. `test_room.spz` is a Scene; earlier
outside-orbit results are diagnostic only and not evidence about in-room use.

## One-command PC experiment

From a Linux graphical session, with .NET 10, the existing Viewer build
requirements and Python NumPy:

```sh
python3 tools/dev4-evaluate.py \
  --object "$HOME/Downloads/test_yosi.spz" \
  --scene "$HOME/Downloads/test_room.spz" \
  --out test-logs/object-scene-v023-dev4
```

The default quick profile uses 30k/50k/75k/100k, radius 2, 1280x800 and matched
black/white Full references. It builds once (including CoreSmoke). Object: four
horizontal views; SurfaceArea, LocalCoverageFine, LocalCoverageFineAdaptive,
LocalCoverageFineTangential (136 capture processes, 16 existing 11-view
performance sweeps). Scene: eight camera views, two positions x four directions,
Dynamic only (80 capture processes); guard reject20. The second phase reuses the
build. `--no-performance` skips Object sweeps, not image comparisons. Use `--plan`
for the full settings without running or creating outputs, or `--profile standard`
for more viewpoints. `--resume` resumes with the same input/arguments and the
existing build; it does not rebuild. If the first build failed before a manifest
was written, use a fresh output directory. A phase failure stops the wrapper.

Object reports: `object/index.html`, `object/summary.csv`,
`object/budget-comparison.csv`, `object/performance/summary.csv`. Budget deltas
compare against the measured 100k SurfaceArea reference at the same settings,
not a prediction. Positive hole/false-coverage deltas are worse; positive IoU or
PSNR deltas are better. Equal-budget ranks use the whole-object hole rate,
IoU, and false coverage (not centrality); inspect actual images, worst views,
PSNR and performance before choosing a production policy. Full reference is
not the 100k baseline. If the model has fewer than 100k valid records, the
baseline keeps all of them; actual retained counts are in comparison.csv.

Scene reports: `scene/index.html`, `scene/summary.csv`, `scene/comparison.csv`.
Uses **independent per-view selection**, not the live asynchronous renderer,
head-motion prediction, temporal retention, or actual Quest eye projections.
The selected set is captured using the existing fixed screenshot renderer.
The same radius, guard, normalization and camera are used for Full and candidate.
A matching guard can mask holes already present in Full; inspect it and compare
with `--guards none` in a separate run if necessary (Dynamic selection itself
still has the existing 20% sigma cap). No performance claim for live Scene is made.

## Scene camera convention

Scene camera positions are **decoded source coordinates** (SPZ loader converts
RUB to RDF), before Viewer normalization. `--scene-size 8` gives an 8 m maximum
center extent, matching default .8 fit multiplied by the usual 10x placement
scale, not calibrated real-world scale. Scene near/far are .05/200 in normalized
world units; vertical FOV 60 degrees. Yaw zero looks toward -Z in decoded model
coordinates, pitch uses the existing rotation about the camera right axis.

Default origin and +0.5 source-unit X displacement are **candidate viewpoints**,
not recovered camera poses. AABB membership is logged (`inside_bounds`), not a
proof of free space. Inspect Full images before interpreting gaps. If the scene
origin is unsuitable, override positions with `--scene-views`:

```sh
python3 tools/dev4-evaluate.py --object "$HOME/Downloads/test_yosi.spz" \
  --scene "$HOME/Downloads/test_room.spz" --out test-logs/dev4-other-views \
  --scene-views 0,0,0,0,0 90,0,0,0,0 180,0,0,0,0 270,0,0,0,0
```

For Scene only, or another model (e.g. train), use the matrix directly and set
suitable source coordinates for that model. A camera inside an opaque scene
may have no transparent background pixels; such cases are flagged as unverified
for the black/white proxy and excluded from automated ranking, not declared bad.
No reference-image signal or an invalid camera should not be treated as success.

```sh
python3 tools/object-quality-matrix.py "$HOME/Downloads/test_room.spz" \
  --kind scene --profile quick --counts 30000 50000 75000 100000 \
  --modes Dynamic --out test-logs/room-scene-dev4
```

## Validation and decision gates

`make object-quality-matrix-test` checks synthetic masks, Object ranking,
100k baseline deltas, a fake Scene capture, cache reuse and input validation.
`make build` and GPU captures are required on a real Linux machine. Object
quality and performance are assessed separately; vsync-limited FPS cannot
prove equal GPU cost. Scene's live prediction and traversal performance are a
future stage after establishing useful interior views. No new production
algorithms or default preset changes are warranted until these results and
Quest validation are available. Additional Object models are needed before
claiming generalization. User-supplied models are not included in the patch.
