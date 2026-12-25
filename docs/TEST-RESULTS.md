# Reported desktop test results

Maintainer-reported observations from 2026-12-25 on Linux (artemis), StereoKit 0.3.11, OpenGL ES 3.2 / Mesa Intel Graphics (ARL). These are prior dev3 test builds, not a new measurement of quest1.

- Preparation succeeded; generated static GLBs and animated models loaded.
- Face-on torus, transformed torus, pitch animation and articulated robot were visually confirmed.
- An external plush SPLAT rendered recognizable fur and sled detail; the source orientation was inverted. ChristmasTree produced substantial mist-like splats; the cause is unresolved. This is not a renderer correctness proof.
- Desktop quality panel was visibly rendered following the orientation fix.
- Quest: not yet tested.

CPU sort + index fill, no GPU (dev3-test1):

| Splats | Radix median (ms) | Comparison median (ms) | Distance radix (ms) |
|---:|---:|---:|---:|
| 50,000 | 0.74 | 6.40 | 0.55 |
| 100,000 | 1.58 | 13.06 | 1.16 |
| 300,000 | 4.70 | 18.25 | 3.54 |
| 1,000,000 | 20.33 | 66.69 | 16.29 |

Dev3-test3 quality matrix: synthetic torus, 50,000 splats, 1280x800 (except lowres), desktop 8x MSAA. Near min FPS is the minimum average FPS across near viewpoints; P99 is the worst near-view P99 frame time.

| Case | Near min FPS | Near orbit FPS | Worst near P99 (ms) |
|---|---:|---:|---:|
| baseline, 3 sigma | 27.05 | 29.00 | 47.06 |
| 2.5 sigma | 37.60 | 40.65 | 35.03 |
| 2 sigma | 56.66 | 59.15 | 21.73 |
| alpha128 | 27.51 | 29.01 | 39.53 |
| alpha64 | 39.40 | 40.26 | 37.71 |
| tight64 | 31.92 | 33.86 | 32.87 |
| 640x400 | 59.94 | 59.94 | 17.45 |
| baseline repeat | 26.98 | 28.90 | 45.85 |

These numbers do not establish visual equivalence between quality settings or maximum GPU throughput. At 60 FPS, presentation may be limiting. GPU execution time was not measured directly. The no-draw condition encountered SIGSEGV and was omitted. The final quest1 source should be rebuilt and retested before drawing conclusions.
