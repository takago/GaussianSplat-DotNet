# v0.2.5-dev6 generation usability

Based on dev5; no Hub changes, no new dependencies, no version bump.
The Unity ImageTo3D and TextTo3D samples share their existing MonoBehaviour.
`FormerlySerializedAs("cameraMode")` and unchanged installed source filenames keep
existing scene references and .meta GUIDs. StereoKit's folder/project name changes
from CameraTo3D to ImageTo3D; update scripts accordingly.

## Hub compatibility

0.7.1 expires consolidated discovery after 60 seconds and may omit those models.
`DiscoverAsync` reads registered service states, tests stale/unavailable services
with at most four concurrent probes, then reads the current choices. An offline
service can be listed without a model; the sample does not invent capabilities.
`ResolveAsync` checks the selected service before submission if stale/unavailable.
The test endpoint is HTTP 200, job submission is HTTP 202. No background polling
or automatic new job retry. A failed request may have been accepted; inspect
Hub job history before attempting a new submission. Hub v0.7.2 should preserve
registered capabilities separately from availability; this client-side workaround
is not a server-side fix. Signature, hash and TLS rules are unchanged.

The examples opt into `MakeName` with local timestamp `yyyyMMdd_HHmmss_fff`.
Timestamp alone cannot guarantee uniqueness across different processes or machines.
The Core Submit APIs use the exact supplied names. Job failure exposes the job
UUID and bounded machine error code, not arbitrary provider error bodies.

## Regression / live checks

```bash
python3 tools/check-unity-install.py
dotnet run -c Release --project tests/UnityHubSmoke
dotnet run -c Release --project tests/RemoteSmoke
bash samples/build-examples.sh
```

- Close Unity and run `bash samples/Unity.Animation/install.sh --update PROJECT`.
- Start Unity with the same Hub environment. Open Image to 3D (Hub) and Play.
  Leave Hub untested for more than 60 seconds; list/refresh must not require WebUI.
- Select Idol, wait more than 60 seconds, select or capture a still image,
  confirm its preview, then Generate. Ensure the final name has one timestamp,
  the job UUID is shown, and the object appears. Repeat with same base name.
- Stop camera, browse an existing JPEG/PNG. Try file path entry too.
- Disable timestamp and intentionally reuse a name only if desired; verify
  `duplicate_content_name` appears (or inspect an existing failed job by UUID).
- TextTo3D: test static and animated GaussianArt, then Idol if image role configured.
- Confirm previously installed Hub browsing and GLB animation still work.

Browse uses Editor-only API; standalone path entry is supported instead. Preview
uses Unity's image decoder on the main thread; select trusted local images only.
Scene dynamic selection, multi-view, XR and UPM release remain deferred.
