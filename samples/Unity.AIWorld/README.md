# GSdnt Content — Unity 6 URP

Use the single v0.3.5 UPM in a fresh Universal 3D project. The public component and C# namespace names have changed; no old API or scene migration is provided. Install VoiceEngine 0.4.1 before GaussianSplat-DotNet.

1. Open `GSdnt > Connection Settings` in Edit mode. Configure Hub and either Text LLM or Realtime voice, test the connection, and save the settings. API keys are local, not scene assets.
2. Choose `GSdnt > Demos > Text Interaction` or `GSdnt > Demos > Voice Interaction`. These demos require no Examples import. Play, and explicitly start voice for the voice demo.
3. For an existing scene, add `GSdnt.ContentManager` via `GameObject > GSdnt > Content Manager`, or add the components `GSdnt.Player`, `GSdnt.ContentManager`, `GSdnt.ContentPanel` and `GSdnt.VoiceDialogue` as needed. `GSdnt.VoiceTools` registers the optional voice tool adapter on an application-owned RealtimeEngine.

See [API guide](API.ja.md), [connection and voice setup](DEV16.ja.md), [SRD sample](../Unity.SRD/README.md) and [release checklist](../../docs/V035-RELEASE-CHECK.md). Sony SDK is optional and not included. SRD hardware acceptance remains separate. Content and voice runtime are part of the single UPM; do not mix with source-installed scripts or previous sample versions.

The source-only installer is for a matching v0.3.5 source renderer in a separate project, not for UPM installations. Historical instructions are available at the corresponding Git tags.
