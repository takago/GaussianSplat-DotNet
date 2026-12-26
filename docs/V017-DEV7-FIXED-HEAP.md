# v0.1.7-dev7 — experimental fixed top-K heap

Advanced → Heap: Standard / Heap: Fixed. Independent of Kernel and Prefetch.
Old JSON and public offline callers retain Standard. To reproduce dev6, use
Heap: Standard. Keep Kernel: Fast and Prefetch: ON / Method: Directional to
compare heap implementations at the previously comfortable settings.

Fixed uses a bounded 4-ary min-heap, compact (double score, int ID) nodes,
root comparison before sifting, direct typed comparisons, and linear ID export.
The framework PriorityQueue is already 4-ary; any gain is from the specialized
layout and operations, not from arity alone. Both paths share a thin adapter.
The baseline and reserve pools retain their original scoring, tie breaking,
budget, trimming, cancellation and final ascending-ID order. No projection,
confidence, margin, GPU, worker scheduling or data format change. No new deps.
No per-source-Gaussian cache is added; allocation is proportional to budget.

CoreSmoke extends dev6 parity tests with both heap modes and both projection
kernels, baseline/profile/dual/directional, exact IDs and counters, ties,
small/underfilled/full capacities, settings and cancellation.

    GSPLAT_DEV7_MODEL="$HOME/Downloads/train.splat" dotnet run -c Release --project tests/CoreSmoke

Optional paired CPU test: 12 synthetic viewpoints, 2 rounds, alternating order,
same camera and prior IDs, separate OFF and Directional modes, fixed Fast kernel.
Excludes GPU work and model creation. Logs HeapBench summary. No speed threshold
in regression tests. Quest: keep all settings constant, profile OFF for timing,
then optionally ON to compare sampled heap times. PrefetchSelection and
SelectionProfile report heap=standard|fixed. Compare repeated paths and thermal
conditions. Adopt only if exact parity and measured benefit; otherwise keep
Standard. No push or release; v0.1.7 remains an experimental branch.
