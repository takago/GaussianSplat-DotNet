# v0.1.7-dev6 — experimental projection kernel

Advanced → Kernel: Legacy / Kernel: Fast. Legacy is the default for old settings and the library.
Prefetch, directional/dual method, gain, reserve, renderer and budget are independent of the kernel.
The original dev5 scoring methods are retained unchanged. No new dependencies or extra per-Gaussian storage.

Fast uses conservative widened center clip bounds before perspective division; only rejected candidates skip divisions.
Survivors retain the original divisions, score arithmetic, overlap, retention and tie ordering. A Gershgorin bound
and the 2x2 PSD test on cap*I-Sigma skip the eigenvalue square root when safely away from the boundary.
Uncertain cases use the original eigenvalue expression. No reciprocal or float approximation changes ranking.
Current and forecast-camera constants are precomputed once per request. Legacy public offline Select and
EstimateQuadPixels are unchanged. No custom heap, SIMD, spatial index or worker concurrency change yet.

CoreSmoke tests compare IDs, eligible count, prefetch and directional counters for both kernels. Optional
paired real-model CPU test (Linux):

    GSPLAT_DEV6_MODEL="$HOME/Downloads/train.splat" dotnet run -c Release --project tests/CoreSmoke

This uses fixed synthetic camera positions with same prior IDs and alternates order; it is not a replay of Quest head motion.
Quest: same model, budget, radius, render scale, margin, retention and prefetch method; switch Kernel in Advanced.
PrefetchSelection and SelectionProfile log kernel=legacy|fast per request. Profile OFF for comparison.
Check exact selection parity before adoption. No performance threshold is asserted in tests. 200 ms is an experimental goal,
not an expected guaranteed improvement. Real Quest A/B, thermal behavior and actual image quality remain to be verified.
