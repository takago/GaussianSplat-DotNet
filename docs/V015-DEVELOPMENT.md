# v0.1.5 integrated implementation

Base: 9ee25be87b91946ab14a24bb18e0393aa6c51213 (v0.1.4). The ordinary Linux/Quest viewer, AndroidXrProcess, shader, legacy QuestLivePreview and offline ScreenAreaSelector are deliberately unchanged. GrabMath and ModelGrab move unchanged in behavior to shared libraries and the ordinary viewer uses the same classes. The new general path is opt-in, rather than risking the device-verified reference path.

## Architecture and API

`DynamicGaussianSource` owns a full compact eligible CPU array (SPLAT/PLY, rejects input count > 2,097,152 rather than silently sampling). Normalization is computed once; IDs index that immutable original-coordinate source; selected render subsets receive the fixed normalization and are not the original record IDs of the legacy offline CLI. PLY low-alpha filtering is unchanged. `PerspectiveView` carries world-to-eye matrix, frustum tangents, viewport and clipping distances. `ProjectedAreaSelector` computes the quotient Jacobian of each axis using model-to-world * view * projection, in pixel space, then covariance area, overlap, eigenvalue guard (20% of short edge), retention and cost penalty. Stereo uses max per-eye score and mean normalized quad area penalty. No spatial grid or per-eye GPU copies. Existing shader and sort remain unchanged.

`DynamicGaussianRenderer` owns one selection/staging worker, updates GPU only on the host frame thread and waits for outstanding work before teardown. Quality and dimension changes invalidate stale results; model/head motion is sampled on the selection interval (5 cm / 2.5 degrees, or model matrix change). While moving, a previous snapshot may be drawn until a new result arrives. Empty results keep the last valid frame within the current budget (fix3). Fixed mode freezes selection except explicit setting changes. The host must not mutate the source or issue calls concurrently. `Draw()` uses the transform supplied in the last `Update`.

```csharp
// CPU-only; can load off-thread before constructing the renderer.
var source = DynamicGaussianSource.Load("room.splat");
var quality = new DynamicQuality(Budget: 50000);
// After host SK.Initialize; construct on frame thread.
using var engine = new DynamicGaussianRenderer(source, shader, quality);
var camera = new DynamicCamera();
// In host SK.Step callback, after valid dimensions:
var views = camera.Capture(isXr, width, height, desktopFov: 60);
engine.Update(modelToWorld, views);
engine.Draw();
// Inspect engine.Statistics; dispose before host SK.Shutdown.
```

Host controls actual projection and clip range; the example assumes a 60-degree vertical desktop perspective and .05..200 world-space depth. External applications may provide their own validated `PerspectiveView[]`. `DynamicCamera` queries existing OpenXR handles/time and uses `xrLocateViews` (primary stereo) with 64-bit ABI size guards and valid pose flags. CameraRoot is applied to native eye poses. If unavailable or invalid, uses head approximation. Native XR capture is an experimental path; compare with `CAMERA=head`. See StereoKit Backend.OpenXR and Renderer.SetFOV docs and Khronos xrLocateViews documentation. No new native library or session creation. The UI uses one shared renderer instance and separate panels. Settings use atomic same-directory replacement and schema version 1. Budget capacity fixed until reload, render scale until restart; no automatic quality adaptation.

## Known limitations and decisions

- Original 3DGS PLY/SPLAT only; GLB/static or animated continues via ordinary viewer. No SPZ/SOG, new shader or advanced LOD.
- Uniform normalization, Scene mode fitted coordinates, no calibrated metric or automatic reference alignment. Use legacy train preview to reproduce reference views. Buttons/sliders for dynamic transforms; the existing hand-grab math and input handler are reused in dynamic Object mode on Quest.
- Actual GPU per-eye view/projection may differ from sampled OpenXR view at predicted time. Per-eye dimensions and CameraRoot mapping need verification on device; head fallback is not exact stereo. Shared head-based transparency sort remains approximate.
- Model switching cancels/waits workers before replacement. StereoKit managed asset wrappers retain their existing GC-based lifetime; repeated load memory and long-term thermal behavior need measurement. CPU source limit is not a promise that every file fits Quest memory.
- Full scan per request and two-eye calculation may cost more than v0.1.4; no new performance claim. Use the documented head/stereo comparisons before changing defaults. UI and settings write are sample-level and not part of host-required engine API.
- No changes to remote repository; release after local build and tests. In this preparation environment .NET SDK and XR devices are unavailable. Python mathematical tests and mock adb do not substitute for a C# build or real rendering.


### RC1 fix3: intermittent blank views

The legacy train preview kept its last valid GPU frame on empty selection. The
first generic renderer instead set its displayed ID list to empty. Restore the
legacy continuity behavior for the same loaded model, unless the previous count
exceeds the new budget. The current shader/camera still clips off-screen geometry;
this is not a guarantee that the old subset covers a new viewpoint. A large
relative turn (12 degrees) or translation (0.20 m) can bypass the regular request
interval after 0.2 s; explicit refreshes bypass it immediately. The worker remains
single-flight, and GPU updates remain on the frame thread. No shader or XR lifecycle
change. Log `eligible`, `empty_results`, `holding_previous`, `pending_age_ms`, and
`view_error_deg` to distinguish empty selection from delayed coverage. Compare head
and stereo modes; if the scene is still blank with N>0 and low view error, investigate
projection/culling mismatch rather than assuming selection latency. Actual frame
continuity, build and device performance remain to be verified.

### RC1 fix4: restore the legacy selection option

Quest user comparison: `quest-live` was responsive but tilted 90 degrees; both
new `head` and `stereo` modes exhibited black areas and long delays. This is a
reported observation, not a measured benchmark or a confirmed root cause.
Default Quest `quest-dynamic` to `CAMERA=reference` (matching sidecar required
for the legacy selector; otherwise fall back to head). `head` and `stereo`
remain explicit experimental comparison modes. The Linux default is unchanged.
The CPU source now retains original coordinates, and only selected geometry is
normalized for drawing; projected mode composes the same normalization into
its projection matrix. Legacy selection maps the current head pose through the
inverse complete source-to-world transform, uses the first captured camera's
intrinsics and the original 0.2..200 source-unit depth range, and calls the
unchanged ScreenAreaSelector. Restore 0.1 source-unit / 5-degree thresholds and
normal selection interval; initial selection has no temporal margin/retention.
The generic renderer still differs from quest-live in GPU/model placement, UI,
source ID compaction, initial async loading and settings, so performance parity
is not assumed. Scene roll +/-90 rotates about the current eye, preserving the
source eye position and forward axis. No changes to quest-live, shaders, XR
lifecycle or offline parity selector. Build and device verification required.
