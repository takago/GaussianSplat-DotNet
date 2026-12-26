# v0.1.7-dev2 — observation-only head prediction

Base: official v0.1.6 plus the exact dev1 diagnostic changes. No change to
Screen Area, selection camera, scheduling, budgets, GPU upload, shader, settings,
XR lifecycle, fixed/animated models, GaussianArt, or hand interaction. The
predictor observes the existing SelectionView, not native XR tracking. It works
in world units (normally meters), not source model units. It does not predict
model motion. Each dynamic session has its own state and latency estimate;
fixed and animated sessions are not instrumented. Library callers opt in via
PredictionReporter; the viewer enables it by default. Linux can disable it
with GSPLAT_PREDICTION_DIAGNOSTICS=0. No change to version metadata.

At each existing Update, invert the rigid view matrix, estimate world-space
linear/angular velocity from monotonic time, apply an 80 ms exponential filter,
immediate dead-zone stop (0.02 m/s or 5 deg/s independently), reversal reset,
and reset on invalid pose, >150 ms gap, >0.3 m step, >5 m/s or >720 deg/s.
Start at 250 ms horizon, adapt per successful first Draw submit using EMA 0.2,
clamped to 50–300 ms. Extrapolate at most 25 degrees and 0.15 m. No new worker,
no new scan. The first sample after reset is not forecastable. All values are
experimental, not tuned thresholds or a guarantee of tracking behavior.

## Event logs

`PredictionRequest`: per selection request, per model `id` and `request`.
`valid=false` denotes warmup or unavailable forecast. `origin`/`forecast` are
monotonic seconds, position x/y/z, quaternion x/y/z/w (comma separated).
`PredictionResult`: `drawn` (new IDs/data), `unchanged` (same IDs), `empty`,
`discarded`, or `error`. A successful draw compares the forecast and the original
pose to the same most recent Update pose, not the GPU/compositor. `actual` is
that pose. `actual_sample_ms` and `horizon_error_ms` distinguish the real sample
interval from the forecast horizon. Validity excludes a reset since request or
version mismatch. `submit_age_ms` is CPU request-to-Draw-return, not display latency.
Unsuccessful outcomes do not train the latency estimate. A session destroyed,
hidden indefinitely, or not drawn can leave a request without a result; exclude
unpaired events. This is request-level pose capture, not a full per-frame replay.
The existing dev1 SelectionTiming remains. The old periodic log label is corrected
without changing package/release versions. The viewer log sink is called only on
the frame thread and exceptions from the diagnostic sink are ignored.

## Verify

Run make release-check, make build, make quest-apk. Check CoreSmoke prediction
math, then Linux / Quest 2 at the same saved dev1 settings (the user's last run
was 75%, not 70%). Train and room: static, smooth yaw, fast yaw, stop, reversal,
translation. Collect at least 100 valid paired events in moving conditions.
Compare baseline_deg vs predicted_deg, baseline_m vs predicted_m separately;
exclude static cases when assessing motion benefit, report the worsen fraction,
and separate horizon mismatch / tracking resets. Also compare FPS and frame-time
percentiles and check scene, fixed objects, GLB/GaussianArt, passthrough and grab.
No predictive selection is active. Do not release as v0.1.7 until evaluated.
