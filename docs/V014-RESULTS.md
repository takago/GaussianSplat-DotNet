# v0.1.4 development evidence and decisions

Developer-supplied logs, 2026-12-25/26 JST. This is not a controlled benchmark. Hardware: Linux PC `artemis` (CPU unspecified), Meta Quest 2 with Oculus runtime 210.184.0 and StereoKit 0.3.11. Train data: 1,026,508 original records. App FPS is not compositor/GPU timing. Reported averages are arithmetic means of the logged interval values, not averages of all individual GPU frames or all selection requests.

## Selection correctness and PC performance

- dev1: 15 comparisons (13 synthetic including tie case, 2 actual train camera 0 at 2σ/3σ), all exact ID parity against NumPy. Real-data C# select 131.45/132.94 ms versus Python 383.81/344.24 ms, single process measurements. dev6: 13 synthetic comparisons passed; rc1 parity must be repeated.
- dev5 repeated selection: 60 comparisons (10 views, two radii, three rounds) exact full-scan/grid parity. Grid slower than full scan in every measurement after the first, so it is not recommended. No claim of acceleration on ARM64. The first full-scan measurement was 156.68 ms; subsequent measurements typically 40–50 ms.
- Previous v0.1.3 relative PSNR: camera 0, 3σ, guarded full-count render as reference, 50k Screen Area 21.29 dB vs Importance 14.67 dB. Not ground truth; not a multi-view or cost-aware comparison.

## Quest 2 observed performance

| Mode | Count | Scale | Windows | Mean FPS | Peak window FPS |
|---|---:|---:|---:|---:|---:|
| dev5 fixed | 50k | 100% | 11 | 32.18 | 46.1 |
| dev5 live | 50k | 100% | 11 | 33.53 | 57.5 |
| dev5 fixed | 25k | 100% | 10 | 37.62 | 48.7 |
| dev6 empty | none drawn | 100% | 4 | 71.63 | 72.0 |
| dev6 frozen sort | 50k | 100% | 7 | 30.71 | 39.6 |
| dev6 combined | 50k | 75% | 7 | 43.86 | 53.5 |
| dev6 scale60 (legacy shader) | 50k | 60% | 5 | 57.92 | 61.3 |
| dev6 live | 50k | 75% | 10 | 46.76 | 61.1 |
| dev7 live75 | 50k | 75% | 8 | 43.54 | 51.3 |
| dev7 live75cost | 50k | 75% | 11 | 53.52 | 64.0 |

All use 2σ. Scale 75% actually reported 2160×1188 versus 2880×1584 at 100%; 60% reported 1728×948. The no-draw test also stopped ongoing sort. Freezing sort did not clearly improve throughput. These observations support a resolution-sensitive render bottleneck, but direct GPU timings are absent. The headset reported no single-pass rendering support in this runtime configuration; no changes to StereoKit are made.

### Asynchronous staging

| Metric (mean of logged values) | dev6 live | dev7 live75 | dev7 live75cost |
|---|---:|---:|---:|
| XR-thread commit ms | 19.107 | 5.67 | 5.511 |
| Mean FPS | 46.76 | 43.54 | 53.52 |

The 70% reduction is in XR-thread commit time, not total pipeline latency. Worker preparation still costs time. Dev7 coordinate alignment log reported zero initial angular and position error; rapid head turns can still produce large selection lag (66.5 degrees in one cost-aware sample).

### Decisions

- Keep existing renderer, async staging, full scan, margin/retention. Use explicit `recommended` preset = `live75cost`, not a global change to the normal viewer or baseline rank.
- Cost-aware score divides Screen Area by `1 + penalty * quadPixels / (0.0005 * width * height)`. This area estimate ignores clipping, occlusion, stereo differences and actual shader work. Developer visually found penalty 1 acceptable; controlled multi-view PSNR/MAE pending. Penalty 0 remains the default offline ranking.
- 60% resolution was only marginally acceptable visually; keep 75% as recommended experiment and 100% as reference.
- Alternative projection, grid and penalty 4 are experimental; no demonstrated gain asserted. No automatic quality adaptation or ARM-specific SIMD claimed.
- No large refactor of tested XR or rendering code at release boundary. Historical development guides are retained.

For reproducibility: see [DEV7 guide](V014-DEV7.md) and [release checklist](V014-RELEASE-CHECK.md). No raw external model or device logs are distributed.
