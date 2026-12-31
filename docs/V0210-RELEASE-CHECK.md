# v0.2.10 release checklist

Base: published v0.2.9 (d68958b36b6d99dd6a5f1fc73d803c7282d955ba).
Scope: Unity desktop Hub settings and sample client configuration; existing
rendering, TLS, signature, download, generation and Git UPM publication policies remain.
Complete the [v0.2.9 checklist](V029-RELEASE-CHECK.md) with the new version and
Android versionCode 36. Do not reuse earlier attestations.

- [ ] `make unity-test` exercises HubProfileStore round-trip, import, defaults,
  rejection of malformed settings, selection, environment fallback, permissions
  on Unix and preservation of the existing file on invalid input. These CPU
  tests do not certify Unity Editor or Mono filesystem behavior.
- [ ] `bash publish.sh prepare` in the official SPZ reference venv. Verify
  APK, notices and UPM hashes and test the printed local Git URL in a fresh
  Unity 6 URP project. Check `GaussianSplat > Hub Settings` exists.
- [ ] Start Unity without GS_HUB_URL or GS_API_KEY. Add a trusted HTTPS Hub,
  mask the key, choose signature policy, Test connection, Save, close/reopen
  Editor, and confirm the selected settings persist without project changes.
  On Linux inspect 0700 directory / 0600 file permissions, never print the key.
- [ ] Register two servers; switch active server and Save. Verify all three
  Hub samples use the selected server after restarting Play mode. Changing
  settings mid-session must not redirect existing catalogue/job operations.
- [ ] Import a StereoKit servers.json; verify review-before-Save, correct
  TLS/signature policies, no writes to the import source. Test malformed import,
  wrong key, wrong hostname/untrusted CA, invalid PEM, Cancel test, reload,
  deletion, and explicit unsafe transport confirmation. No automatic TLS bypass.
- [ ] With saved settings removed (empty list), check the environment fallback.
  Check FromEnvironment and caller-provided ServerProfile still work. Corrupt
  settings must not fall back silently. Never embed API keys in Unity assets,
  project manifests, caches committed to Git, logs, builds or distribution.
- [ ] Test Robot animation, Hub Objects, Text to 3D and Image to 3D (including
  actual Unity HTTPS transport with the CA), Linux StereoKit and Quest regression.
  Test source installer update and versioned Git UPM update separately.
- [ ] In Hub Objects, Text to 3D and Image to 3D, select each preset and Custom
  (1..1,048,576); reject invalid numbers. Load SPZ and animated GLB, compare actual
  retained/source counts, then change quality and Reload displayed Object. Reload
  uses the displayed content UUID and verified download/cache, never submits a job.
  Confirm failure/cancellation leaves the previous model and its settings intact,
  and the pinned Hub is unchanged. Check small models are not padded to the budget.
- [ ] Review exact dependency and sample licenses. Only after actual tests:

  ```sh
  bash publish.sh publish --with-apk --with-upm --device-verified --unity-verified --licenses-reviewed
  ```

- [ ] Confirm v0.2.10 and upm-v0.2.10 refs, release assets, and the public Git URL
  `https://github.com/takago/GaussianSplat-DotNet.git#upm-v0.2.10` in a fresh project.
  Never force push or overwrite a release. Record actual results and limitations.
