> Historical experiment notes; see [v0.1.7 selection design](V017-SELECTION.md) for current defaults and diagnostics.

# v0.1.7-dev8 — experimental CPU Jacobian projection

Based on the supplied dev7 source tree. No release, push, package-version change,
new dependency, renderer/shader change, source data format change, or SPZ change.
The v0.1.6 package/APK identity is retained for local development as in dev7.

## Algorithm

`ScreenAreaSelector.ScoreFast` and `ScoreDirectionalFast` already use the
perspective derivative, but compute three camera-axis dot products per Gaussian
covariance axis. For normalized center coordinates `rx=x/z`, `ry=y/z` and
camera axes R (right), D (down), F (forward), preform the two rows once:

```
J0 = (R - rx*F)*(focalX/z)
J1 = (D - ry*F)*(focalY/z)
A  = [AxisX AxisY AxisZ]
B  = J*A
projected covariance = B*transpose(B)
```

Use the existing square-root covariance axes, not a cached full covariance.
This removes three length-3 dot products (9 -> 6) and reduces scalar
multiplications before accumulating the covariance from 39 to 30 (excluding
center, division, covariance accumulation, clipping, scoring, heap and compiler
optimizations). No extra per-Gaussian storage and no float/SIMD approximation.
The Jacobian is center-dependent, so it is shared across a Gaussian's three axes,
not across all Gaussians. The CPU selection scan remains O(N), with top-K heap
work unchanged. This is an arithmetic-count estimate, not a measured speedup.

Both regular and directional paths use the same Jacobian helper. Dual-camera
prefetch uses it for the current and forecast cameras. The Fast early clip and
sigma guard, overlap, alpha, retention, cost penalty, reserve, ID tie-break,
cancellation and worker scheduling remain in place. Public offline Select and
EstimateQuadPixels still use the legacy projection. GPU projection is unchanged.
The new operation order is algebraically equivalent in real arithmetic, not
bitwise equivalent in double precision. Near ties, extreme anisotropy, and exact
clip/guard boundaries may change selected IDs; adoption requires tests. The
existing Fast and Legacy paths are retained. If FastBounds cannot be constructed,
the existing legacy fallback is used for both Fast and Jacobian.

## Settings / A-B on Quest and desktop

Advanced -> Kernel cycles Legacy -> Fast -> Jacobian -> Legacy.
`JacobianSelection` defaults false in old settings. It takes precedence over
`FastSelection` when true; old Fast=true JSON still uses Fast. New JSON saves
both flags. Heap Standard/Fixed, prefetch and profile settings remain independent.

```
make test
make dev8-test
GSPLAT_DEV8_MODEL="$HOME/Downloads/train.splat" make test
make quest-apk
make quest-install
make quest-start
make quest-log | tee "$HOME/Downloads/gsplat-v017-dev8.log"
```

Use the already uploaded train/room models in the unified viewer. No model push
is required if they are still present. Use the same dev7 budget, radius, interval,
scale, margins, retention, cost, heap, prefetch, scene and movement pattern.
Switch Fast and Jacobian in Advanced, leaving other settings unchanged; repeat
Fast/Jacobian/Fast, let pending selection finish, close the panel for timing, and
compare similar warm/thermal conditions. Keep Selection profile OFF for timing;
optionally repeat with ON to investigate score_sample_ns. Periodic `dev8` FPS logs
show the currently configured kernel; the per-request PrefetchSelection and
SelectionProfile logs identify the actual requested kernel and current_version.
Use current_version=True for per-request comparisons, excluding switch transients.
Compare select_ms (includes model assembly/ID comparison in viewer), FPS, P95,
P99, request age, discarded, keep and visible continuity. FPS alone may be
GPU-bound; no guaranteed gain or 200 ms target is asserted.

## Tests / adoption gate

- `make test`: adds C# randomized rotated camera/anisotropic Gaussian tests, both
  heaps, initial/stable/profiled selection, directional and dual prefetch, exact
  ID and counter parity, duplicates, clip/alpha/cap fixtures, cancellation and
  settings compatibility. Existing dev7 tests remain.
- `make dev8-test`: independent NumPy check with 50,000 randomized projected axes,
  covariance and guard comparisons, plus the existing dev6/dev7 checks.
- `GSPLAT_DEV8_MODEL=... make test`: 12 synthetic orbit viewpoints x 2 rounds for
  each of OFF, Directional and Dual, alternating order, same prior Fast IDs,
  fixed heap in both arms. Warmup not measured; no GPU. Logs JacobianBench pair
  and summary including mismatch count and speedup; fails after all comparisons
  if exact selection/counter parity fails. These are synthetic camera views,
  not replayed Quest head motion. Benchmark timing is not an asserted threshold.

Preparation environment: independent NumPy and existing mock-adb / math tests
passed. .NET SDK/Android SDK and a Quest device are not available here; C# tests,
APK build, real-model timings and visual/thermal validation are NOT verified.
Keep Fast if parity fails or speed improvement is negligible. Full covariance
precomputation, SIMD, spatial pruning and reciprocal changes are deferred so
this experiment isolates the effect of reusing the Jacobian rows.
