# v0.2.3-dev1 — automated PC Object quality matrix

Base: v0.2.2 (archive identifier `14d0142bdac126efaad23945f4b3622750138bd5`). Diagnostic-only patch: no production selection, shader, UI, server, Android, or release-version changes. Do not publish this as a release.

## Setup and first run

Run from a Linux graphical session with working StereoKit desktop rendering, .NET 10 SDK, Python 3 and NumPy. Keep the Viewer window unobstructed and avoid interacting with its simulator. GNU `/usr/bin/time` is optional for peak process RSS. No Quest or ADB needed.

```bash
make object-quality-matrix-test
python3 tools/object-quality-matrix.py ~/Downloads/test_room.spz ~/Downloads/test_yosi.spz \
  --out test-logs/object-v023-quick --profile quick
```

The script builds once, then runs each capture sequentially in a separate Viewer process, including Full black/white reference, 50k Uniform, Importance, ImportanceArea, SurfaceArea, FixedScreenArea and Dynamic (independent per-view selection). Four yaw views in `quick`; `standard` (default) has eight yaw views, two elevated views and two close views (12 total); `extended` adds six views. `--plan` prints the case list settings and count without building/capturing or creating output. Full is never silently reduced; it may exhaust GPU memory for the large room. Errors are recorded; a failed Full skips dependent candidates for that view. Do not replace a failed Full with an arbitrary smaller count.

```bash
# standard quality matrix: 336 individual captures across two models
python3 tools/object-quality-matrix.py ~/Downloads/test_room.spz ~/Downloads/test_yosi.spz \
  --out test-logs/object-v023-standard
# custom targeted test (near views can enter the model)
python3 tools/object-quality-matrix.py ~/Downloads/test_room.spz \
  --out test-logs/object-v023-near --views 0,0,0.6 90,0,0.6 180,0,0.6 \
  --modes SurfaceArea Dynamic --radii 2 2.5 3 --guards none reject20
# follow-up budget sweep with a subset of modes
python3 tools/object-quality-matrix.py ~/Downloads/test_room.spz ~/Downloads/test_yosi.spz \
  --out test-logs/object-v023-budgets --profile quick --counts 30000 50000 75000 100000 \
  --modes SurfaceArea Dynamic
```

Open `index.html` in the output directory. `comparison.csv` is one row per candidate view; `summary.csv` groups matched model/budget/radius/guard, with unweighted mean and worst view. `summary.json` records completion/errors. `manifest.json` records source SHA-256, settings and built DLL/shader/script hashes. Each capture has PPM, log, measured process time/RSS, and completion JSON; PNGs, `holes.png` and `tiles.json` are generated for comparisons. Orange marks central gaps; red peripheral gaps. The center is the central 50% in both screen dimensions. The interior mask erodes the reference opaque mask by 4 pixels. Tiles are 8×8; tiles with at least 16 reference-opaque pixels contribute to spread metrics. Rank uses mean central gap, then mean tile spread, then mean total gap, only for complete, equal-budget groups with background signal. It is a diagnostic ranking, not a release or visual quality decision; inspect silhouettes, color and worst views. A background signal of zero can be legitimate in full-screen opaque views but cannot verify the background change; such groups are unranked. Missing denominators are null, never zero.

Resume using exactly the same command plus `--resume --no-build` after a successful build/manifest; corrupted captures or logs are re-run. Changed model hash/settings/build/script are rejected. A build failure before creation of the manifest requires a new output directory (the failed build log is retained). Do not concurrently run two processes into the same output directory. `--timeout` is per capture, default 240 seconds; it cannot override the existing internal screenshot timeout. Captures can take considerable disk space; the 1280×800 raw PPM is about 3 MB each. `--width 640 --height 400` is a separate lower-resolution run, not directly comparable to the 1280×800 run.

## Interpretation and limitations

- Uses the existing SPZ decoder, full-source normalization, C# selectors, GaussianRenderer, HLSL, and ReferenceCapture. The diagnostic capture adds optional pitch, camera-distance multiplier and image dimensions; old positional CLI is unchanged. FixedScreenArea still uses its original canonical yaw-0 selection. Dynamic selects independently for each view, with no hysteresis/prefetch or live update delay. A count shortfall is recorded rather than ranked as a same-count result.
- Black/white difference is a screenshot-space background-sensitivity proxy, not exact linear alpha. `ref<=0.10`, `candidate>=0.50` define missing opaque-reference pixels. A negative difference on more than 1% of pixels rejects a mismatched pair. Background response, clipping, transfer function and reference artifacts need visual review. Full for each radius/guard is matched to that condition; comparisons across conditions do not prove that a larger radius is closer to an unguarded 3σ reference. Test the original model/independent viewer if Full already has holes.
- `none` reproduces the fixed Object projection guard. `reject20` applies the existing dynamic-style projection cap to all rendered candidates; the Screen Area selector itself retains its original internal cap. Do not call this a live Dynamic test. Near view can be inside the object, and near clipping can be relevant.
- Load, select, model creation, renderer setup, CPU-side data/index submission, sort, wall and peak process RSS are collected. Static screenshots do not measure FPS/P95/P99 or GPU completion time. A live deterministic rotation benchmark and real GPU/Quest performance measurement remain later work; do not infer FPS from the capture time.
- The offline regression tests use synthetic images and a fake renderer subprocess. Real C# build and GPU capture must be run on the target PC. Keep private input models and output logs/images out of Git and public releases.
