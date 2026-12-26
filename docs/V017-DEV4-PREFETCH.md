# v0.1.7-dev4 experimental prefetch (opt-in)

Base: exact v0.1.6 plus dev1/dev2/dev3. In Model quality for a Dynamic Scene,
turn Prefetch ON; default OFF for compatibility. Advanced: gain 75%, reserve
10% (maximum), Selection profile OFF by default. Save settings is optional.
Old settings default to OFF. Diagnostics remain available; profile sampling is
separately toggleable. Fixed/animated models, Object placement and HLSL unchanged.

Per request, current camera ranking is unchanged (including old margin, retention,
and cost). A second bounded heap receives ONLY current-rejected records that
score in the predicted actual frustum (margin zero), using the existing score.
One source traversal, no duplicate IDs; at most floor(budget * fraction) future
IDs. Current heap retains all possible candidates until export, then only enough
worst current candidates are removed to make room. At least K-R top current IDs
are retained when enough exist. If no future candidates, baseline is exact for the same previous ID set. After
switching OFF, prior-set retention may temporarily reflect prefetched IDs. If
current result is empty, future-only results cannot bypass hold-previous logic.
Extra scoring of rejected candidates costs CPU; this is not a speed optimization.
Score/heap sampled timers still measure the current branch only; scan_ms includes
future work. ProfileSelection off reduces instrumentation overhead; use matched
settings for comparisons. No GPU work/capacity/budget added.

World head prediction uses dev2 horizon EMA 50–300ms and gain .75 on rotation
and translation. Dead zone 2 degrees AND 1.5cm, no first-frame lookahead, no
moving-model lookahead until 150ms stable, no frozen-selection lookahead. On
motion stop request a baseline again even if the usual change threshold is not
crossed (existing interval applies). Existing version/worker semantics preserved.
Confidence/adaptive candidates remain diagnostics only. Head predictor does not
change the OpenXR render pose. Prefetch only applied to Scene sessions in Viewer.

PrefetchSelection logs enabled/active, selected, prefetched, baseline_eligible,
future_candidates, future_evaluated and select_ms for each completed request.
EligibleCount is still current eligibility, not the union. Future-selected IDs
are not guaranteed visible when the result arrives. ViewError remains the error
of the original selection camera, not a measure of prefetch coverage.

Compare OFF/ON with identical train/room, 50k, radius 2, scale .75, margin .15,
retention .15, interval .2. Begin with profile OFF both runs; separately enable
profile for bottlenecks. Record slow turns, fast turns, stop, reversal, translation,
stationary, scene+GaussianArt, hand grabs, passthrough. Inspect visible holes and
popping and FPS/P95/P99/select_ms. Try 5% vs 10% reserve and 50% vs 75% gain.
No quality/performance improvement claimed until actual device A/B. Disable if
worse. make release-check, make build, make quest-apk; no release/push.
