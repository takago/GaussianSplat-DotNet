# Object quality in v0.2.1

## Production policy

Scene: existing Dynamic Screen Area (Directional prefetch, Jacobian, Fixed Heap). PLY/SPLAT/SPZ Object: fixed source IDs, ranked once on the CPU by SurfaceArea, with all valid records kept when they fit. GLB: existing static/animated path, no decimation. Linux unified `--server-viewer` uses the fallback device profile; ordinary desktop command-line modes keep their prior behavior.

For Gaussian axes x, y, z and opacity alpha, SurfaceArea ranks by `alpha * (|x × y| + |y × z| + |z × x|)`. This is a rotation-invariant area proxy, not exact ellipsoid surface area. It avoids the volume ranking's extra penalty for thin surface splats. Stable top-K selection uses the existing heap, original source order is restored for selected IDs, and normalization is based on the full valid source. Full-source memory is temporary for fixed models. Rendering cost still depends on projected footprint and overdraw as well as count.

| Object quality | Quest 2 / fallback | Quest 3 / 3S |
|---|---:|---:|
| Fast | 30,000 | 60,000 |
| Balanced (default preference) | 50,000 | 100,000 |
| High | 75,000 | 150,000 |
| Ultra | 100,000 | 200,000 |

Device identification uses Android model/device strings; unknown or conflicting values fall back. Initial total reservation is at least Ultra (100k/200k) and honors larger explicit Scene startup budgets within the 300k ceiling. Scene's global Fast/Balanced/High and render scale are unchanged. Object quality is chosen at load time; it does not change XR render scale or other loaded Objects.

The picker presents distinct budgets below the source count, plus Full if the entire source fits the remaining budget and device Ultra (or a larger explicit Custom). If Full is not feasible, Available can expose the remaining nonduplicate budget. A single choice is automatic; no quality button is shown. GLB only offers Full when feasible, or a bounded all-or-error attempt when the count is unknown. An unknown PLY/SPLAT/SPZ count falls back to feasible budget choices. No load at zero capacity or model limit. The loader validates actual counts independently; Full rejects a changed oversized source. A count is metadata, not a validation/security decision. Local metadata is obtained in bounded background batches, discarded on refresh/download invalidation; server metadata is shown in the catalogue and downloaded files are inspected locally. The original source count includes records later rejected or filtered.

## Developer experiments and evidence

Clear the override for ordinary operation: `bash tools/quest.sh object-experiment-clear`. `object-experiment` modes and `--object-capture` remain supported; see the historical [dev1 capture instructions](V021-DEV1-OBJECT.md) and [dev2 area comparison](V021-DEV2-OBJECT.md). Dynamic Object is development-only; no new Object prefetch, hybrid ranking, spatial index or shader modification was adopted. The source count and actual reserved/drawn counts are distinct. `ObjectLoad` records the profile, choice, budget, ranking and timings; CPU-side upload timings do not measure GPU completion.

Quest 2 developer observations: Importance improved density versus Uniform; SurfaceArea was preferred. 100k SurfaceArea at 100% scale was visually good but slower. 100k Importance was reported near 30 FPS. There are no controlled final-build comparison metrics or Quest 3 measurements. Use the [release checklist](V021-RELEASE-CHECK.md) before publishing.
