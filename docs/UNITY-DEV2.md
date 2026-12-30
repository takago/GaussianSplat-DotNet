# Unity authoring and dynamic GLB load — v0.2.5-dev2

Base: v0.2.5-dev1, tested by the developer on Linux Unity 6000.7 (GLB animation and all five Core parity fixtures passed). Existing StereoKit algorithms and Core compatibility DLL sources are unchanged. This dev patch does not publish a release or alter the version metadata.

## Update an existing Unity project

Close Unity before installing. From the patched repository root:

```bash
dotnet run -c Release --project tests/UnityCoreParity -- samples/GLB
bash samples/Unity.Animation/install.sh --update "$HOME/Downloads/GaussianSplatUnityTest"
unity open "$HOME/Downloads/GaussianSplatUnityTest"
```

For a new Universal 3D URP project install Newtonsoft.Json as described in [dev1](UNITY-DEV1.md), then omit `--update`. The explicit update backs up the two installed folders outside Assets, replaces only distributed code/DLL/shader files and adds new files in place; existing `.meta` files and GLBs are not removed or overwritten. Review the printed backup location. User edits to distributed files are replaced, so merge them from the backup if needed. Do not update with the Editor open. No project settings or scenes are overwritten.

## Authoring workflow

- Use **GameObject > Gaussian Splat > Gaussian Object** or add **Gaussian Splat Player** to an empty GameObject.
- In the Inspector choose a local GLB via Browse or the Project object picker. The actual model is an ordinary file, not a converted/proprietary Unity mesh asset. Files under `Assets/StreamingAssets` are stored as relative paths; absolute paths are machine-local. Put distributable GLBs in StreamingAssets (desktop build); selecting a file elsewhere does not copy or package it.
- `Preview In Editor` shows the first clip's time-zero pose (or rest pose for a static GLB). Scene view can orbit and manipulate the ordinary Transform. A settings change reloads once; `Refresh preview` rereads a changed file. Preview is not continuous animation. `Load On Enable` and `Play On Load` control runtime startup. Disable preview if editing very large models.
- Save, duplicate, or create a prefab from the parent GameObject; temporary preview children and GPU assets have HideAndDontSave and are not intended to serialize. Prefab assets and Prefab Mode are deliberately excluded from preview; instances in normal loaded scenes are supported by design. Verify save/reopen and prefab instance behavior in the Editor before relying on it.
- `ExecuteAlways` is limited to authoring lifecycle; runtime actions check `Application.IsPlaying(gameObject)`. An editor-only driver refreshes every 0.35 s, cleans up before assembly reload and play transitions, and handles disabled domain/scene reload. Preview decode/upload is synchronous once on a settings change. All Unity API calls are on the main thread. No permanent preview mesh/material assets are written.

## Runtime C# API

`await GaussianSplatPlayer.CreateAsync(path, shader, parent, cancellationToken)` creates an ordinary child GameObject; it is destroyed on failed creation. Pass a serialized shader reference to ensure inclusion in a standalone build. `await existing.LoadAsync(path, cancellationToken)` replaces only after successful decode and GPU construction; existing models continue playing during worker preparation. `Load(path)` remains available for small synchronous loads. The latest async request wins; `CancelLoad`, `Unload`, disable and destroy invalidate outstanding work. Cancel does not abort a parser already processing a file; that decode may finish on its worker but cannot install a cancelled result. A per-component gate serializes async CPU preparation. GPU creation and data upload still happen in one main-thread step and can cause a frame hitch. `IsLoading`, `LoadedPath`, `LastError` expose status. Replacement does not change serialized `modelPath` (the startup file). No direct network access. Local, trusted uncompressed Gaussian GLB/SH0/node TRS only, as in dev1. No Android StreamingAssets, SPZ, Hub or XR validation yet.

See [Unity.Simple](../samples/Unity.Simple/README.md) for direct API usage and the button-based runtime load test; [StereoKit.Simple](../samples/StereoKit.Simple/README.md) is a separate small C# example using the existing library API directly, with static SPZ/PLY/SPLAT and animated GLB.

## Verification checklist (to run on a real Unity installation)

1. Open Robot animation sample; before Play the robot is visible in Scene and Game views. Orbit, move, rotate and non-uniformly scale the parent. Switch the GLB in Inspector, toggle Preview, disable/re-enable, duplicate and undo. No continuously running animation in edit mode. Failed/missing GLB shows an error once; select a valid file or click Refresh.
2. Save the scene and inspect it for no saved `GaussianSplat (preview)` child or generated mesh/material references. Reopen, duplicate prefab instances, check preview after recompilation. Test Prefab Mode: no generated child. In Play, animation starts. Stop and restart (including with domain/scene reload disabled); no duplicate objects or retained textures in Profiler.
3. Choose Runtime load (C#), press Play, add left robot, then right magic circle. Replace right with torus while robot keeps playing. Remove both; repeat. Cancel during a sufficiently large local GLB load. Try a wrong/missing GLB with `LoadAsync` and confirm the previous model is retained. Destroy/disable while loading and confirm no stale installation. Watch main-thread GPU upload duration and memory. Multiple overlapping transparent models are not globally sorted.
4. Run `bash samples/build-examples.sh` and `make build`, then run StereoKit.Simple with robot and a static model. Existing Viewer and Quest app should remain unchanged; no claim of new XR verification.
5. Run `python3 tests/UnityCoreParity/check-projection.py` (math oracle) and `python3 tools/check-unity-install.py` (mock SDK installer path/GUID test). These do not compile Unity scripts or execute shaders.

Next: shared Core SPZ/PLY/SPLAT compatibility, adaptive selection, Hub REST/signature verification and multiview testing. Device-specific XR/space display integration and UPM packaging are later work.
