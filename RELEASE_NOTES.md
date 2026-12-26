# GaussianSplat-DotNet v0.1.9 — SPZ v4

Adds extension-free SPZ v4 decoding to the existing Linux/Quest model loading paths. Pure C# model processing uses MIT-licensed ZstdSharp.Port 0.9.1. No new custom native runtime, shader, sorting or selection algorithm changes.

- Load `.spz` with `GaussianModel.Load`, `DynamicGaussianSource.Load`, the Linux CLI, or the Quest Scene/Object selector. `make quest-push-scene` / `make quest-push-object` accept SPZ.
- Standard RUB input converts to RDF by default; explicit RUB output is available through the stream decoder. Matching camera sidecars must use the decoded world frame. SH1–4 streams are validated but rendering remains SH0. Antialiased metadata does not change rendering.
- Bounded header/TOC/frame checks, cancellation, malformed input tests, source-count limit and direct allocation on full loads. Older gzip SPZ and extension-bearing v4 are deliberately unsupported; convert to extension-free v4 with the official tools where appropriate.
- Preserve v0.1.8 quality presets, Directional prediction, Jacobian, Fixed Heap, passthrough, hand grabbing, multiple models and GaussianArt.
- Official-reference parity, conversion and fresh-process decode benchmark tools; see [SPZ guide](docs/V019-DEV2-SPZ.md).

## Developer evidence (dev2)

Linux train (1,026,508 input records, 1,026,282 retained for each format), three-run medians: SPLAT 32,848,256 bytes / 137.01 ms / 167.3 MiB peak RSS; SPZ 16,689,160 bytes / 143.66 ms / 135.3 MiB. About 49.2% smaller, 4.9% longer CPU load, 19.1% lower peak process RSS. OS file cache not flushed; no GPU work. Quest 2 developer reported successful train.spz display and fast perceived loading. No new measured Quest FPS, first-display latency or PLY comparison is claimed. See [results and limitations](docs/V019-RESULTS.md).

## Upgrade

Same app ID and signing policy; versionCode 19 (upgrades v0.1.8 and dev2). APK: `GaussianSplat-Viewer-v0.1.9-arm64.apk`. Install over the existing app with the same key; no model migration or deletion. External datasets are not bundled. See [README](README.md), [Quest guide](QUEST.md), and [release checklist](docs/V019-RELEASE-CHECK.md).

Server networking, per-server opt-in TLS validation bypass, SPZ encoding in C#, higher SH rendering and new rendering optimizations are outside this release.
