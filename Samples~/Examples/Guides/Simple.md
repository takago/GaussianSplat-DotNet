# Unity.Simple / C#から動的に読み込む

Install/update the Unity 6 URP example with `samples/Unity.Animation/install.sh`.
Choose **GaussianSplat > Samples > Runtime load (C#)** and press Play.
Read [GaussianSimpleExample.cs](Runtime/GaussianSimpleExample.cs) for the small application.
The sample uses the ordinary Unity GameObject lifecycle and the library API directly.
For an even shorter complete MonoBehaviour, see [GaussianQuickStart.cs](Runtime/GaussianQuickStart.cs).
Attach it to an empty GameObject, assign the Gaussian shader and enter Play mode.

Minimal code inside an async main-thread method (assign `shader` in the Inspector):

```csharp
using GaussianSplat.Unity;
using UnityEngine;

// relative to StreamingAssets (or an absolute path on desktop)
var model = await GaussianSplatPlayer.CreateAsync(
    "GaussianSplatDotNet/robot-animated.glb", shader);
model.transform.position = new Vector3(0, 0, 1);
model.Play();
// Replace only this model; other models continue playing.
await model.LoadAsync("GaussianSplatDotNet/magic-circle.glb");
// Later: release all owned resources.
Destroy(model.gameObject);
```

API calls run on the Unity main thread. Catch exceptions/cancellation in the caller.
Use a lifetime CancellationToken if the caller can be destroyed during a load. `CreateAsync`
cleans up a failed creation. `LoadAsync` retains the previous model on failure or cancellation;
`Unload()` cancels and releases it. CPU GLB decoding is asynchronous; GPU upload is still a
single main-thread operation and can hitch on large files. For remote models use the verified [Hub API](../Unity.Hub/README.md), not arbitrary URL loads.
Each component sorts its own splats per camera; overlapping transparent models are not globally sorted.

The same `CreateAsync` and `LoadAsync` calls also accept `.spz`, `.ply` and `.splat`. For quality presets and source conventions see [Unity.Object](../Unity.Object/README.md).
