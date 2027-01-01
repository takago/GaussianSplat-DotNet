# Gaussian AI World — StereoKit desktop

**v0.3.0-preview1:** Linux desktop basic and voice dialogue tested by maintainer before release packaging. AI World is not an Android APK. The historical dev notes below document the evolution; see the latest voice section for current options. `--no-effects` disables the optional summoning effect.

```sh
make build  # first time or after shader changes
dotnet run -c Release --project samples/StereoKit.AIWorld
```

The bundled robot fixture and planar summoning circle are selected automatically.
The compiled shader is copied from the Viewer Release output when available;
otherwise the repository Viewer Assets directory is discovered automatically.
A saved Hub URL activates Hub mode without extra arguments. Explicit three-path
startup remains available for custom models and shader assets.

Click Summon local robot twice, select each instance, move/rotate/scale/remove independently. Try removal while loading, capacity (4), and closing during loading. Append --xr for PC OpenXR. This is not a Quest APK. Local mode does not connect to Hub.

Use existing GS_HUB_URL and private GS_API_KEY/CA settings. Append --hub for catalogue listing and summoning; append --service=UUID --model=idol for an explicit red dragon generation button (real job, possible cost). Use StereoKit.TextTo3D -- list to identify the generator. The dev2 spatial test panel lists the first eight results; text search/entry comes with dialogue UI. Job UUID appears on stdout. Removal is local only; shutdown cancels local waits, not server jobs. No POST retries.

CPU decoding is on workers; GPU install and drawing happen on the frame thread. The existing renderer does not expose deterministic disposal, so CompleteSort and dropping references follow the existing sample lifecycle. GPU memory reclamation and frame performance need measurement. Initial circle scene decode is synchronous before the frame loop; rendering/sorting and GPU upload still cost frame time. Independent circles add temporary memory. Objects have 50k budget each; no global transparency sort. Circle height can adjust when bounds arrive; positions refer to model origin, not floor contact.

## dev3: LLM dialogue

Set `GS_LLM_URL` (OpenAI-compatible base URL including `/v1`), `GS_LLM_MODEL`,
optional `GS_LLM_API_KEY` and `GS_LLM_EFFORT` (`auto` omits the field). Trusted
HTTPS or loopback HTTP only; use the OS CA store. The endpoint must support
Chat Completions tool calls. Launch as before and type into the LLM dialogue
field. Local mode supports search/summon of the bundled robot and all world edits.
Generation is advertised only with `--hub --service=UUID`; the selected Hub
model is fixed by the host. Sending explicit generation requests may consume
resources. Cancel stops local waiting, not a submitted Hub job; job UUIDs are
printed to the terminal. Do not retry an ambiguous submission. One generation
attempt per user turn, 12 tool calls and 8 LLM rounds maximum. Manual controls
remain available while the dialogue waits. The user frame is sampled at Send.
The latest answer is displayed (up to 800 characters); Japanese glyph coverage
and input method behavior depend on StereoKit/runtime and need verification.

## dev4: diagnose and recover generation

With `--hub`, a configured `GS_API_KEY` enables generation. Omit `--service` to resolve the single available non-mock Object generator matching `--model` (default `idol`). Multiple matches require an explicit UUID. No automatic generation retry. `--summon=CONTENT_UUID` loads a previously published Object without submitting a new job.

Append `--hub --summon=YOUR_EXISTING_UUID` to the normal startup command. Watch the terminal for `Job accepted`, `Generation completed`, `Verified Object downloaded`, and stage diagnostics. A completed job does not imply successful local installation. Failure results preserve known job and content IDs; use `summon_object` to recover. SHA-256 validation remains mandatory.

Run `dotnet run -c Release --project tests/AIWorldSmoke` to check simulated partial success and recovery. This does not exercise the actual Hub or GPU.

## dev5: generator selection

`--hub` defaults to `--model=auto` when no service is pinned. The dialogue can
choose `idol`, `gaussianart-static` or `gaussianart-animated` via the optional
`generator` tool argument. Actual availability is checked against the Hub
catalogue immediately before submission; missing or ambiguous choices fail
without submitting a job. `--model=idol` (or either Art model) restricts the
LLM to that model. With `--service=UUID`, the default remains Idol; specifying
`--model=auto` also pins every generator request to that service. Manual
Generate Object uses Idol in auto mode. Search and manual generation have
editable text fields. Try an ordinary dragon, then an animated blue magic
circle in separate turns. Manifest validation, no-retry behavior and budget
limits are unchanged; an animated GLB must fit the renderer budget.

## dev6: dialogue and settings

The separate dialogue and Object panels remain usable while generation is
pending. Dialogue history is paged (40 messages, up to 4000 characters each).
Open LLM settings, enter base URL, model, API key and effort, then Apply LLM
(new conversation). Save settings + key writes the draft to
`~/.config/gaussian-ai-world/llm.json`. The key is stored in plaintext, not in
source control; the dedicated directory and file are restricted to 0700/0600
on Linux/macOS. On Windows the file inherits the user's directory ACL; verify
access before saving secrets. Clear the key and save to remove it from the
active settings file (not a secure erase of old copies). A nonempty GS_LLM_URL
selects the complete environment profile on startup instead of the saved one;
unset it to use saved settings. Editing the URL clears the draft key to avoid
sending it to a different host. Test draft LLM uses GET /models only, not
inference; gateways that omit this endpoint may still support dialogue.
Hub settings still come from the existing environment convention; Test Hub
checks the current connection. Hub progress appears in the Object panel.
TLS defaults to ON. Japanese glyphs/IME and actual XR
layout still require device verification. Voice is not included yet.

## dev6-fix1: unified settings (supersedes dev6 paths above)

Open LLM settings and Hub settings in the corresponding panels. Both Save
buttons write the same `~/.config/gaussian-ai-world/settings.json` with `llm`
and `hub` sections, including keys. A legacy llm.json is read only when the
unified file is absent; successful Save removes that obsolete file. LLM Apply
still takes effect immediately; Hub settings take effect after restart to
avoid changing origin or trust policy during pending jobs. Save does not
cancel or move server jobs. Clear the Hub URL and restart without --hub for
local mode. A configured Hub URL enables Hub mode without --hub. Invalid Hub
settings leave the local fixture available so the settings can be repaired.
Test draft Hub reads /v1/info and, with a key, /v1/generators; it does not submit
jobs. An advertised generator is not proof of inference readiness.

GS_LLM_URL and GS_HUB_URL independently select their environment profiles;
unset them to use saved settings. Explicit --model/--service override saved
values. Both TLS switches default ON; OFF is development-only and insecure.
Hub v0.7.10 uses manifest-only responses. SHA-256 remains enabled. Use the Hub URL
without /v1, the LLM base URL with /v1 where applicable. API keys are plaintext
in the private file (0600 on Linux/macOS); do not share it or embed in builds.

## dev7: optional VoiceEngine v0.4.0 (StereoKit desktop preview)

From repository root, download the pinned release packages (not NuGet.org):

```sh
mkdir -p samples/External/voiceengine-packages
gh release download v0.4.0 --repo takago/VoiceEngine-DotNet \
  --pattern 'VoiceEngine.Core.0.4.0.nupkg' \
  --pattern 'VoiceEngine.StereoKit.0.4.0.nupkg' \
  --dir samples/External/voiceengine-packages
make build
dotnet run -c Release -p:AIWorldVoice=true --project samples/StereoKit.AIWorld
```

Normal builds without AIWorldVoice=true retain text mode and do not require
VoiceEngine packages. Voice settings share settings.json with llm and hub.
Use the actual Realtime WSS URL (not the Chat Completions URL), model, API key,
optional voice, language and transcription model (blank means no explicit model
selection). The obsolete Gateway extensions setting is ignored when loading old
settings and removed when saving. Existing nonempty transcription model values
are preserved; clear the field to request the default. Save explicitly.
The pinned VoiceEngine v0.4.0 still uses its own legacy protocol defaults and does
not transmit a selected transcription model when its internal extensions are on.
Actual optional model selection and standard protocol operation require the
updated VoiceEngine; this change only prepares the AI World configuration.
Start voice explicitly enables microphone capture. Stop releases audio/session;
mute and interrupt are provided. Initial mode is half duplex; no recording is
saved by this sample. Voice and text use the same WorldTools and registry but
separate model histories; text input is paused while voice is active. Voice tool
positions use the most recent frame-thread head pose. Voice service must support
Realtime function calling and audio output. A generation grant allows one
attempt (including an ambiguous failure); press Allow next generation when idle
for another. This is intentionally stricter than text mode because the adapter
has no stable user-turn identifier. No automatic retry. Disconnect/interrupt may
leave a Hub job running; inspect Hub history. Realtime response timeout is 600s,
not a guarantee that a longer Hub job can complete during the session.

This is Linux/StereoKit first; Unity and Quest voice integration are not included.

## dev8: Hub v0.7.10 contract

Content-signature settings and dependencies have been removed from Core, Unity,
StereoKit and the AI World host. HTTPS validation, bearer authentication, manifest
identity/revision, length, SHA-256, cache revalidation and model decoding remain.
For existing AI World settings, save again in the UI to omit obsolete fields.
Use Hub v0.7.10 or later. Unity's stricter standalone profile reader requires
new profiles or removing old fields first (see [Unity guide](../../docs/UNITY.md)).
This change does not alter APK signing, voice protocol, renderer or summoning art.

```sh
make remote-test
dotnet run -c Release --project tests/UnityHubSmoke
dotnet run -c Release --project tests/AIWorldSmoke
make build
```

## dev9: default assets and planar summoning

Start without arguments after `make build`. `--hub`, `--xr`, `--service=UUID`,
`--model=...` and `--summon=UUID` remain optional. Use `--help` for syntax.
For a custom fixture, supply all three paths:

```sh
dotnet run -c Release --project samples/StereoKit.AIWorld -- \
  samples/GLB/robot-animated.glb samples/GLB/magic-circle.glb \
  samples/StereoKit.Viewer/bin/Release/net10.0/Assets --hub
```

Default circle centers share one horizontal plane; rotation and scale animation
remain. This changes neither the object placement nor summoning timing.
Run `dotnet run -c Release --project tests/AIWorldSmoke` for CPU startup tests.
Actual GPU appearance, voice and Unity/Quest are separate acceptance tests.

## dev10: Japanese UI font (desktop)

On Debian/Ubuntu/Linux Mint install `sudo apt install fonts-ipafont-gothic`
(or use an existing Noto CJK font). The app searches for a local Japanese font
at startup, applies one reusable style to both panels, and wraps voice/history
text. The fixed Japanese label tests rendering independently of the voice API.
The terminal reports the selected file. Missing fonts fall back to the default
UI without disabling dialogue. `GS_AI_WORLD_FONT=/absolute/path/to/font.ttf`
overrides the search. For a deployment with a locally acquired Noto Sans JP
static TTF, place it in `samples/External/aiworld-fonts/NotoSansJP-Regular.ttf`;
MSBuild copies it into `Fonts/` next to the executable. Font files are not
provided in the source repository; respect their redistribution licenses and
include their notices if distributing an app with them. Japanese IME, glyph
coverage, actual renderer behavior and Quest/Unity remain device tests.
