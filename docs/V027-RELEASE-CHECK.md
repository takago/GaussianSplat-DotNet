# v0.2.7 release checklist

Base: published v0.2.6 (149877513d06fd0419bb3ee6cc21de3948dcec07).
Scope: shared Hub signature policies and platform TLS trust; no rendering changes.
Hub v0.7.3 is the target for unsigned HTTPS, with signed older Hub compatibility.

Complete the build, local rendering, Quest, Unity, UPM and redistribution checks
from [v0.2.6](V026-RELEASE-CHECK.md) on the exact new artifacts. Replace the old
signature-required expectation with the three explicit policies below. Prior
release results do not certify v0.2.7.

## Automated tests and release preparation

- [ ] Clean named branch based on v0.2.6, correct origin, .NET 10 SDK and Android
  workload, Android SDK/JDK and pinned official SPZ reference environment.
- [ ] `make remote-test` and `make unity-test`: Core and Unity compatibility
  smoke tests, optional/required/disabled, valid/bad/unknown signatures,
  unsigned SPZ/GLB transport fixtures, SHA-256, cache, format mismatch,
  environment defaults and TLS callback isolation. No Unity runtime claim.
- [ ] `bash publish.sh prepare` completes all release checks and builds the APK,
  notices ZIP and UPM package. Record HEAD and all printed artifact hashes.

## Live HTTPS, Hub and client matrix

- [ ] Trusted CA (including an installed lab CA) and matching hostname: use a
  Caddy-terminated Hub with TLS verification enabled. Confirm normal HTTPS
  requests, generation, download and decoding on Linux, desktop Unity and Quest.
- [ ] Untrusted CA, expired certificate and hostname mismatch: reject with TLS ON.
  TLS OFF is explicit, scoped to one client, produces a warning and never affects
  another normal client. Restore TLS ON after testing; no automatic fallback.
- [ ] On Android distinguish system CA roots from user-added CA roots. Verify
  actual .NET handler trust on the device. User-added roots may require an
  explicit Android network-security policy; do not bypass TLS as a normal solution.
- [ ] Unsigned Hub: Optional with no key, TLS ON. Load Scene/Object in StereoKit;
  load Object and animate GLB in Unity; test TextTo3D and ImageTo3D/camera.
- [ ] Signed Hub: Required with the pinned key; Optional with the same key.
  Reject wrong/missing key or invalid signature in Optional/Required.
- [ ] Mixed old signed/new unsigned content: Optional plus the trusted old key.
  Required still rejects unsigned content. Never automatically accept a new key.
- [ ] Disabled with TLS ON: explicit policy, content labelled Unchecked, SHA-256
  and model validation remain. TLS OFF plus Optional/Disabled produces a warning.
- [ ] Wrong SHA-256, size, UUID, format, corrupt cache and malformed SPZ/GLB
  rejected. Existing API key authorization and no-redirect rules retained.
- [ ] Test an existing pinned-key environment without GS_HUB_SIGNATURE: still
  Required. With no key and no explicit setting: Optional. Check no secret logging.
- [ ] Unity static DisplayAsync still rejects unsigned downloads; instance
  DisplayDownloadedAsync accepts only the selected policy after Hub retrieval.
- [ ] Unity source-update and UPM import/update (including re-import of examples),
  desktop Editor/Player as applicable, Quest APK update with same package ID and
  Android versionCode 33. Verify existing profiles and models remain.

## Publication

- [ ] Review all required dependency/asset notices, exact APK and UPM packages,
  as in the v0.2.6 checklist. No new dependencies or certificate files are needed.
- [ ] No secrets, private models or generated DLLs tracked. Record actual test
  platforms, commands and limitations. Rerun prepare if any commit changes.
- [ ] Only after verification, `bash publish.sh publish --with-apk --with-upm
  --device-verified --unity-verified --licenses-reviewed` (one command line).
  Do not assert flags for tests not performed. No unverified binaries.

## Results

Record actual results here. The development patch does not itself certify builds,
Caddy/Hub deployment, Unity Editor/Player, or Meta Quest runtime.
