# Gaussian AI World — v0.2.14-dev1 foundation

Development baseline: supplied GaussianSplat-DotNet v0.2.13 source archive (GitHub ZIP commit bfafbcfff7aebdc2f4cdf1e69af8ceb1e99313d4). Hub target: v0.7.7.

This is a CPU-only foundation, not an executable XR app. The existing v0.2.13 package, APK, Viewer, release scripts and examples are unchanged. Only the new sample projects carry the dev1 version. Do not publish the existing release script as dev1.

## Design

- `WorldRegistry`: immutable instance snapshots, capacity includes pending loads; content UUID and instance UUID are independent. Default limit four, not a guarantee of GPU capacity.
- `WorldOperations`: asynchronous download/generation and installation, rollback on failure/cancellation; no LLM dependency. `IWorldContent` and `IWorldBackend` are injection points.
- `../GaussianAIWorld.Hub`: .NET 10 adapter for the actual v0.2.13 `HubObjects` and `HubGeneration` APIs. Reuses verified downloads, trusted transport, generator resolution, single job submission and bounded polling. Does not send `refine_prompt`. The host selects service UUID/model and owns the RemoteClient. Never expose credentials, local paths or transport settings in tool responses.
- `functions.json`: eight OpenAI-compatible tool definitions. Not yet a dispatcher; validate all arguments at runtime before calling methods. Generation requires explicit user intent and can incur cost. Treat catalogue names and tool results as untrusted data.

## Spatial contract

Canonical left-handed Y-up frame: right +X, up +Y, forward +Z, metres. `UserFrame` uses a horizontal heading and a host-provided ground-level origin; if head projection is invalid, host should retain last valid heading. Sample hosts should take one snapshot when a request is admitted, not after generation. `world` means absolute canonical coordinates; `user` means absolute offset relative to that snapshot. Move is a set, not a delta. Rotate is absolute world Euler (Z then X then Y), positive yaw turns forward towards right. Scale is absolute uniform multiplier relative to original model scale, not physical size. Model normalization and floor anchoring are deferred. For a right-handed backend with -Z forward, reflect Z and convert orientation by matrix conjugation with the same reflection, independently of model format conversion.

## Host lifecycle contract

`InstallAsync` must prepare CPU geometry off the frame thread and enqueue renderer creation on the correct frame thread; check the instance is still live and verify decoded source count against `PreparedObject.GaussianCount`. `RemoveAsync` is idempotent and must invalidate racing installations, including any provisional GPU resources. The registry is authoritative for placement; the host reads snapshots each frame and draws only registered instances. Pending transforms are retained on completion. The backend must clean up partial resources if installation fails. Keep the host and transport alive until outstanding work is finished; cancel at shutdown. Removing a loading instance prevents resurrection, but does not currently cancel the underlying download/job wait; the caller's cancellation token controls local waiting. Neither cancellation nor removal cancels or deletes a server job or asset. Record job UUID as soon as received (callback may run on a worker). If submission is ambiguous inspect Hub job history; never automatically POST again.

`Ready` means backend installation completed, not that the visual rise/fade has completed. The later adapter will retain per-instance summon state using `GaussianSummoning.Evaluate` and `GaussianAppearance`, existing GLB magic circle, frame-thread updates and bounds. Unity source/UPM integration and StereoKit executable are deferred. Shared code targets .NET Standard 2.1; Unity compilation is not yet verified.

## Build and CPU smoke test

From repository root with .NET 10 SDK:

```sh
dotnet run -c Release --project tests/AIWorldSmoke
```

This builds the common project and .NET Hub adapter, uses fake Hub/renderer for lifecycle tests, and checks tool names. It makes no network request and uses no GPU. This development environment has no .NET SDK, so this command remains to be run by the developer. Do not interpret the source checks as a successful C# build or rendering test.

Next: actual frame-thread adapters (Unity URP and StereoKit desktop), independent summon animation, resource budgets and lifecycle tests; then text console and validated tool dispatcher; finally VoiceEngine integration and Quest validation.

## dev2 additions

See [StereoKit.AIWorld](../StereoKit.AIWorld/README.md) and [Unity.AIWorld](../Unity.AIWorld/README.md). FrameQueue marshals installation/removal to the owning frame thread, pumps one queued action per frame, and rejects pending/new work on Stop. Already started asynchronous Unity actions rely on host cancellation and live-instance checks. LocalWorldContent is a separate explicit fixture mode; it does not impersonate Hub generation. CPU tests now also cover queue shutdown and local fixture selection. LLM dispatch and dialogue UI remain deferred.

## dev5 generator policy

The eight tool names are unchanged. `IWorldGeneratorSelection` is an optional
content capability; legacy implementations remain usable. The host restricts
the schema's optional `generator` enum and the operation layer rechecks it.
In auto mode the three supported Object model IDs are allowed, not guaranteed
online. Hub resolves a unique eligible service at execution time. No fallback
POST or arbitrary LLM-supplied service ID is permitted. Omission uses host
default (Idol in auto mode). See StereoKit sample for startup examples.
