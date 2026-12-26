# v0.1.7-dev1 diagnostic candidate (base v0.1.6)

This is an instrumentation-only candidate, not a release. Prediction, Screen Area
ranking, budgets, session scheduling, HLSL, XR lifecycle, hand interaction,
GaussianArt and settings are unchanged. No new dependency. Version metadata is
unchanged until a release is prepared. The existing logs are preserved.

Every two seconds, `SelectionTiming` reports each visible Dynamic session,
including the background when an Object is selected. `id` identifies an instance
within the viewer process; `scene` is its placement, not its render mode.

- `request_age_ms`: existing metric, age at acceptance of the latest version-valid
  result (including empty results); not a continuously increasing value.
- `applied_age_ms`: age since the request for the last accepted nonempty ID set;
  it increases while a previous set is held; identical IDs may be revalidated.
- `resident_age_ms`: time since the last CPU-side data commit returned. It does not
  reset when the same IDs are selected again.
- `first_draw_submit_age_ms`: request-to-return of the first Draw for the last
  accepted nonempty set, including the CPU-side work in that Draw. Not a GPU fence,
  compositor timing, or guaranteed photon latency. Identical IDs also count.
- `view_error_source_units`: position difference from the last accepted selection
  camera, in original model units (not guaranteed meters). `view_error_deg` is
  the existing max of forward/right axis angle differences, not a quaternion angle.
- New unavailable ages and position error use -1. `applied=false` means there is
  no accepted nonempty set. Hidden sessions are intentionally not logged.
- Logs are periodic snapshots, not a complete event trace or a percentile of
  request latencies. The next experiment should add opt-in event and pose capture,
  offline replay and CPU/memory sampling before changing selection behavior.

## Checks

`make release-check` (CoreSmoke, view parity, launch/math, LibraryHost,
ViewerSceneSmoke, GaussianArtSmoke), then `make build` and `make quest-apk`.
Use v0.1.6 and this candidate with identical saved settings and models. Keep the
Quest unified preset 50k / 2 sigma / 70% / 0.20 s, total cap 75k, unless explicitly
conducting a separate controlled profile. Check both train and room, with and
without matching sidecar. Check static and animated GLB, both GaussianArt samples,
scene replacement, cancellation, No Scene, passthrough, pinch, two-hand scaling,
visibility, camera navigation while an Object is selected, Exit and relaunch.
Check logs for the background when an animated Object is active. Compare FPS/P95/P99
and the timing fields under matched motion. No prediction or performance claim.
