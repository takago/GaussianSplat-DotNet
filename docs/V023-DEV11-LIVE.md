# v0.2.3-dev11: production candidate integration

This is a development patch against dev10, not a release. Do not change defaults until the PC and Quest measurements are reviewed.

## Selection

- `DynamicQuality.SceneSelection` defaults to `ScreenArea` (0); candidate `CenterTileCoverageFineWeight2` (1).
- `DynamicQuality.AdaptiveObjectSelection` defaults to false. `LoadObject` uses the existing `LocalCoverageFineAdaptive` policy when true. If the entire valid source fits, selection preserves every ID and correction is skipped. Existing diagnostic `object-experiment.json` still overrides the Object policy; remove it for production A/B tests. GLB behavior is unchanged.
- The live selector uses the existing score, guard, margin, retention and projection kernel. The current-view pool uses the same dev10 tile quota algorithm (32×20, 75%, center peak 2) and the configured heap. The actual future-only reserve is subtracted before tile quota allocation. Empty current selection still holds the previous frame, not a future-only set. Margin candidates are assigned to clamped edge tiles, as in dev10. No merge or Scene scaling.
- Compact `(int,int,double)` candidates use exclusive `ArrayPool` leases per request, grow only as needed and return on cancellation/exception. Pooling reduces recurring candidate-array allocations but does not guarantee RSS returns to baseline; candidate capacity is O(eligible source count), per-tile heaps and chosen bitmap remain request-local. Profile scan includes candidate collection; export includes quota selection. Heap sample counters are not comparable between modes.
- Existing renderer Update/Draw, asynchronous GPU preparation and version discard logic are reused. `Draw(Matrix)` is an additional diagnostic host entry for remapping a synthetic view to the simulator head; normal `Draw()` is unchanged.

## Build and automated evaluation (Linux graphical session)

```bash
make build
python3 tools/check-dev11-evaluate.py
python3 tools/dev11-evaluate.py --object ~/Downloads/test_yosi.spz \
  --room ~/Downloads/test_room.spz --train ~/Downloads/train.splat \
  --profile quick --out test-logs/v023-dev11 --no-build
```

`--plan` validates dataset metadata and prints the planned commands without running graphics. Use a new output directory for reruns. `--skip-static` runs only live Scene timing (no Object tests); `--skip-object-sweep` omits the fixed Object timing sweep. `standard` adds 30k/75k/100k and more static views; `full` adds all selected train anchors and extended static views. `--train-cameras` / `--train-indices` override the bundled reference file and chosen indices. Default quick uses 50k, room origin, first selected train reference for live timing, and three train reference cameras for static images.

The live benchmark drives the real async renderer with a fixed model and synthetic moving selection camera, while remapping the model to the simulator's actual head for drawing. Phases: slow yaw, fast yaw, short translation, reverse/stop, stationary. Each lasts 6 s by default, following 4 s warmup. A=ScreenArea, B=Weight2 without prefetch/retention/margin, C=Weight2 with retention/margin, D=Weight2 with prefetch/retention/margin. Other parameters identical. It is a desktop proxy: reference selection intrinsics are retained, but simulator rendering uses symmetric vertical FOV. Room positions and train offsets are hypotheses; inspect static full reference images before drawing quality conclusions.

`live-summary.csv` contains frame distributions, retention, memory/GC and request-level selection timing from logs; `live-regression.csv` compares A/D. FPS is callback interval, not GPU execution time. Static quality (Object SurfaceArea vs Adaptive with production unguarded mode; Scene Dynamic vs `LiveWeight2`, which invokes production selector without history) and Object sweeps are independent of live timing. `index.html` under each matrix directory links full and candidate images. Temporal pixel quality/actual stereo presentation is not measured; inspect real motion on Quest. No automated final adoption decision.

A lightweight `test-logs/v023-dev11-lite.tar.gz` includes CSV, JSON, logs and text, not images/models. The runner produces the archive even after recorded experiment failures. Check `run-status.json` and return code; timing-target flags alone are not pass/fail for adoption. No automatic resume in this wrapper.

## Manual viewer A/B

```bash
./run.sh --server-viewer --models ~/Downloads --candidate-selection
./run.sh --server-viewer --models ~/Downloads --legacy-selection
```

Use the same saved settings, model placement, camera, budgets and quality preset. Candidate flags are session overrides, not new UI controls. Existing Object experimental override file takes precedence. On Quest:

```bash
bash tools/quest.sh build
bash tools/quest.sh install
bash tools/quest.sh object-experiment-clear
bash tools/quest.sh candidate-start
# For baseline, exit and cold start:
bash tools/quest.sh baseline-start
```

The normal launcher defaults remain unchanged. Logs identify startup selection settings. APK version remains the dev10/v0.2.2 project version until release preparation; do not publish this APK as a formal v0.2.3 release.

## Verification limitations

C# smoke tests are added (Weight2 full-sort parity, live static parity, reserve isolation, cancellation, parallel leases, settings compatibility, Object load and full identity). They require .NET 10. The development environment used to create this patch had no .NET SDK or graphics/Quest devices. Python summary/allowlist tests use synthetic inputs only. Validate C# build and PC capture before Quest use.
