# GaussianSplat-DotNet v0.3.5 (GSdnt)

- Adopt content and instance terminology: `GSdnt.ContentManager`, `ContentPanel`, `VoiceDialogue`, `ContentDemo`, `GSdnt.ContentRuntime.ContentOperations`, `ContentTools`, `ContentInfo` and `ContentInstance`. Content IDs identify saved models; instance IDs identify placed models. The manager keeps generation and placement together for ease of use.
- Public operations: `SearchContentAsync`, `PlaceAsync`, `GenerateAndPlaceAsync`, `ListInstances`, `MoveInstance`, `RotateInstance`, `ScaleInstance`, `RemoveInstanceAsync`. Rename all eight LLM tools consistently; existing tool names and API aliases are intentionally not retained. World-space coordinate semantics and Hub wire protocol remain unchanged.
- Separate editor menus for single-feature Samples, integrated Demos (Text Interaction, Voice Interaction, Summoning), and an opt-in Content API smoke test. Summoning remains an optional effect, not the name of the placement API. SRD remains optional and SDK-free imports are retained.
- Keep existing package ID, local settings location, project/assembly filenames, VoiceEngine v0.4.1 and third-party notices. New Unity project recommended; no old component migration. Optional Quest Viewer versionCode 45. Exact-package Unity and voice acceptance, StereoKit voice regression and license review remain publication gates; SRD hardware acceptance is separate.

See [release checklist](docs/V035-RELEASE-CHECK.md).

---

# GaussianSplat-DotNet v0.3.4 (GSdnt)

- Adopt GSdnt for Unity menus, Add Component categories and C# namespaces. Main components: `GSdnt.Player`, `GSdnt.World`, `GSdnt.Panel`, `GSdnt.Voice`, `GSdnt.VoiceTools` and `GSdnt.WorldDemo`; SRD placement: `GSdnt.SRD.Placement`. Sample components use `GSdnt.Samples`; shared namespaces are `GSdnt.Core`, `GSdnt.WorldRuntime`, `GSdnt.StereoKit` and `GSdnt.Quest`.
- Intentional breaking API rename without aliases or serialized-scene migration. Use a fresh Unity project, import new samples and recreate scenes. Repository, UPM package ID, existing assembly filenames, local configuration location and model assets remain unchanged. No additional dependencies or rendering/voice behavior changes intended.
- Keep a single UPM with VoiceEngine 0.4.1, optional SRD SDK, editor connection settings and flat summoning effect. SRD hardware acceptance remains separate. Exact-package Unity and StereoKit regression and license review remain release gates. Optional Quest Viewer versionCode 44.

See [release checklist](docs/V034-RELEASE-CHECK.md).

---

# GaussianSplat-DotNet v0.3.3

- Edit-mode AI World connection settings for Hub, text LLM and Realtime voice, with masked local credentials, Save/Reload and bounded endpoint/session probes. No microphone or inference starts during the probes. Existing environment overrides and Hub profile fallback are retained.
- New text and voice demo scene menus, no Examples import needed for these two menus; copy the bundled robot and flat circle only if missing. Standard Inspector links and a GameObject menu for embedding a bare World Controller into an existing scene. Existing sample, renderer and StereoKit APIs are retained.
- VoiceEngine v0.4.1 remains the single UPM dependency for voice and shared Unsafe; no extra package build for users. Sony SDK remains optional and excluded from distribution. Existing SRD placement adapter and host cameras are preserved; stereo hardware acceptance is separate.
- Unity Editor/voice acceptance is required for the exact new package. Optional Quest Viewer versionCode 43; no new APK by default.

See [release checklist](docs/V033-RELEASE-CHECK.md).

---

# GaussianSplat-DotNet v0.3.2

- Fix SDK-free Unity compilation after importing SRD Local or SRD Voice. All three SRD sample scripts compile only when `GAUSSIANSPLAT_SRD` is explicitly defined after installing the Sony SDK. The SDK is not redistributed.
- The single UPM and VoiceEngine v0.4.1 dependency are unchanged in design. No separate voice package, no changes to rendering or voice algorithms.
- Upgrading from v0.3.1: remove or move previously imported SRD samples outside Assets before reimporting; Unity does not update copied samples automatically. Avoid keeping duplicate versions of other imported sample scripts.
- SRD hardware acceptance remains separate. Test the exact v0.3.2 UPM, including SDK-free sample imports and Unity voice, before publication. Optional Quest Viewer versionCode 42.

See [release checklist](docs/V032-RELEASE-CHECK.md).

---

# GaussianSplat-DotNet v0.3.1

- Single Unity UPM includes World APIs and voice runtime (`GaussianVoiceDialogue`, `GaussianVoiceTools`); no separate voice tarball or developer generation step for users.
- Install VoiceEngine v0.4.1 first, then GaussianSplat v0.3.1 using the respective Git UPM tags. VoiceEngine supplies Unsafe 6.1.2; no duplicate Unsafe or VoiceEngine DLLs in GaussianSplat UPM. The standalone source/renderer route is unchanged.
- Voice components are opt-in; no microphone or AI connection starts merely by installing the package. SRD Local and SRD Voice are optional samples; no Sony SDK included.
- Preserve v0.3.0 tags and published assets. Require fresh Unity normal and voice acceptance, StereoKit voice regression and actual archive license review before publication. SRD hardware remains experimental.

See [release checklist](docs/V031-RELEASE-CHECK.md).

---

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
