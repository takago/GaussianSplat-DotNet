# v0.1.3-dev3 — local development candidate (not released)

- Optional screen-space covariance clamp, legacy whole-splat rejection, resolution-relative limit, center and eye-plane guards.
- Quest Projection panel with explicit scene presets; unchanged legacy default and XR process lifecycle.
- Projection comparison tool and guarded sampling matrix; mathematical checks and regression tests.
- No claim of GPU speedup or correct rendering of every scene. Device/compiler tests pending; see docs/PROJECTION-GUARDS.md.

Historical v0.1.0 release notes follow.

# v0.1.0 — experimental pre-release

First numbered release of GaussianSplat-DotNet after the initial GSplat-DotNet preview and repository rename.

- Independent .NET core, StereoKit renderer, Linux viewer, Android ARM64/OpenXR Quest viewer.
- PLY/SPLAT and limited Gaussian glTF/GLB support, node TRS animation, CPU radix sorting and quality controls.
- Quest lifecycle/relaunch fix, direct one-/two-hand manipulation, reach scaling and live distance adjustment.
- Object/Scene modes, separate control panels, train reference views, opacity-weighted sampling and optional panel-priority rendering/model visibility.

Earlier hardware observations: Linux desktop synthetic and scanned models; Quest 2 torus and plush, approximately 71 FPS at 50,000 splats; relaunch duplicate image resolved. Train can be recognized but its visual quality remains inadequate. Final panel-priority behavior and full release regression have not been confirmed on device. Builds and static tests are required before publication; they do not replace headset tests.

Experimental limitations: higher SH, true view-dependent LOD/culling, generic camera import, large-scene quality, GPU sorting, compressed formats and MR passthrough. No external scans are redistributed. The source archives are available; an ARM64 development-signed APK may be attached separately if explicitly selected.

See README.md, QUEST.md, TESTING.md and docs/THIRD-PARTY-NOTICES.md.
