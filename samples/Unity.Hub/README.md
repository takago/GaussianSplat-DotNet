# Unity.Hub

From a trusted HTTPS Hub v0.7.1, search Objects, verify ES256 and SHA-256,
cache verified bytes, and load SPZ/GLB without stopping Unity. Scene rendering is not included.

Install/update with `samples/Unity.Animation/install.sh --update /path/to/UnityProject`.
Use the same environment as the StereoKit samples (`GS_HUB_URL`, `GS_HUB_PUBLIC_KEY`,
`GS_API_KEY`, optional `GS_HUB_CACHE`), obtained via trusted channels. TLS validation defaults to ON; a pinned P-256 key is required. Only explicitly enabled loopback HTTP is allowed
by the environment helper (e.g. SSH tunnel). Use a private cache; never embed the
administrator key in Assets, a scene, prefab, or distributed application.

In Unity: GaussianSplat > Samples > Hub Objects, then Play, Search Objects, click a
result. The displayed model is replaced only after the new model is verified/decoded.

C# (Unity main thread, runtime):

```csharp
using var hub = GaussianHubClient.FromEnvironment();
var model = await hub.CreateAsync(objectId, gaussianShader);
model.transform.position = new UnityEngine.Vector3(0, 0, 1);
```

For an existing component: `await hub.LoadAsync(model, objectId);`. A remote-created
component disables automatic local reload on re-enable; call the verified Hub load again.
For application code use a caller-provided `ServerProfile` and private cache path,
not serialized credentials. `RemoteClient` / `HubObjects` / `HubGeneration` are
shared with .NET 10/StereoKit. Unity compiles them into its compatibility assembly.
Unity requires a signed manifest and defaults to TLS validation. For a controlled
local development network with self-signed HTTPS only, set `GS_HUB_VERIFY_TLS=0`
before starting Unity (or set `VerifyTls = false` in a caller-provided profile).
This permits server impersonation/API key interception; use a trusted CA normally.
ES256 and SHA-256 checks remain required. Unity uses BouncyCastle 2.7.0 for
managed ES256 instead of platform-specific ECDsa. Desktop live networking and rendering have been exercised during development; verify your own trust store. IL2CPP and Unity Quest are not verified. The compatibility smoke
test uses fake HTTP and the actual Python-signed fixture on .NET:

```bash
dotnet run -c Release --project tests/UnityHubSmoke
```
