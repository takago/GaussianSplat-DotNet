# v0.1.5 — general dynamic viewer (experimental pre-release candidate)

New opt-in dynamic renderer for arbitrary supported SPLAT and original 3DGS PLY models, without a reference-camera sidecar. Shared Linux/Quest code: full eligible CPU source, stable source-local IDs, one-time normalization, v0.1.4 single-camera Screen Area ranking, temporal retention, cost penalty, single selection worker, CPU staging and frame-thread GPU commit. Empty selection retains the prior valid frame within budget (fix3); previous model remains available if CPU loading fails. The original static viewer and reference/train experiments remain available, including the v0.1.4 recommended performance profile and the Python/C# offline selection path.

- Linux: `./run.sh model.splat --dynamic --max 50000`.
- Quest: `make quest-dynamic MODEL=model.splat` (after pushing model); omit MODEL to select inside the headset.
- Object/Scene modes, model translation, rotation, scale and navigation via independent panels; model list and persisted JSON quality settings.
- Public `DynamicGaussianSource`, `SelectionView`, `SelectionCamera`, `DynamicQuality`, `DynamicGaussianRenderer` and `DynamicCamera` API; host owns StereoKit initialization/shutdown.
- Uses captured intrinsics if a matching sidecar exists; otherwise uses the current head pose, configured desktop vertical FOV or approximate XR 90-degree vertical FOV, and runtime display dimensions. No native eye query; regular stereo rendering is unchanged.

Limits: at most 2,097,152 input records and 300,000 rendered Gaussians; budget changes within initial allocation, larger budgets require reload/restart. Dynamic PLY/SPLAT only, SH0, center-depth clipping and approximate quad-cost ranking. A single shared selection and the existing head-based transparency sort are used. Render scale is startup-only on XR. Normalization uses whole eligible source once; Scene mode uses fitted units, not a guaranteed real-world metric scale. Uncalibrated selection coverage, C# build, Quest performance and long-duration/model-switch tests require local verification; no new FPS or device compatibility claims. See `docs/V015-RELEASE-CHECK.md` before publishing.

RC1 fix5: remove the experimental projected-area/stereo selection paths, native OpenXR eye capture and camera-mode flags. Both platforms use Screen Area; uncalibrated input converts world clip distances to source units. Keep optional camera navigation, model controls, settings, and the independent legacy benchmark. Pending build and device checks.

RC1 fix6: replace head-pose alignment in the dynamic viewer with estimated camera-up alignment and horizontal heading. Remove the fixed ±90° roll buttons; Scene Pitch/Roll sliders use one-degree steps. The legacy quest-live benchmark is unchanged. The estimated up is not a measured ground normal.


RC2: explicit Object/Scene load selection; near-hand Object placement with grab enabled; per-mode Home persistence and scene overview; independent monitor and advanced quality controls; 0.2 s default request interval (saved settings retained). Auto-discover and convert centered, undistorted INRIA/OpenGL transforms/COLMAP text cameras, using source content hashes for conversion caches. Add a single verified-license online catalogue entry (Christmas Tree, SHA-256 checked). Scene catalogue, remote catalogue refresh, binary COLMAP and world-frame recovery are deferred. See `docs/V015-RC2.md`. No shader, selector ranking or legacy XR lifecycle changes. RC2 C# build/device/network tests pending.
