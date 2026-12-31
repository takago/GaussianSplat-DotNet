# GaussianSplat-DotNet v0.2.11 — Gaussian Summoning preview

Based on v0.2.10. New shared per-object opacity and world-space clipping plane,
plus a timed rise/fade sequence. The shaders use a projected conditional-mean
plane approximation, not exact volumetric clipping. Existing default materials
retain the original per-splat alpha.

- Unity URP: GaussianSplat > Samples > Gaussian Summoning. Local bundled robot
  or verified Hub Object; text/image generation while the circle rotates;
  resume by job UUID and replay without a generation request.
- StereoKit desktop Simulator/PC XR: new StereoKit.Summoning sample, local or
  Hub UUID, text/image generation or job resume, replay and normal hand grabbing after appearance.
- No change to Hub API, TLS, signature verification or credentials. The Quest
  Viewer APK is unchanged in scope apart from shader/version; the new sample
  is not yet integrated into that APK. Unity XR and Quest performance unverified.
- Git UPM tag `upm-v0.2.11`; Android versionCode 37.

See docs/SUMMONING.md and docs/V0211-RELEASE-CHECK.md. Do not publish until actual
shader compilation, runtime regressions and binary license review are complete.
