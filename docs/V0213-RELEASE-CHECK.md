# v0.2.13 release checklist

Base: v0.2.12 (37376f688894bad829c10ba01ac3664c685608c1).
Scope: delegate text-to-image prompt refinement to Hub; no UI change.
Android versionCode 39. Retain the v0.2.12 regression checklist.

- [ ] Run `make build`, `make samples-build`, `make unity-test` and full release preparation.
- [ ] Hub v0.7.7 with an assigned Hub LLM: submit Idol text from Unity and StereoKit, verify original/refined prompt and job UUID in Hub; one job per action.
- [ ] Verify no assigned Hub LLM still permits text generation. Test explicit OFF via Hub WebUI/REST separately.
- [ ] Verify UniSHARP text requests delegate to Hub (requires configured panorama image service), direct image uploads and GaussianArt unchanged.
- [ ] Verify catalogue, replay, reload, resume, TLS/signature policies, and previous Quest/Unity regression checklist ([v0.2.12](V0212-RELEASE-CHECK.md)).
- [ ] Test exact local Git UPM preview, APK and licenses before publishing. Do not attest unperformed tests.
