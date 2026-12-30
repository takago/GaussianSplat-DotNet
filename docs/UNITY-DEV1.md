# Unity animation preview — v0.2.5-dev1

Baseline: v0.2.4. Desktop Unity 6 URP, initially Linux / Vulkan. This preview adds a separate backend and a GLB-only .NET Standard 2.1 build of shared Core sources. The existing .NET 10 Core and StereoKit APIs, Viewer, shaders and release workflow stay intact. No Unity or Android runtime result is claimed until tested.

## Setup

1. Create a new **Universal 3D (URP)** project with Unity 6000.7. Use the .NET Standard 2.1 compatibility level. A perspective camera and Vulkan are recommended on Linux. Linear color space is recommended.
2. In Window > Package Manager, install package `com.unity.nuget.newtonsoft-json` (3.2.2 recommended; use Add package by name). The installer checks the manifest. Close Unity before copying assets. Do not import another Newtonsoft.Json DLL or the .NET 10 GaussianSplat.Core DLL.
3. From the GaussianSplat-DotNet checkout, run the following with the .NET 10 SDK:

```sh
dotnet run -c Release --project tests/UnityCoreParity -- samples/GLB
bash samples/Unity.Animation/install.sh /absolute/path/to/UnityProject
```

The installer builds the compatibility DLL, copies only project-owned assets to `Assets/GaussianSplatDotNet` and the five GLB fixtures to `Assets/StreamingAssets/GaussianSplatDotNet`. It does not edit project settings, manifest, existing scenes or assets. Close Unity first. It refuses an existing destination; for updates, back up the project, remove the two dedicated folders and their `.meta` files, and install again. Keep existing scenes backed up, since regenerating `.meta` files may change script GUIDs. For development update, prefer replacing source/DLL files in place while preserving their `.meta` files after review.

4. Open the project, wait for imports, then choose **GaussianSplat > Samples > Robot animation** and press Play. This creates an unsaved sample scene after offering to save the current scene. Try Torus animation, Magic circle animation, Nembutsu animation, Static torus or Open local Gaussian GLB. View the Game window; Play/Pause, Restart, clip choice (if multiple), seek, Loop and speed are provided. Check Console for counts and duration. Save the scene if desired.

## Library usage

`GaussianSplatPlayer` is a normal MonoBehaviour. Add it to an empty GameObject, assign the URP shader and set the path to a trusted `.glb` file (absolute or relative to StreamingAssets on desktop). The sample UI is separate. Transform the GameObject normally. Loading runs synchronously on the main thread in this first preview.

```csharp
using GaussianSplat.Unity;
using UnityEngine;

public class AnimationExample : MonoBehaviour
{
    public GaussianSplatPlayer player;
    public void RestartAnimation()
    {
        player.SelectClip(0);
        player.Seek(0);
        player.Play();
    }
}
```

`Load(path)`, `Unload()`, `SelectClip`, `Play`, `Pause`, `Seek`, `Count`, `SourceCount`, `ClipCount`, `ClipName`, `Duration`, `TimeSeconds`, `IsPlaying` and `IsLoaded` are exposed. Call them on Unity's main thread while the component is enabled in Play mode. Clip -1 means rest pose. Load chooses the first clip if present and replaces the old instance only after preparation succeeds. Use a dedicated GameObject. No `Animator` controller or glTF mesh importer is required.

## Architecture

- `src/GaussianSplat.Unity.Core`: linked source build of GaussianModel, ModelNormalization, GltfLoader, GltfScene/GltfPlayer and DepthSorter; `.NET Standard 2.1` / modern SDK. It intentionally does **not** include the whole Core, `GaussianModel.Load`, SPZ/PLY/SPLAT loaders, RemoteClient or adaptive selection. The shared GLB reader uses a small Newtonsoft.Json DOM adapter only in this build; desktop uses System.Text.Json. Newtonsoft accepts some nonstandard JSON syntax; this preview is for trusted local fixtures, not arbitrary remote/untrusted inputs. Do not mix the compatibility assembly with the full Core assembly in a Unity project. The NuGet reference is used for compilation/tests; Unity supplies its own Newtonsoft DLL (13.x assembly identity), not the NuGet copy.
- `src/GaussianSplat.Unity`: runtime component and URP shader. Static Gaussian data texture: three covariance axis vectors (center packed in alpha) plus RGBA. Node palette: four RGBAFloat pixels per node. Immutable quad vertices, updated sorted indices per camera. `GltfPlayer` evaluates standard node TRS including STEP, LINEAR and CUBICSPLINE. No per-frame full Gaussian upload. The shader applies the node palette then mirrors Z once for Unity coordinates, then uses Unity object and per-eye view/projection matrices. CPU sorting uses the same reflection and host transform, in world space, stable back-to-front radial distance. C = J A A^T J^T, Cholesky ellipse and straight-alpha blending. All GPU assets are owned and destroyed by the backend. CPU order is common for both eyes in single-pass XR; stereo macros included but XR has not been validated. Transparent renderers are not globally sorted across objects.
- `samples/Unity.Animation`: installer, sample scene menu and optional playback UI. No Unity project is embedded; use an existing URP project.

## Limits

Uncompressed KHR_gaussian_splatting ellipse GLB, SH0 display, node TRS only; ordinary triangle GLB, skin/morph, compressed extensions and 4DGS sequences are not supported. Local GLB input only (trusted self-contained models recommended). Default 50k retained, upper cap 300k; uniform sample, not adaptive quality. No compute shader, no GPU sort, no dynamic selection, no Hub or TextTo3D yet. Uses RGBAFloat, 32-bit indices, shader model 4.5 features. Unity URP Forward path and perspective are initial targets; HDRP, Built-in, orthographic and deferred unverified. Quest/IL2CPP/Android StreamingAssets, per-eye order and XR performance are deferred. This is an additive dev patch, not a release; existing package/version metadata remains v0.2.4.

## Verification checklist

- `dotnet run -c Release --project tests/UnityCoreParity -- samples/GLB`: compare existing and compatibility loaders, model counts/attributes, node transforms, bounds, clip metadata and depth order on all five fixtures; reject invalid header. The test does not run Unity or the shader.
- `make release-check` and `make build`: existing StereoKit regression; run on the normal SDK/SPZ environment.
- Unity: inspect Console for compile/shader errors and confirm the Game view draws. Robot (6,000 source splats, 2 s) waves; torus (5,000, 4 s) spins/bobs/scales; two magic-circle clips loop (12 s). Static torus is stationary. Compare against StereoKit at matched camera/radius where possible. Use Pause, Restart, seek and loop toggle. Move/rotate/scale the GameObject; confirm expected orientation and no stale culling bounds. Disable/re-enable, reload another model, exit and reenter Play; verify no errors or increasing owned objects in Profiler. Test opaque occlusion and transparent overlap. Record Unity version, URP version, graphics API, FPS/CPU/GPU ms and Console errors; do not infer Quest performance.
- For troubleshooting, ensure URP is assigned in Graphics/Quality, confirm Newtonsoft package resolved and the compatibility DLL is imported, do not import the .NET 10 Core DLL, check shader compiler log and RGBAFloat support. Verify source GLB exists and uses supported extension. A pink material indicates shader/pipeline error, not a loader pass.

References: Unity 6000.7 [API compatibility](https://docs.unity.com/en-us/engine/6000.7/manual/programming-environment/overview-of-dot-net-in-unity/dotnet-profile-support), [stereo rendering](https://docs.unity.com/en-us/engine/6000.7/manual/xr/graphics/stereo-rendering/single-pass-stereo-rendering); [existing sample GLB](../samples/GLB/README.md). Original project MIT license and third-party attribution apply.
