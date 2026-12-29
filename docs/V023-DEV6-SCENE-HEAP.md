# v0.2.3-dev6 — exact tile heap experiment

Base: dev5 **revised** (with train cameras). Static developer-only experiment. Production
Scene/Dynamic Screen Area, prediction, GPU transfer, Object settings and shader unchanged.
No original panorama, retraining, external AI, new dependencies or model-name heuristics.

## Algorithm

The dev5 sorted `CenterTileCoverageFine` remains as the oracle. The quota schedule depends
only on candidate counts, square-root density weighting and tile-center weights, never on
candidate score. `CenterTileCoverageFineFast` computes those same quotas before ranking.
One projection traversal collects candidates and counts; a bounded `SelectionTopK` heap per
tile selects exactly its quota. Mark those IDs in a source-sized boolean array, then scan
cached candidates once more to fill the global top-K from unselected candidates. IDs are
sorted once at the end. Tie-breaking is by ascending source ID in all heaps and by tile ID
in the quota queue. No repeat covariance projection; no full candidate sort in Fast.
This still caches all eligible candidates and repeats a cheap center projection after scoring;
it does not guarantee lower peak memory or runtime. Both must be measured.

| Mode | Tile grid | Reserved budget | Max center weight |
|---|---|---:|---:|
| Dynamic | none | 0% | 1 |
| CenterWeighted2 | none | 0% | 2 |
| CenterWeighted3 | none | 0% | 3 |
| CenterWeighted | none | 0% | 4 |
| CenterTileCoverageFine | 32x20 (full sort) | 75% | 4 |
| CenterTileCoverageFineFast | 32x20 (bounded heaps) | 75% | 4 |
| CenterTileCoverageFine25 | 32x20 (bounded heaps) | 25% | 4 |
| CenterTileCoverageFine50 | 32x20 (bounded heaps) | 50% | 4 |
| CenterTileCoverageFineWeight2 | 32x20 (bounded heaps) | 75% | 2 |

CoreSmoke compares dev5 vs Fast exactly across random/tied/saturated cases, both heaps,
empty views and tiny budgets. Actual Scene captures log SHA-256 of sorted source IDs
(little endian int32 on supported hosts); black/white captures must agree when hashes are
present. The paired report compares eligible count, retained count and hashes, even for
views with invalid background metrics. Missing/mismatched hashes are not treated as parity.

## Run on Linux GPU desktop

```sh
make dev6-evaluation-test
python3 tools/dev6-evaluate.py --room ~/Downloads/test_room.spz \
  --train ~/Downloads/train.splat --out test-logs/scene-v023-dev6
```

Use the same original train model and camera JSON as dev5. Default 50k, radius 2, 8 room
and 10 train views, 360 captures including references. `--counts` and `--modes` allow
smaller follow-ups. For exact parity alone select `--modes Dynamic CenterTileCoverageFine
CenterTileCoverageFineFast`. Use `--plan` to check inputs, `--resume --no-build` to resume.
The driver builds once and runs CoreSmoke. `--no-build` only for the identical built code.

Output: room/train HTML, comparison/summary/matched/regression CSV, tile-parity.csv/json.
Timing ratio uses mean of black/white capture selection times per view, then median of
paired ratios. Fresh processes include cold JIT; not a warmed live benchmark or GPU FPS.
The driver saves `scene-v023-dev6-lite.tar.gz` adjacent to the output directory; only CSV,
JSON, LOG, TXT. Original images stay on disk. A failed parity check or capture produces a
nonzero exit status; partial output is preserved. `make dev6-evaluation-test` tests the
report/archive without .NET. Real .NET/PC GPU and Quest results must be obtained separately.

## Adoption gates

First verify exact parity. Then compare speed and memory against dev5 and Dynamic.
Compare center AND whole-screen gaps, PSNR, worst views and train regression, not just
room average. Do not promote a variant that loses quality/performance significantly on
train. No live integration or adaptive fallback in this experiment; next evaluate a
coverage estimator, continuous camera motion and compatibility with prediction/retention.
Scene covariance scaling/planar merge are separate future experiments; keep them out of
this comparison. Object defaults remain unchanged pending broader/Quest evaluation.
