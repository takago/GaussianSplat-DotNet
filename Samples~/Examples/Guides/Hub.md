# Unity.Hub

From a trusted HTTPS Hub, search Objects, apply the signature policy and verify SHA-256,
cache verified bytes, and load SPZ/GLB without stopping Unity. Scene rendering is not included.

Install the versioned Git UPM package or update the source installation with
`samples/Unity.Animation/install.sh --update /path/to/UnityProject`.
Use GaussianSplat > Hub Settings to add, test and save a Hub. The environment
(`GS_HUB_URL`, `GS_API_KEY`, optional `GS_HUB_SIGNATURE`, `GS_HUB_PUBLIC_KEY`
and `GS_HUB_CACHE`) is still available when no profiles are saved.
TLS validation defaults to ON. An unsigned Hub needs no signing key;
a signed manifest needs a trusted key unless signature checks are explicitly disabled.
Only explicitly enabled loopback HTTP is allowed
by the environment helper (e.g. SSH tunnel). Use a private cache; never embed the
administrator key in Assets, a scene, prefab, or distributed application.

In Unity: GaussianSplat > Samples > Hub Objects, then Play, Search Objects, click a
result. The displayed model is replaced only after the new model is verified/decoded.

C# (Unity main thread, runtime):

```csharp
using var hub = GaussianHubClient.FromSettings();
var model = await hub.CreateAsync(objectId, gaussianShader);
model.transform.position = new UnityEngine.Vector3(0, 0, 1);
```

For an existing component: `await hub.LoadAsync(model, objectId);`. A remote-created
component disables automatic local reload on re-enable; call the verified Hub load again.
For application code use a caller-provided `ServerProfile` and private cache path,
not serialized credentials. `RemoteClient` / `HubObjects` / `HubGeneration` are
shared with .NET 10/StereoKit. Unity compiles them into its compatibility assembly.
Unity supports Required, Optional and Disabled and defaults to TLS validation. For a controlled
local development network with self-signed HTTPS only, set `GS_HUB_VERIFY_TLS=0`
before starting Unity (or set `VerifyTls = false` in a caller-provided profile).
This permits server impersonation/API key interception; use a trusted CA normally.
ES256 follows the signature policy; SHA-256 is always checked. Unity uses BouncyCastle 2.7.0 for
managed ES256 instead of platform-specific ECDsa. Desktop live networking and rendering have been exercised during development; verify your own trust store. IL2CPP and Unity Quest are not verified. The compatibility smoke
test uses fake HTTP and the actual Python-signed fixture on .NET:

```bash
dotnet run -c Release --project tests/UnityHubSmoke
```
