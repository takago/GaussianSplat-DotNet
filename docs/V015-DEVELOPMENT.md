# v0.1.5 integrated implementation

Base: 9ee25be87b91946ab14a24bb18e0393aa6c51213 (v0.1.4). The ordinary Linux/Quest viewer, AndroidXrProcess, shader, legacy QuestLivePreview and offline ScreenAreaSelector defaults are deliberately preserved. GrabMath and ModelGrab move unchanged in behavior to shared libraries and the ordinary viewer uses the same classes. The new general path is opt-in, rather than risking the device-verified reference path.

## Architecture and API

`DynamicGaussianSource` owns a full compact eligible CPU array (SPLAT/PLY, rejects input count > 2,097,152 rather than silently sampling). Normalization is computed once; IDs index that immutable original-coordinate source; selected render subsets receive the fixed normalization and are not the original record IDs of the legacy offline CLI. PLY low-alpha filtering is unchanged. `SelectionView` carries one symmetric head view, viewport and world clip distances. `DynamicGaussianSource.CameraFor` maps that view into original source units and supplies `SelectionCamera` to the existing `ScreenAreaSelector`. Captured intrinsics preserve the original .2..200 source depth; without sidecar, symmetric focal length comes from the configured vertical FOV, and world clipping is converted to source units. No native eye queries, spatial grid or per-eye GPU copies. Existing shader and sort remain unchanged.

`DynamicGaussianRenderer` owns one selection/staging worker, updates GPU only on the host frame thread and waits for outstanding work before teardown. Quality and dimension changes invalidate stale results; model/head motion is sampled on the selection interval (0.1 source unit with captured intrinsics, otherwise 5 cm world distance; 5 degrees in either case; changes to selection intrinsics/clip also trigger selection). While moving, a previous snapshot may be drawn until a new result arrives. Empty results keep the last valid frame within the current budget (fix3). Fixed mode freezes selection except explicit setting changes. The host must not mutate the source or issue calls concurrently. `Draw()` uses the transform supplied in the last `Update`.

```csharp
// CPU-only; can load off-thread before constructing the renderer.
var source = DynamicGaussianSource.Load("room.splat");
var quality = new DynamicQuality(Budget: 50000);
// After host SK.Initialize; construct on frame thread.
using var engine = new DynamicGaussianRenderer(source, shader, quality);
var camera = new DynamicCamera();
// In host SK.Step callback, after valid dimensions:
var view = camera.Capture(isXr, width, height, desktopFov: 60);
engine.Update(modelToWorld, view);
engine.Draw();
// Inspect engine.Statistics; dispose before host SK.Shutdown.
```

Host controls actual projection and clip range; desktop example assumes a 60-degree vertical perspective and .05..200 world-space depth. `DynamicCamera` uses the current head pose; for XR without captured intrinsics, selection uses an approximate 90-degree vertical FOV, not exact eye projection. The optional constructor `selectionReference` supplies captured intrinsics. StereoKit still renders each eye normally. No new native library or session creation. Settings use atomic same-directory replacement and schema version 1. Budget capacity fixed until reload, render scale until restart; no automatic quality adaptation.

## Known limitations and decisions

- Original 3DGS PLY/SPLAT only; GLB/static or animated continues via ordinary viewer. No SPZ/SOG, new shader or advanced LOD.
- Uniform normalization, Scene mode uses optional captured camera alignment and fitted coordinates without a sidecar. Buttons/sliders for dynamic transforms; the existing hand-grab math and input handler are reused in dynamic Object mode on Quest.
- Selection uses a single head camera, not actual per-eye projections. Coverage and clip matching require device verification. Shared head-based transparency sort remains approximate.
- Model switching cancels/waits workers before replacement. StereoKit managed asset wrappers retain their existing GC-based lifetime; repeated load memory and long-term thermal behavior need measurement. CPU source limit is not a promise that every file fits Quest memory.
- Full scan per request; generic renderer and UI may differ in performance from v0.1.4. Compare with quest-live before release. UI and settings write are sample-level and not part of host-required engine API.
- No changes to remote repository; release after local build and tests. In this preparation environment .NET SDK and XR devices are unavailable. Python mathematical tests and mock adb do not substitute for a C# build or real rendering.


### RC1 fix3: intermittent blank views (historical; superseded in part)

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

### RC1 fix4: restore the legacy selection option (historical; superseded in part)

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

### RC1 fix5: one selection algorithm

User requested removing the new methods because quest-live was responsive while both new modes had black regions and delays. Remove ProjectedAreaSelector, PerspectiveView, multi-view SelectionMotion, native xrLocateViews interop and the CAMERA/--head-camera options; do not merely disable them. Previous fix3/fix4 sections describe superseded experiments. Keep the Screen Area ranking and default clipping unchanged; an internal clip-aware entry point allows uncalibrated models to convert host clip planes into source units. The spatial index remains restricted to the legacy clipping range. Shared renderer keeps a single selection worker, previous valid frames, explicit refresh and diagnostics. Reference mode preserves its 5-degree/0.1-source-unit thresholds and interval. No reference uses a 5-degree/5-cm threshold and approximate XR 90-degree vertical FOV. Actual stereo rendering, model navigation, quality persistence and legacy quest-live remain. The new public candidate API accepts one SelectionView instead of an array. No evidence yet that the generic path matches quest-live on device.

### RC1 fix6 — level scene placement

Use a single estimated source up per model (mean of reference camera up vectors, or the first camera up when the mean is incoherent). On initial placement and camera navigation, map that up to world +Y and align horizontal headings, preserving camera position and source scale. Ignore head pitch/roll for placement only; selection and rendering still follow the actual tracked pose. Near vertical gaze uses the right axis to determine heading. Remove fixed ±90° correction and retain manual Pitch/Roll with 1° increments in Scene mode. No inferred ground plane for models without a sidecar; no alignment persistence in this change. Legacy `quest-live` remains untouched for comparison.
