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
