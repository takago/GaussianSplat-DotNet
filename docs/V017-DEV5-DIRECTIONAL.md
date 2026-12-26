# v0.1.7-dev5 — directional margin (experimental)

Exact v0.1.6 + dev1–dev4. Prefetch remains opt-in; in Advanced choose Method:
Directional (default) or Dual camera (dev4). Previously saved Prefetch ON remains
ON, with the new directional method unless explicitly changed. Save settings
optional. For an A/B use identical gain .75, reserve .10, margin .15, retention
.15, radius 2, interval .2, scale .75 and profile OFF.

The forecast forward ray is projected into current right/down axes using the
current intrinsics. Extend only the signed side of each axis by the projected
center displacement, limited to 35% of that image dimension *in addition to*
the existing symmetric margin. Below one pixel is ignored. This approximation
is not a future-frustum union: current depths/covariance are retained; translation
and pure roll are not anticipated. Dual-camera mode remains available for those
motions. No changes to the predicted head pose, renderer or display projection.

Directional mode performs one source traversal and at most one covariance
projection per record. The original symmetric score and priority are computed
with the same arithmetic; only records rejected by baseline may enter the new
reserve via the extended rectangle. New candidates can require a covariance
projection that baseline conservative center rejection would have skipped.
Reserve is bounded by floor(K*fraction), filled only from new eligible records;
never displace more than that many current candidates. No duplicate IDs. Empty
baseline cannot be replaced with future-only data. If no new candidates, baseline
ranking is exact for the same prior set. Prior-set retention may differ after
switching modes. When stationary, ordinary ranking is restored under the existing
interval. No additional GPU budget, no dependencies, no fixed/animated changes.

For a low-risk A/B the baseline/dual Score routine is retained verbatim; the
experimental directional score is derived from it once by the preparation script.
The constant cost denominator and sigma cap are hoisted without changing their
arithmetic. The per-record mode check and extra overlaps still cost CPU; no speedup
claim until measured. Further scan/heap optimization is deliberately separate.

PrefetchSelection: method=directional|dual, active, prefetched, future_candidates
(reserve eligibility), future_evaluated (dual-camera score calls; zero in
Directional), directional_evaluated (additional rectangle overlap calculations),
directional_extra_projected (covariances after expanded center-only acceptance).
The last two are zero in dual/OFF; they are not comparable to dual calls as work
units. SelectionProfile's score sample includes directional scoring. Use matched
profile settings. ViewError is current selection camera error, not actual coverage.

Tests: CoreSmoke directions/caps, no second scoring, priority/budget/uniqueness,
profile parity, no-candidate exact ranking, stationary/first frame/zero reserve,
cancellation, legacy settings. Run make release-check and make build, then make
quest-apk; compare OFF, Dual, Directional on same model and repeat head trajectories.
Measure selection time, latency, count of useful visible prefetched splats (visual
inspection; current logs do not measure actual visibility), P95/P99 and frame rate.
Do not infer quality from candidate count or prediction error alone. If no clear
benefit, keep OFF. Preserve unified viewer, scene/object, passthrough, hand grab,
GaussianArt. No push/release.
