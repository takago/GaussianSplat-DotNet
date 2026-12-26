# v0.1.6 release checklist

Do not publish until the local tests and the final versioned APK have been checked. dev12 qualitative checks are not proof that the release APK has been tested.

```sh
bash publish.sh --check-origin
bash publish.sh prepare
make quest-install
make quest-stop
```

- Confirm `make release-check` completes (core, view selection, launch, library, scene and GaussianArt regression checks). Review APK build output and SHA256.
- Cold start from Quest icon; load train/room with matching cameras, verify Scene navigation. Switch scenes with Objects present; verify No Scene, failed/cancelled load, visibility and animation state.
- Add both GaussianArt samples; direct pinch, two-hand scaling, panel interaction, minimized mode, passthrough switching, camera changes while Object is selected. Confirm no duplicate XR activity on exit/relaunch.
- Check available memory, repeated replacement/removal and logcat; no new quantitative performance claim without measurements. Check Linux PLY/SPLAT and GLB paths.
- Verify README and notices; do not commit external models, generated GLBs, APKs, logs or secrets. Check applicable third-party rights (including the rendered Noto text masks).
- Review git status, final commit, remote main/tag and prepared APK hash. Verify signing key compatibility.

```sh
bash publish.sh publish --with-apk --device-verified
```

The existing release script checks repository identity, version, clean tree, prepared HEAD/APK hash and remote ancestry; the v0.1.6 release additionally requires remote main still at v0.1.5. It atomically pushes main/tag without force, then creates the GitHub release. Never overwrite an existing release; inspect partial failures before retrying. The local development branch remains intact.
