# v0.1.7 predictive selection and CPU optimization

## Production path

Existing v0.1.6 dynamic selection works asynchronously from the retained model. For stable Scene placement, predict the head pose using the motion estimator; the forecast horizon uses an EMA of request-to-first-CPU-draw-submit time (clamped measured input 50–300 ms). Apply gain 0.75 and bounded motion. Directional extends the current rectangle on the predicted sides (up to 35% additional dimension); reserve at most floor(budget × 0.10) from newly eligible candidates. This is not an exact future frustum union. Pure translation and roll are not handled by Directional; Dual camera remains available. Selection returns to baseline after motion stops. The normal rendering path uses the latest view; selection prediction does not change the OpenXR pose.

Legacy and Fast remain valid fallback kernels. Jacobian shares two perspective derivative rows across the three covariance axes of each Gaussian: B = J A, projected covariance = B B^T. No extra per-Gaussian storage; double arithmetic, different operation order. Fixed Heap changes top-K maintenance independently. The scan remains O(N) with top-K operations; GPU shader and source data formats are unchanged. Full covariance precomputation, new projection SIMD and spatial indexing are deferred.

Fresh dynamic Viewer settings and Reset quality use Jacobian + Fixed + Directional ON, gain .75, reserve .10, interval .20 s. Quest render scale defaults to .70; existing global scale is retained by unified Reset quality. Old JSON and library defaults are unchanged. Saved settings override the preset. The bundled Viewer restricts prefetch to Scene placement. Use Advanced to change modes; keep profiling OFF for timing.

## Diagnostics

Periodic FPS/SelectionTiming and per-request PrefetchSelection remain enabled. PrefetchSelection identifies the actual request kernel, heap and active state; filter current_version=True and exclude switch transients. Detailed PredictionRequest/PredictionCompare/PredictionResult and experimental confidence/adaptive comparisons are opt-in in the bundled Viewer via `GSPLAT_PREDICTION_DIAGNOSTICS=1` in its process environment (desktop shell; Quest requires a suitable debug launch environment). `=0` suppresses the request reporter; neither setting disables actual prefetch or its horizon update. Library callers explicitly attaching a PredictionReporter retain detailed diagnostics by default. Selection profile is a separate Advanced toggle. Confidence/adaptive prediction remains a diagnostic candidate, not a new confidence-weighted production selector. Request-to-draw-submit times are CPU-side measurements, not photon/display latency.

## Quest 2 observational results

From user-supplied dev7 and dev8(1) logs, same train model (1,026,508 source records), budget 50,000, logged scale .75. Include only current_version=True, active=True, selected=50000 for selection statistics; each request counted once. The two logs are different trajectories, not a controlled matched-view experiment.

| Kernel / heap | Requests | Mean select_ms | Median | Max |
|---|---:|---:|---:|---:|
| dev7 Fast / Fixed | 79 | 320.2 | 364.0 | 615.4 |
| dev8 Jacobian / Fixed | 135 | 302.7 | 340.0 | 427.9 |

Periodic FPS samples with N=50000 (not independent selection trials): dev7 overall 56.69 (37 windows), dev8(1) Jacobian/Fixed 56.25 (24 windows). A different dev8 log with Standard averaged 60.24 (45 windows). Do not interpret these as controlled FPS or latency gains. Empty-results counters were zero in the sampled periodic logs. The exact v0.1.7 APK is not yet validated. Actual visible coverage and perceived continuity require headset testing.

## Historical experiments and tests

[dev1 diagnostics](V017-DEV1-DIAGNOSTICS.md), [dev2 prediction](V017-DEV2-PREDICTION.md), [dev3 confidence](V017-DEV3-CONFIDENCE.md), [dev4 prefetch](V017-DEV4-PREFETCH.md), [dev5 directional](V017-DEV5-DIRECTIONAL.md), [dev6 fast kernel](V017-DEV6-FAST-KERNEL.md), [dev7 fixed heap](V017-DEV7-FIXED-HEAP.md), [dev8 Jacobian](V017-DEV8-JACOBIAN.md) describe development stages, not current defaults. Keep these records and independent numerical oracles for regression. Run `make release-check`; optional `GSPLAT_DEV8_MODEL=/path/to/train.splat make test` performs matched synthetic-view comparison. See [release checklist](V017-RELEASE-CHECK.md).
