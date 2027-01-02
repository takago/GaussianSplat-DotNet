# GSdnt Content runtime (v0.3.5)

The shared .NET Standard 2.1 project provides the engine-neutral content and instance API used by Unity and StereoKit. The project and assembly filenames are retained for build tooling, but the C# namespace is `GSdnt.ContentRuntime`.

- `ContentInfo` describes saved content by ID and name; `PreparedContent` is the verified model ready for installation. `ContentInstance` describes a placed instance and its independent instance UUID.
- `ContentOperations` provides search, verified retrieval/generation, placement and instance transforms/removal. `InstanceRegistry` owns immutable instance snapshots, including pending loads; default capacity is four (not a GPU capacity guarantee).
- `IContentSource` and `IContentBackend` abstract the content source and renderer; `IContentGeneratorSelection` optionally exposes a host-approved generator list. `HubContentSource` reuses the Hub REST transport and verified downloads. `LocalContentSource` is an explicit offline fixture, not a generation service.
- `ContentTools` validates the eight tool definitions in `functions.json` and dispatches to the same operations. `ContentDialogue` is optional; ordinary C# callers need no LLM or audio. The voice adapters register these same tools. Generation requires explicit user intent and may incur cost.

## Coordinate and lifecycle contract

Canonical left-handed Y-up, +X right, +Y up, +Z forward, metres. `world` means absolute coordinates, `user` means offsets in a captured horizontal `UserFrame`. Move, rotate and scale are absolute settings, not increments. Rotation is Z then X then Y in degrees; scale is a uniform multiplier of original size. Hosts own reference cameras, root and user anchor. The world coordinate term is not a product or class name.

`InstallAsync` prepares data away from the frame thread and marshals renderer installation onto the host thread; it checks instance liveness and verified source count. Backend `RemoveAsync` must be idempotent and invalidate pending installs. Removal does not delete saved Hub content. Cancellation/removal do not cancel remote generation jobs; inspect Hub history before retrying. `Ready` means renderer installed, not that any optional visual effect has ended. `FrameQueue` dispatches work to the host and rejects queued work at shutdown.

## Tests and integration

```sh
dotnet run -c Release --project tests/AIWorldSmoke
```

This exercises fake source/backend lifecycle, the embedded tool schema, validated dispatch and mocked dialogue without a live Hub or GPU. See [Unity API](../Unity.AIWorld/API.ja.md), [StereoKit demo](../StereoKit.AIWorld/README.md), and [release checklist](../../docs/V035-RELEASE-CHECK.md) for live acceptance. Do not infer hardware or Unity compilation results from CPU tests.
