# v0.1.7-dev3 — diagnostic-only confidence and selection profiling

Base: exact v0.1.6 + dev1 + dev2 source. No shader, budget, selection camera,
ranking, XR lifecycle, UI, fixed/animated model or scene management changes.

PredictionRequest / PredictionResult preserve dev2 fields. PredictionCompare
reports paired baseline, fixed gains 50/75/100%, causal confidence, and adaptive
rotation candidates against the same actual Update pose before Draw. Translation
is unchanged for confidence/adaptive; fixed translation gains are compared.
The dev2 horizon EMA stays unchanged; a separate actual-sample latency EMA
(50–500 ms) drives the adaptive candidate only. Rotation remains capped at 25°.
Confidence uses consecutive raw angular velocities, direction agreement, speed
ratio, 100 ms smoothing and 120 ms stable-motion ramp. Stops and reversals reset
confidence. Angular acceleration is logged as an EMA, not used for extrapolation.
These are experimental thresholds, not calibrated probabilities. No lookahead
is fed into Gaussian selection. Prediction fields are captured at request time.

SelectionProfile (per completed request): setup, full scan, ID export/sort,
prior-set comparison and normalized model construction wall time. The scan
includes scoring and heap operations. Sampled score and heap+rank nanoseconds
are means of one in 256 visited records; heap samples only for eligible sampled
records. They include timestamp overhead and may be spatially biased; do not
sum them as elapsed phases or infer exact percentages. Heap inserted/replaced
counts and visited/eligible counts are exact. The profiling branch adds overhead;
compare against diagnostics disabled (GSPLAT_PREDICTION_DIAGNOSTICS=0 in desktop
process environment). No extra selection passes or GPU operations.

Tests: CoreSmoke checks stable rotation, stop, reversal, tracking gap, caps,
unchanged translation, instrumented selector parity. Run make release-check,
make build, make quest-apk and validate the exact APK on device. Match previous
settings (train, 50k, radius 2, scale .75) and record several different head
trajectories. Evaluate per-request paired errors and P95, worst regressions,
selection duration/heap counts and FPS; do not tune and validate on the same run.
No display-latency or actual coverage improvement is claimed in this stage.
