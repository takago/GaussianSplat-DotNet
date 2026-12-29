# v0.2.3-dev8 — Scene continuous structure confidence

Experimental static captures only. No changes to live renderer, persisted settings, Object selection, GPU shader, remote loading, or source model. No original image is needed. The dev7 results motivate comparing selective tangential dilation rather than unconditional dilation, which may harm train PSNR and increase false coverage.

## Matrix

`python3 tools/dev8-evaluate.py --room ~/Downloads/test_room.spz --train ~/Downloads/train.splat --out test-logs/scene-v023-dev8`

Same 8 room and 10 train views, 50k, radius 2, reject20; 9 methods plus Full, two backgrounds, 360 captures. `--plan` checks inputs only, `--resume --no-build` resumes with the same fingerprints. `--counts` can specify other budgets; keep the Weight2 control when selecting correction modes. The script emits a lightweight tar.gz automatically. `make dev8-evaluation-test` checks report and independent math; `make build` runs CoreSmoke and builds the renderer.

Controls: Dynamic, CenterTileCoverageFineWeight2, TileWeight2Adaptive, TileWeight2Tangential, TileWeight2Structure. New: TileWeight2Soft125, TileWeight2Soft150, TileWeight2Soft175, TileWeight2Relaxed150. All corrected modes share Weight2 selection IDs.

The new variants multiply the excess dilation above 1 by a continuous confidence: smoothstep fades for local RGB variance, local center covariance projected along the shortest Gaussian axis, and shortest/middle squared axis ratio, plus a sample support ramp (8–16). Loose thresholds increase the allowed RGB variance, normal variance ratio and thickness ratio. Confidence is not calibrated probability or ground-truth planarity. These thresholds are hypotheses. Preserve the shortest axis and use the existing conservative projected-size guard; centers, opacity, RGB and original model remain unchanged. Selected area uses the current subset; the numerator includes all neighboring source records, including view-ineligible ones, and is not an occlusion-aware coverage estimate. No merging yet.

Source moments are lazily cached on the DynamicGaussianSource instance for the new modes; the selected area map and neighborhood aggregates are separate per call. Cache reuse is safe for the source lifetime. Cold and warm output parity and changed-selection parity are tested in CoreSmoke. Each image capture is a separate process, so its cache flag is 0 and analysis time includes cold construction. Warm real-model performance has not been measured by this matrix. Older dev7 modes retain their uncached control. Extra projected-area diagnostics add some CPU work to corrected-mode model time.

`scale-comparison.csv` and `structure-summary.csv` contain paired deltas vs Weight2, grouped by model/budget/radius/guard. Only matched verified views enter image deltas; timing is included independently. Report count of per-view PSNR losses >0.1 dB as a diagnostic, not a release threshold. `scale_projected_area_ratio` is the ratio of sums of un-clipped projected ellipse areas (sqrt determinant, Cauchy–Binet). Overlap and clipping are not modeled; no GPU time or FPS can be inferred. `scale_area_ratio` remains the original 3D score proxy. Reject invalid scale bounds, cache flags and missing stats. Actual adoption requires live and Quest verification and visual review; merge experiments are deferred until the confidence sweep is evaluated.
