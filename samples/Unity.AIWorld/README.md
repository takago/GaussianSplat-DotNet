# Gaussian AI World dev2 — desktop Unity 6 URP

Install the matching v0.2.13 UPM package and Examples, or use the existing source installer (never both). Confirm robot and magic-circle GLBs are present under Assets/StreamingAssets/GaussianSplatDotNet. Close Unity, then from this checkout run:

```sh
bash samples/Unity.AIWorld/install.sh /path/to/UnityProject
```

The installer adds only two new managed assemblies and the sample script; it does not import a second GaussianSplat Core. Reopen Unity, create an empty GameObject, attach GaussianAIWorldExample, assign the existing Gaussian URP shader if needed, and ensure a MainCamera-tagged camera at a suitable height (about 1.6 m). Play and use the desktop test panel. Summon two robots, select each independently, move, rotate, scale, and remove during and after the rise. The panel is screen-space IMGUI, not the future spatial dialogue UI. The world-space origin is fixed; head-relative spawn uses the initial estimated floor height. Positions are model-origin anchors, not floor-contact coordinates.

For Hub mode, configure the existing Hub Settings and enable Use Hub on the component before Play. Search and summon existing Objects; set the generator service UUID and model in the Inspector to enable explicit generation. The Hub performs prompt refinement. Keys are never serialized by this sample. Generation can incur cost; job ID is printed. No automatic POST retry. Remove stops display, not the remote job. Stop Play cancels local waits. Check the Hub history if a submission is ambiguous.

Four registered instances maximum, 50k Gaussians per Object; independent temporary circles require additional GPU memory. These limits are provisional, not validated performance targets. No Quest/IL2CPP support claimed. Existing UPM packaging and release script are unchanged. This sample requires compilation and live validation.

## dev3: LLM dialogue

Same `GS_LLM_*` environment variables as StereoKit.AIWorld. Launch the Unity
Editor from a shell inheriting those variables. The existing screen-space IMGUI
panel has a dialogue field and Send/Cancel buttons; XR world-space UI is deferred.
If dev2 is installed, close Unity, back up `Assets/GaussianAIWorldDev2` and its
`.meta` outside Assets, then run the installer. The installer deliberately refuses
to overwrite existing files. Existing scenes may need the component reattached
if Unity generates new script GUIDs; preserve the old script .meta when replacing
an existing installation. The installed UPM package supplies Newtonsoft.Json.

## dev5

Set `generatorModel` to `auto` for LLM choice of Idol or static/animated
GaussianArt. Leave `generatorService` empty to resolve the service per model.
A nonempty service restricts all requests to that UUID. Manual generation
uses Idol in auto mode. Existing serialized settings may retain `idol`.
Reinstall the sample DLLs and script when upgrading; back up the project first.

## dev6

The screen-space panel adds LLM settings, password-masked key entry, connection
probe, scrollable transcript and Hub progress. Apply starts a new conversation;
Save settings + key persists the draft (including the plaintext key) under
`Application.persistentDataPath/GaussianAIWorld/llm.json`. The dedicated folder
and file are restricted on Linux/macOS; Windows uses inherited ACLs. The saved
profile is used when GS_LLM_URL is unset. Hub settings continue to use the
existing Unity Hub Settings. See StereoKit dev6 notes for security and probe
semantics. Spatial Unity UI, IME and real Unity validation remain pending.

## dev6-fix1

The AI World runtime panel now has both LLM and Hub settings. The single
`Application.persistentDataPath/GaussianAIWorld/settings.json` replaces its
old llm.json (read on first load, removed on successful save). Restart Play
mode to apply Hub changes; LLM Apply remains immediate. An existing Inspector
useHub configuration can still fall back to the old Unity Hub profile when
no AI World Hub URL is set. If that profile uses a trusted PEM, specify its
path in AI World before saving. Other existing samples' Hub settings remain
unchanged. See StereoKit dev6-fix1 for precedence and security notes.
For a prior AI World installation, close Unity and back up the project;
replace only the AI World sample script and its two DLLs (see install.sh),
not the base UPM package. Unity runtime testing remains pending.

## dev11 — Linux desktop acceptance candidate

Base: `v0.2.14-dev10-fix1` archive (commit `dbfadc4727a393236b95218dad687fc55373e93b`). The renderer package remains v0.2.13; do not import the compatibility DLL from this sample build over the installed renderer. No VoiceEngine, Gateway, Hub, signing or StereoKit runtime changes in this step.

Close the Editor. For an existing AI World installation, use:

```sh
bash samples/Unity.AIWorld/install.sh --update /path/to/UnityProject
```

For a first AI World installation, omit `--update`. Install exactly one base GaussianSplat renderer first (UPM v0.2.13 or source installation), with its robot asset and URP. The script builds the two AI World DLLs, adds `summoning-circle-flat.glb`, preserves `.meta` GUIDs and unrelated files, and stores a backup outside Assets in `.aiworld-backup.*` on update. Existing flat-circle assets are not overwritten. It does not edit the manifest, copy the renderer DLL or remove the old circle asset. If an install fails while copying files, restore from the backup before reopening Unity. `DOTNET` may select the SDK executable; otherwise PATH or `~/.dotnet/dotnet` is used.

### Linux PC acceptance checklist (not yet Editor-tested)

1. Run `dotnet run -c Release --project tests/AIWorldSmoke`, `dotnet build -c Release samples/GaussianAIWorld.Hub.Unity`, and `python3 tools/check-aiworld-unity-install.py` from the repository root. The Python test uses a mock SDK, not a real compile.
2. Open Unity 6000.7.1f1 with URP. Ensure there are no Console compile errors. Add `GaussianAIWorldExample` to an empty GameObject (or reuse the existing component), assign the Gaussian shader if needed, and tag the camera MainCamera. Use normal domain/scene reload for this candidate.
3. Set **Local Only** in the Inspector (outside Play). This ignores saved Hub configuration for the offline robot test; no LLM request is made unless explicitly sent/tested. Play, summon two robots, confirm the horizontal magic circle, rise/fade, playback, independent movement, rotation, scaling and removal. Try removing during the rise/load, then stop Play during loading. On component disable the session stops; restart Play to reconnect.
4. Apply LLM settings and test `/models`; then send ordinary text and requests to search/summon/list/move/rotate/scale/remove the local robot. Generation is intentionally unavailable in local mode. Test Japanese input and wrapped transcript. If OS font lookup fails, assign an imported Japanese Unity Font in **Dialogue Font** (Linux: e.g. `fonts-noto-cjk`). IME behavior requires live testing.
5. Stop Play, clear **Local Only**, configure Hub URL/key, `auto` generator and optional service UUID. Save and restart Play; use **Test Hub**, search an existing Object and summon it. Confirm SPZ and animated GLB, including decoded count and SHA-256 verification through existing Hub APIs. Invalid Hub configuration must explicitly report local fallback; a runtime connection error must not silently switch modes.
6. With generation enabled and an appropriate available generator, send a single request (e.g. `青い魔法陣を作って召喚して`); confirm one accepted job ID, no duplicate submissions, rendering stays responsive, and the returned instance can be manipulated. Verify cancel/stop while a job is running; local cancellation does not cancel an already submitted Hub job. Inspect Hub history before retrying. Avoid sharing settings.json or API keys in logs.
7. Repeat with rotated camera and check user-relative left/right. Check the Console and operation status for errors; collect the first error and surrounding lines, OS/Unity versions, and test step. Redact keys, URLs with credentials, and private settings.

VoiceEngine integration, world-space console, Android/Quest and actual Unity/Hub/LLM acceptance are deferred until this desktop baseline works. The runtime still uses a screen-space IMGUI panel. Rest-pose bounds are cached for the rise only; animation is not paused after the rise. The magic circle position follows the existing model-origin anchor semantics rather than performing floor collision detection.

## dev11-fix1 — desktop Object quality

The desktop AI World sample now defaults to a per-Object render budget of
200,000 (previously 50,000). This is a cap, not a request to the Hub to generate
more records. The Inspector's **Object Gaussian Budget** can set a custom value
(1–1,048,576); the Play-mode panel offers 50k, 100k, 200k, 300k and 500k presets.
A new Object uses the budget at renderer load time. Play-mode changes are not
saved to the scene; change the Inspector outside Play and save the scene for a
persistent default. The temporary summoning circle keeps its own 50k cap.

The Object list shows rendered/source counts. To change a summoned static
Object, wait for the rise to finish, select it, choose a preset, and press
**Apply budget to selected Object**. The existing verified Hub download/cache
path is reused (no new generation job). The instance ID and transform remain
unchanged; only one quality reload is allowed at a time. The renderer prepares
before replacing its previous model, and removal or stopping Play invalidates
in-flight loads. No reload is needed when both budgets cover the full source.
GLB retains the existing complete-model rule and is not eligible for this
static reload; choose a sufficient budget before summoning it.

Test on a desktop Unity URP project with a verified SPZ containing more than
200k records: summon at 200k, move/rotate/scale it, switch to 50k, apply to the
selected Object, then switch back to 200k or 300k and apply. Verify counts,
unchanged instance/transform, no new generation job, and no duplicate Object.
Try removing it and stopping Play while reloading; try a small model where the
budget exceeds the source count, and confirm the flat circle still animates.
Check FPS/GPU memory, especially with four Objects. These are manual acceptance
steps, not measured performance results. Temporary overlap of old and new GPU
resources can increase peak memory. This is manual per-Object quality selection,
not frame-rate-adaptive LOD. StereoKit and the base renderer are unchanged.

## dev11-fix2 — persistent startup mode

New components prefer Hub by default. Existing scenes retain serialized Inspector
values, including `Local Only` from earlier offline test setup. To override those
values, select **Use Hub next Play** in the runtime panel and restart Play.
**Local only next Play** deliberately selects the offline robot test instead;
**Use Inspector mode next Play** clears the override. These choices are stored
in Unity PlayerPrefs (no credentials), scoped to the application's preferences,
not in the scene or shared settings. They take effect only on session restart.
Saving Hub settings via **Save Hub settings and use Hub (restart Play)** also
selects Hub. A failed Hub setup still reports an explicit local fallback and
does not erase the saved choice. The panel reports whether generation tools are
enabled. TLS and API key handling are unchanged.

Acceptance: start with a scene serialized as Local Only, select Hub next Play,
stop/start Play and verify Hub mode, including after restarting the Editor.
Select Local only next Play and restart; confirm generation tools are disabled.
Clear the override and verify the Inspector controls the startup choice again.
With an invalid Hub profile, verify the fallback notice and retained Hub choice.
These are manual Unity checks; not an Editor-tested change.
