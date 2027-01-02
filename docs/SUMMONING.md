# Gaussian Summoning

The bundled `summoning-circle-flat.glb` (coplanar centers, animated rotation) rotates while a verified Object loads. Once loaded,
the Object rises through a fixed world-space plane for 3 seconds. The circle
fades for 0.7 seconds, then the Object resumes normal display and its own GLB
animation. Replay uses the loaded Object, not a new generation request.
No separate particle system or magic-circle service is required.

## Unity 6 URP

Install the UPM package (maintainer: the local Git URL printed by `publish.sh
prepare`; public release: `https://github.com/takago/GaussianSplat-DotNet.git#upm-v0.3.3`).
Import only the matching Examples sample. Choose **GaussianSplat > Samples >
Gaussian Summoning**, then Play. First click **Summon bundled robot (no Hub)**.
For remote content, configure **GaussianSplat > Hub Settings**, then Search Hub
Objects and click a result. Replay displayed Object repeats the effect.
Use the **Text** or **Image** tab, refresh generators, select a service and model,
enter an Object name and prompt or local JPEG/PNG path, then explicitly press
Generate & summon. The circle rotates while the job runs. The image is sent only
on submission. No direct LLM credentials are used. The Job UUID can be copied
and resumed on the same Hub, without a second POST. Cancel stops the local wait,
not the server job. If submission is ambiguous, inspect Hub history before retry.

The sample uses the saved profile for the entire component lifetime. Configure
quality and timing on the sample component before entering Play. The final
Object is a normal GaussianSplatPlayer GameObject, usable with ordinary Transform.

## StereoKit desktop (Linux simulator or PC OpenXR)

From the repository root, compile the matching shader:

```sh
make build
ASSETS="$PWD/samples/StereoKit.Viewer/bin/Release/net10.0/Assets"
CIRCLE="$PWD/samples/GLB/summoning-circle-flat.glb"
dotnet run -c Release --project samples/StereoKit.Summoning -- \
    local samples/GLB/robot-animated.glb "$CIRCLE" "$ASSETS" 50000
```

Add `--xr` for PC OpenXR. For the Hub route, set the usual GS_HUB_URL,
GS_API_KEY (read privately) and trusted CA as needed.
Use `samples/StereoKit.Hub -- list object` to obtain a real UUID, then run:

```sh
dotnet run -c Release --project samples/StereoKit.Summoning -- \
    hub YOUR_OBJECT_UUID "$CIRCLE" "$ASSETS" 50000
```

List actual service UUIDs and model names first:

```sh
dotnet run -c Release --project samples/StereoKit.TextTo3D -- list
```

To generate and summon (replace SERVICE_UUID with the selected service's UUID):

```sh
dotnet run -c Release --project samples/StereoKit.Summoning -- \
    text SERVICE_UUID idol "Red dragon" "A small red dragon" "$CIRCLE" "$ASSETS" 50000

dotnet run -c Release --project samples/StereoKit.Summoning -- \
    image SERVICE_UUID "Photo Object" /path/to/photo.png "$CIRCLE" "$ASSETS" 50000

dotnet run -c Release --project samples/StereoKit.Summoning -- \
    resume JOB_UUID "$CIRCLE" "$ASSETS" 50000
```

For text, select an available Object generator such as `idol`,
`gaussianart-static` or `gaussianart-animated` as returned by discovery.
Image requires Idol. Generation is explicitly requested once; cancellation
stops local waiting, not the server job. Copy the job ID for resume.
Replay repeats the animation; normal hand grabbing is enabled after completion.
The new sample is a desktop executable, not integrated into the Quest Viewer APK.

## Reusable API

Both backends accept `SetAppearance(new GaussianAppearance(opacity, plane))`,
where `plane` is an optional System.Numerics.Vector4 in world coordinates and
`dot(normal, position) + d >= 0` is retained. Use `GaussianAppearance.Normal`
to restore original rendering. On Unity it may be set before model loading.
`GaussianSummoning.Evaluate(seconds,minY,maxY)` supplies rise offset, circle
opacity, clipping and completion. Bounds are Y-up initial-pose model bounds.

The shader evaluates a plane at the conditional mean of the 3D Gaussian given
its projected 2D position (first-order projection). This is a footprint-level
approximation, not exact clipping of a 3D volumetric Gaussian or a mesh.
Very large splats, projection guards and intersecting transparent models may
show artifacts. Default appearance adds a varying and uniform-controlled work;
compare frame timings and rendering before/after. The dynamic Scene API itself
is not extended in this preview; the effect is for fixed Objects and GLB.

### Hub prompt refinement

Text-to-image-to-3DGS requests omit `refine_prompt`. With Hub v0.7.7 or later, the Hub automatically refines when a Hub LLM is assigned; older Hubs keep their existing default. No extra client UI or credentials are needed. Direct image uploads and GaussianArt are unchanged. For explicit refinement comparisons use Hub WebUI or REST.
