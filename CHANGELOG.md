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
