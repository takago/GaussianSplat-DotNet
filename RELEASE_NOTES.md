# GaussianSplat-DotNet v0.3.0

Stable source and standard UPM release, based on dev16-fix2 and the license-reviewed preparation changes. Unity voice and SRD samples remain experimental; their hardware acceptance is not claimed. Previous release tags remain available.

- Reusable World APIs: async Hub generation, verified content retrieval, placement, instance management, move/rotate/scale/remove and events for existing Unity applications; shared operations used by StereoKit.
- Optional LLM tool adapter, independent voice session and sample GUI; effects can be disabled. Bare Unity controllers do not require LLM, voice or magic circles. Desktop Object budget defaults to 200k with static-model reload; StereoKit AI World retains 50k.
- StereoKit Linux AI World basic and voice dialogue (VoiceEngine 0.4.0) and Unity desktop non-voice source installation confirmed by maintainer during development. Publication requires a fresh normal UPM test and StereoKit voice regression with 0.4.1; exhaustive voice tool coverage remains separate.
- Full normal UPM: World runtime, Examples, AI World guide and SRD local sample. Git tag `upm-v0.3.0` and `jp.takago.gaussiansplat-0.3.0.tgz`. The optional voice UPM is a local experimental build with VoiceEngine 0.4.1; Unity voice and SRD stereo output have not been verified. No Sony SDK is redistributed.
- Optional transcription model in settings; legacy gateway extension flag removed from World settings. VoiceEngine 0.4.1 is pinned; nonempty transcription model overrides are sent and blank omits the model. Gateway profile defaults require OpenAI-Compat-Gateway v1.6.0 or later.
- TLS verification by default, SHA-256 and model validation retained; Hub v0.7.10 REST APIs. No JWS content signature revival.
- Quest Viewer remains independent of AI World. Optional Viewer APK uses Android versionCode 40; previous v0.2.13 APK remains available.

See [acceptance and publication checklist](docs/V030-RELEASE-CHECK.md). Do not mix the standard UPM with legacy AI World source installation.

---

# GaussianSplat-DotNet v0.2.13

Based on v0.2.12.

- Text-to-image-to-3DGS submissions no longer force `refine_prompt=false`. Hub v0.7.7 chooses the default based on its LLM assignment, for Idol and UniSHARP.
- Existing Unity and StereoKit UI, image uploads, GaussianArt, job submission/retry policy, rendering and load budgets are unchanged.
- Older Hub versions retain their own default (off); update Hub first to use automatic refinement.
- Git UPM tag: upm-v0.2.13. Android versionCode 39.

See docs/V0213-RELEASE-CHECK.md.

---

# GaussianSplat-DotNet v0.2.12

Based on v0.2.11.

- Unity summoning quality presets and custom Gaussian budget.
- Auto quality by default.
- Display rendered and source Gaussian counts.
- Reload and summon with a different budget without regeneration.
- Preserve replay and existing Hub verification policies.
- Git UPM tag: upm-v0.2.12.
- Android versionCode 38.

See docs/V0212-RELEASE-CHECK.md.
