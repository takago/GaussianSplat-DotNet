# v0.1.9 SPZ — developer evidence and limitations

Base: published v0.1.8 `b9cb2051c3160c97a0213070d581257a9700739c`. Decoder and integration patches dev1/dev2; the release preparation changes only version metadata, log version label, documentation and the publisher. The data below are from the developer's reported dev2 results, not measurements in the packaging environment.

## Linux load benchmark (artemis)

`python3 tools/spz-bench.py --repeat 3 ~/Downloads/train.splat ~/Downloads/train.spz`

Build: .NET 10 Release, GaussianSplat.Core and SpzSmoke, succeeded. OS file cache not flushed, independent processes with interleaved rounds, peak RSS includes runtime. No GPU or normalization measured. Input records 1,026,508, retained 1,026,282 for both formats.

| Round | SPLAT ms | SPLAT peak MiB | SPZ ms | SPZ peak MiB |
|---:|---:|---:|---:|---:|
| 1 | 137.01 | 167.3 | 149.27 | 135.2 |
| 2 | 142.59 | 167.3 | 143.31 | 135.3 |
| 3 | 136.78 | 167.2 | 143.66 | 135.4 |
| Median | 137.01 | 167.3 | 143.66 | 135.3 |

| Metric | SPLAT | SPZ | Difference |
|---|---:|---:|---:|
| File bytes | 32,848,256 | 16,689,160 | −49.2% |
| Median load time (ms) | 137.01 | 143.66 | +4.9% |
| Median peak RSS (MiB) | 167.3 | 135.3 | −19.1% |

Identical retained counts do not prove identical Gaussian attributes or pixels. The lower peak RSS does not imply lower steady-state rendering memory. No PLY measurement was supplied. The small load-time difference does not warrant further optimization without evidence. The size reduction supports choosing SPZ v4 for the future server.

## Quest 2

The developer reported that train.spz loaded and displayed successfully and felt fast. This is a qualitative dev2 result, not a quantitative latency, FPS, memory or image-quality measurement. No new controlled frame-rate claim is made. No new result for other devices, multiple-model SPZ interaction or Linux GPU display was supplied.

## Remaining checks before publication

The developer reported dev1 success, and the dev2 benchmark build and Quest display described above. A complete log of dev2 release-check, official parity, final APK regressions and Linux rendering was not supplied. Use [the release checklist](V019-RELEASE-CHECK.md) to verify them on the final build. Preserve the official reference provenance and local logs (do not track generated data). Any new numbers must be based on actual measurements, not assumed from prior releases.
