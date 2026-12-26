# v0.2.1-dev4 — model picker source counts

Both Scene and Object pickers display `filename | source Gaussian count` before selecting or loading. Server list rows use the already-parsed manifest's `gaussian_count` (no new requests or downloads); local and downloaded files use metadata. The selected file panel also shows the source count. This is not the post-opacity-filter, selected, reserved or currently drawn count. A metadata count is informational, never validation or an allocation limit; loaders, signature checks, budgets and all payload validation remain unchanged.

- SPLAT: file length / 32 for a positive, record-aligned length.
- PLY: vertex declaration in a bounded header (256 KiB maximum), no vertex payload reads.
- SPZ: existing v4 `SpzLoader.Inspect` header and TOC checks; no Zstandard decompression.
- GLB: JSON chunk only (8 MiB metadata cap), traverse the default scene, sum POSITION accessor counts for active KHR_gaussian_splatting primitives, including each mesh instance. No BIN read or animation evaluation.

The local picker requests only the six visible files (or the selected file) on a single bounded background task. Results are cached on the UI thread until Refresh or picker reopening; stale jobs from the previous catalog generation are ignored. `...` means pending; `?` means missing, unsupported or unreadable metadata. An unavailable count does not prevent normal loading. Long names continue to be shortened for the panel, and the selected panel retains the longer display name.

Tests: `make test` covers local metadata and real static/animated GLB fixtures; the existing SPZ reference test compares the displayed count with the validated SPZ header. On Quest, open Add Object and Select Scene, page through files, Refresh, and open Server models. Confirm counts appear without model loading. Then load normally and compare source vs retained counts in logs.

No changes to Object presets, SurfaceArea ranking, Scene Dynamic selection, graphics, networking or server format.
