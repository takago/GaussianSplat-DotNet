# v0.1.5 — general dynamic viewer and StereoKit library

New opt-in dynamic renderer for arbitrary supported SPLAT and original 3DGS PLY models, without a reference-camera sidecar. Shared Linux/Quest code: full eligible CPU source, stable source-local IDs, one-time normalization, v0.1.4 single-camera Screen Area ranking, temporal retention, cost penalty, single selection worker, CPU staging and frame-thread GPU commit. Empty selection retains the prior valid frame within budget (fix3); previous model remains available if CPU loading fails. The original static viewer and reference/train experiments remain available, including the v0.1.4 recommended performance profile and the Python/C# offline selection path.

- Linux: `./run.sh model.splat --dynamic --max 50000`.
- Quest: `make quest-dynamic MODEL=model.splat` (after pushing model); omit MODEL to select inside the headset.
- Object/Scene modes, model translation, rotation, scale and navigation via independent panels; model list and persisted JSON quality settings.
- Public `DynamicGaussianSource`, `SelectionView`, `SelectionCamera`, `DynamicQuality`, `DynamicGaussianRenderer` and `DynamicCamera` API; host owns StereoKit initialization/shutdown.
- Uses captured intrinsics if a matching sidecar exists; otherwise uses the current head pose, configured desktop vertical FOV or approximate XR 90-degree vertical FOV, and runtime display dimensions. No native eye query; regular stereo rendering is unchanged.

Limits: at most 2,097,152 input records and 300,000 rendered Gaussians; budget changes within initial allocation, larger budgets require reload/restart. Dynamic PLY/SPLAT only, SH0, center-depth clipping and approximate quad-cost ranking. A single shared selection and the existing head-based transparency sort are used. Render scale is startup-only on XR. Normalization uses whole eligible source once; Scene mode uses fitted units, not a guaranteed real-world metric scale. Uncalibrated selection coverage, C# build, Quest performance and long-duration/model-switch tests require local verification; no new FPS or device compatibility claims. See `docs/V015-RELEASE-CHECK.md` before publishing.

## Viewer and library improvements

- Explicit Object/Scene loading; near-hand Object placement and grab enabled by default; level Scene placement using mean capture-camera up, independent of headset pitch and roll.
- Home persistence per model path and mode, overview, separated performance monitor and advanced quality controls. Default selection interval 0.2 s; saved settings retained.
- Automatic camera discovery and conversion for matching INRIA, centered undistorted OpenGL transforms and COLMAP text. Content-hash conversion cache; no guessed world transform or metric scale.
- UI-free StereoKit LibraryHost example and [integration guide](docs/LIBRARY.md).
- Local-only model selection. Removed the experimental online sample button, catalogue, HTTP download code and added Android Internet permission. Existing local files remain readable; no external models are bundled.
- [Train/Room instructions](docs/SAMPLE_MODELS.md), [camera format guide](docs/CAMERA_FORMATS.md), English/Japanese quick start and Quest guide.

Candidate validation: the developer reported responsive viewing at 0.2 s and successful train/room viewing and level placement in earlier builds. RC4 build, final device regressions and LibraryHost runtime remain to be checked before release. The v0.1.4 performance measurements are historical, not v0.1.5 benchmark results.
