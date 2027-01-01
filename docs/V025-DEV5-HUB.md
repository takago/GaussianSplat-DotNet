# v0.2.5-dev4 / dev5: Unity Hub and generation development

> Historical release documentation. For the current Hub v0.7.10+ contract and profile setup, see [Hub setup](../samples/README.md#hub-setup--hubの接続設定). Do not use the legacy content-signature settings below with the current client.

Base: v0.2.4 plus dev1, dev2, dev3. No version bump/release, no Hub server change.
Object/GLB animation only for the Unity remote samples. Scene dynamic selection,
XR/IL2CPP, multi-view optimization and UPM distribution are deferred.

- `RemoteClient`, `RemoteManifest`, `ServerProfile`, `HubGeneration` and `HubObjects`
  shared by .NET 10 and the Unity .NET Standard 2.1 compatibility assembly.
- Unity requires pinned ES256 signing key and TLS validation. BouncyCastle 2.7.0
  handles P-256 public-key import and raw 64-byte ES256 verification; desktop
  retains its platform ECDsa. Both verify signed payload vs envelope, bounded
  responses and SHA-256 assets. Unity JSON facade rejects duplicates; no profile
  persistence/serialization is needed in Unity. Store credentials only at runtime.
- A local verified cache is not protected from a malicious local OS account.
  Keep cache and PEM in trusted private directories; remote assets are rehashed.
- Shared generation API submits one form request, supports text and Idol image
  multipart, and polls the existing job. No automatic application retries; a
  cancelled wait is not cancellation of the server job. Unknown submission result
  requires checking Hub history. Generator discovery is refreshed before submitting.
- Unity create/replace uses the same asynchronous decoder, signed source count
  check before GPU install; current model remains until successful install.
- GPU upload and image capture/encode occur on main thread. No guarantee of zero
  frame drops. Transparent inter-model and multi-view sorting limitations remain.
- Camera sample only sends an explicit snapshot, with file fallback. No direct
  provider calls. No native camera support is claimed in StereoKit sample.

## Local validation before live tests

```bash
python3 tools/check-unity-install.py
dotnet run -c Release --project tests/RemoteSmoke
dotnet run -c Release --project tests/UnityHubSmoke
bash samples/build-examples.sh
```

UnityHubSmoke uses a Python server ES256 fixture and fake HTTP with a .NET-generated
signature, download/cache rehash, corruption, redirect, envelope tamper, duplicate
JSON, unsigned rejection, text and image POSTs, resume and wrong-result rejection.
It tests the compatibility assembly under .NET, not Unity Mono/IL2CPP.

## Live desktop validation

1. Close Unity. Update existing project with the installer; check duplicate DLLs
   and Unity console (BouncyCastle, ZstdSharp, Unsafe, Newtonsoft.Json). Confirm
   the five existing GLB samples and a local Idol SPZ still work.
2. Set `GS_HUB_URL`, `GS_HUB_PUBLIC_KEY`, `GS_API_KEY` from the trusted server.
   Start Unity directly from that shell if Hub launch does not inherit environment.
   Use HTTPS; explicitly allowed loopback HTTP over trusted SSH tunnel is the
   sample's development alternative. Never trust a key fetched from an untrusted server.
3. Hub Objects: search, show a signed SPZ, replace with animated GLB, cancel a load.
   Compare decoded source count to manifest. Try a wrong PEM; it must reject.
4. Text to 3D: select actual available gaussianart-animated; submit a small prompt,
   note UUID; cancel local wait, resume same UUID, see looped animation. Check no
   duplicate jobs. Repeat with Idol text if image service is configured.
5. Camera to 3D: choose actual Idol service, start camera, capture and submit once,
   verify SPZ appears. Test JPEG/PNG fallback. Remove object, stop camera, leave Play.
6. For StereoKit: existing TextTo3D sample and CameraTo3D with a local photo.

Patch-creation environment: no .NET SDK, Unity runtime, camera or live Hub. Do
not treat installer mock, XML parsing, or Git patch checks as actual builds.
