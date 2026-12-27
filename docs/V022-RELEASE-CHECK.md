# v0.2.2 release checklist

Base: v0.2.1. Android versionCode 28, unchanged application ID and signing key.
The two original animated GaussianArt GLBs are checked into `samples/GLB/`.
The C# procedural generator was removed; its source remains in the v0.2.1 tag.

## Prepare (no push)

Review and commit the candidate, including both binary GLBs. Activate the
pinned SPZ reference environment described in [V019-DEV2-SPZ.md](V019-DEV2-SPZ.md).

```sh
bash publish.sh --check-origin
bash publish.sh prepare
```

The release script requires the two tracked GLBs, runs release-check (including
BundledArtSmoke), official SPZ parity, desktop build and APK build. APK checks
compare both sample assets byte-for-byte with the repository. HEAD and the APK
SHA-256 are recorded. Do not bypass failures.

## Final-build verification

- PC: run `./run.sh --server-viewer`, open Add Object, select both samples.
  Confirm independent moving layers, continuous 12-second loops, no network
  requirement and ordinary local/server Object and Scene workflows.
- Quest: `make quest-install`, `make quest-start`. In Add Object verify
  Sample: Astral and Sample: Nembutsu with a disconnected server. Test count,
  load, animation, grab, transforms, passthrough, removal and relaunch.
- Check existing PLY/SPLAT/SPZ/GLB loading, scene/object budgets, remote signature
  and cache regressions. See [v0.2.1 checklist](V021-RELEASE-CHECK.md) for details.
- Do not claim testing on Quest 3/3S unless actually performed.

## Publish

Only after the final APK and PC tests pass:

```sh
bash publish.sh publish --with-apk --device-verified
```

No force push; exact v0.2.1 baseline and prepared HEAD/APK are checked.
