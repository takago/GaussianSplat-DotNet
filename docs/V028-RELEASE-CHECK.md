# v0.2.8 release checklist

Base: published v0.2.7 (0a5bd632e0f1c66dd6120aa7d97dda0e4286330c).
Scope: Git URL UPM distribution and version metadata only. Hub and rendering
behavior remain unchanged. Complete the [v0.2.7 checklist](V027-RELEASE-CHECK.md)
on the new artifacts (use the new base, package version and Android versionCode
34). Previous attestations do not certify the new release.

- [ ] `bash publish.sh prepare` succeeds in the official SPZ reference venv.
  Record the source HEAD and all three hashes; rerun after any source change.
- [ ] Test `Local Unity Git URL:` printed by prepare in a fresh Unity 6 URP
  project, via Package Manager > Install package from git URL. No change to
  tarball security policy is needed for the Git route. Check version 0.2.8,
  import Examples, test Robot animation, Hub Objects, Text to 3D and Image to 3D.
  Use trusted TLS and the configured Hub policy; never embed API keys in assets.
- [ ] Complete Linux, desktop Unity and Quest runtime regressions and review
  exact dependency and bundled sample notices before setting attestation flags.
- [ ] Check source tree is clean, remote main is the verified base, and no
  source or UPM tag for this release exists. The Git UPM package is mandatory;
  `--with-upm` additionally attaches the tgz to the GitHub Release.
- [ ] After all tests and license review, run:

  ```sh
  bash publish.sh publish --with-apk --with-upm --device-verified --unity-verified --licenses-reviewed
  ```

- [ ] Confirm all four refs (main, v0.2.8, upm, upm-v0.2.8), and verify the
  GitHub Release assets. The UPM commit message records source commit and exact
  tgz SHA-256. Confirm a fresh Unity project can import the published URL:
  `https://github.com/takago/GaussianSplat-DotNet.git#upm-v0.2.8`.
- [ ] If an atomic push fails, inspect the remote and retained local tags.
  Never force push or reuse a published tag. If release creation alone fails,
  inspect GitHub Releases and create the missing release with the already
  published tag and reviewed assets; do not blindly rerun publish.

Record actual results and limitations outside the source tree during acceptance.
Local preview repositories are under ignored `test-logs/`; keep the chosen
preview until Unity testing is complete. They can be deleted afterwards.
