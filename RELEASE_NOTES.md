# v0.1.4 — experimental pre-release

## What's new since v0.1.3

- Pure C# Screen Area selection and offline SPLAT export with original record IDs and bytes; Python parity tests.
- Opt-in Quest live train preview: full source on CPU, selected draw budget on GPU; asynchronous view selection, consistent draw/selection transform, margin and retention.
- Worker-side texture staging; GPU submission remains on the XR thread.
- Render scaling, optional static shader and tight bounds, draw/sort probes, performance panel and detailed selection/commit/lag logging.
- Experimental cost-aware ranking and alternative projection shader; explicit `make quest-live` / `perf-start recommended` preset uses the observed `live75cost` configuration. Ordinary viewer defaults, XR lifecycle and fixed preview remain unchanged.
- Full scan remains the recommended mode. Spatial grid remains an opt-in experiment.

## Observed results (development builds)

Train: 1,026,508 source records, 50k draw budget, 2σ. Quest 2 app-loop FPS, arithmetic means of approximately two-second logged windows; not compositor FPS or a controlled camera path.

| Mode | Scale | Mean FPS | Maximum window |
|---|---:|---:|---:|
| dev5 live | 100% | 33.53 | 57.5 |
| dev6 live | 75% | 46.76 | 61.1 |
| dev7 live75 | 75% | 43.54 | 51.3 |
| dev7 live75cost | 75% | 53.52 | 64.0 |

XR-thread commit representative means: dev6 19.11 ms; dev7 live75 5.67 ms; dev7 live75cost 5.51 ms. The cost-aware scene looked acceptable in the developer's headset. Differences in head pose and motion prevent a controlled speedup claim. A single-view prior v0.1.3 experiment (3σ) achieved 21.29 dB relative PSNR with Screen Area versus 14.67 dB with Importance; this is not a new cost-aware quality result. More detail: [V014 results](docs/V014-RESULTS.md).

## Limits

Live preview requires the matching external train model and camera sidecar. It uses reference intrinsics, not per-eye projections. Fast turns can lag; 72 FPS sustained is not established. No general dynamic LOD, GPU sorting, desktop live viewer, compressed models or general Gaussian skinning. Multi-view cost-aware quantitative quality, alternative projection performance, long-duration stability and release device regression require further validation. No new native dependencies. Optional APK is development-signed ARM64; external datasets are not distributed.

See [README](README.md), [Quest guide](QUEST.md), [release checklist](docs/V014-RELEASE-CHECK.md) and [third-party notices](docs/THIRD-PARTY-NOTICES.md).
