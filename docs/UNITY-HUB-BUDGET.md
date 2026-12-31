# Hub sample load quality / Unityのガウシアン数設定

Hub Objects, Text to 3D and Image to 3D have the same load quality controls.
Select Auto, Full, Ultra, High, Balanced, Fast or Custom. Custom accepts 1 to
1,048,576 Gaussians. The value is a maximum, not a guaranteed count. Static
SPZ/PLY/SPLAT uses adaptive selection, animated GLB uses uniform sampling.
Full rejects models that cannot fit. Auto is 200k on desktop, 50k on Android
(provisional, not verified XR tuning). Large budgets increase memory and frame cost.

The catalogue shows source counts. The displayed model shows retained/source counts.
After changing quality, click **Reload displayed Object** to load the current
Object again using the same Hub and content UUID. This verifies the current
manifest and bytes (a valid cache may be reused); it does not submit a generation
job. A failed replacement keeps the previous model. The model's animation restarts
when a replacement succeeds. The separate Search / refresh Objects button refreshes
only the catalogue. During generation/loads the controls are disabled.

Custom Hub C# overloads (Unity main thread):

```csharp
using var hub = GaussianHubClient.FromSettings();
var model = await hub.CreateAsync(objectId, shader, GaussianObjectQuality.Custom, 300000);
await hub.LoadAsync(model, objectId, GaussianObjectQuality.High, 50000);
```

The original overloads remain available. In High, the custom number is ignored.
The underlying transport, signature policy, hash checks and generation API are unchanged.
