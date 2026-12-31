# v0.2.11 release checklist

Base: v0.2.10 (85fa724912c6b0bfe18e416829a56ef462a0513c). Scope: fixed Object/GLB appearance and summoning preview.
Retain the v0.2.10 tests, Hub settings, load budget/reload, and Git UPM workflow.
Android versionCode 37; no new Quest app integration.

- [ ] `make build`: CoreSmoke and actual StereoKit HLSL shader compilation.
- [ ] `make samples-build`: build the new StereoKit sample.
- [ ] `make unity-test`: CPU parity, Hub smoke and sample packaging tests.
- [ ] Test local robot and Hub SPZ/GLB on StereoKit Simulator/PC XR and Unity URP.
  Check rise starts invisible, plane stays fixed, lower edge does not visibly leak,
  bottom rests on plane, circle fades, GLB animation resumes; replay works.
- [ ] Cancel failed download/loading; confirm previous Unity Object remains and no generation is submitted by catalogue/replay operations.
- [ ] On both backends, generate from text (Idol or GaussianArt) and a JPEG/PNG
  (Idol), check the circle rotates during generation/download, the verified
  result rises, and exactly one job is submitted. Check job UUID logging and
  resume without new POST, cancellation, unavailable generator, failed job,
  invalid image and ambiguous submission. Replay must not contact generation APIs.
- [ ] Check rotated/scaled root placement, translucent edges, ordinary rendering
  with appearance disabled, and performance at 50k/100k/200k Gaussians.
- [ ] Check previous Hub Objects, TextTo3D, ImageTo3D, reload, local animation and Scene.
- [ ] Quest APK regression with rebuilt shader (new summoning sample is desktop only).
- [ ] `bash publish.sh prepare` with official SPZ reference venv, test local Git
  UPM URL and review licenses. Record actual runtime results and limitations.
- [ ] Only after actual verification, run the normal `publish.sh publish` with
  truthful attestation flags. Never overwrite a source or UPM tag.
