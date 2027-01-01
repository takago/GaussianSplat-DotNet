#!/usr/bin/env bash
# v0.2.13 release: build/verify locally, then explicitly publish. No force push.
set -Eeuo pipefail
repo=takago/GaussianSplat-DotNet
tag=v0.2.13
upm_tag=upm-$tag
base=
expected_main=37376f688894bad829c10ba01ac3664c685608c1
apk=dist/GaussianSplat-Viewer-v0.2.13-arm64.apk
upm=dist/jp.takago.gaussiansplat-0.2.13.tgz
notices=dist/GaussianSplat-Viewer-v0.2.13-NOTICES.zip
state=test-logs/release-v0.2.13.state
fail(){ printf 'ERROR: %s\n' "$*" >&2; exit 1; }
usage(){ cat <<'HELP'
  bash publish.sh --check-origin
  bash publish.sh prepare
  bash publish.sh publish --with-apk --with-upm --device-verified --unity-verified --licenses-reviewed
  # Git UPM is always published; --with-upm also attaches the tgz.
prepare: run release checks, official SPZ parity (activate reference venv),
         and build APK + APK notices + local UPM; record HEAD and hashes, no push.
publish: after manual device and Unity regression and documentation/license review,
         push main, source tag, upm branch and UPM tag atomically, then create GitHub release.
         Never force push or overwrite an existing release.
HELP
}
mode=${1:-help}; case "$mode" in help|-h|--help) usage; exit 0;; esac
shift
with_apk=false; with_upm=false; device_verified=false; unity_verified=false; licenses_reviewed=false
case "$mode" in
  prepare|--check-origin) [[ $# == 0 ]] || fail 'Unexpected arguments';;
  publish) for arg in "$@"; do case "$arg" in --with-apk) [[ $with_apk == false ]] || fail 'Duplicate flag'; with_apk=true;; --with-upm) [[ $with_upm == false ]] || fail 'Duplicate flag'; with_upm=true;; --unity-verified) [[ $unity_verified == false ]] || fail 'Duplicate flag'; unity_verified=true;; --licenses-reviewed) [[ $licenses_reviewed == false ]] || fail 'Duplicate flag'; licenses_reviewed=true;; --device-verified) [[ $device_verified == false ]] || fail 'Duplicate flag'; device_verified=true;; *) fail 'Unknown option';; esac; done
    [[ $device_verified == true && $unity_verified == true ]] || fail 'Complete docs/V0213-RELEASE-CHECK.md and pass --device-verified --unity-verified'
    [[ $licenses_reviewed == true ]] || fail 'Git UPM contains binaries; review exact dependency and asset licenses and pass --licenses-reviewed';;
  *) usage; exit 2;;
esac
for cmd in git python3 sha256sum; do command -v "$cmd" >/dev/null || fail "$cmd required"; done
[[ $(git rev-parse --show-toplevel 2>/dev/null) == "$(pwd -P)" ]] || fail 'Run from repository root'
check_origin(){
python3 - <<'PY'
import re, subprocess, sys
pattern=r'(?:(?:git@)?(?:github\.com|ssh\.github\.com):|(?:ssh|https|git)://(?:git@)?(?:github\.com|ssh\.github\.com)(?::\d+)?/)takago/GaussianSplat-DotNet(?:\.git)?/?'
for args in [('remote','get-url','--all','origin'),('remote','get-url','--push','--all','origin')]:
    r=subprocess.run(['git',*args],capture_output=True,text=True)
    urls=r.stdout.splitlines()
    if r.returncode or len(urls)!=1 or not re.fullmatch(pattern,urls[0],re.I):
        sys.exit('Origin fetch/push identity mismatch. No push performed.')
print('Origin fetch/push identity: PASS')
PY
}
check_origin
if [[ $mode == --check-origin ]]; then
  git ls-remote --exit-code origin refs/heads/main >/dev/null
  git ls-remote --exit-code "$(git remote get-url --push origin)" refs/heads/main >/dev/null
  echo 'Origin connectivity: PASS'; exit 0
fi
base=$(git rev-parse --verify 'refs/tags/v0.2.12^{commit}') || fail 'Missing v0.2.12 base tag'
[[ $base == "$expected_main" ]] || fail 'v0.2.12 tag differs from verified release base'
check_tree(){
  [[ -n $(git branch --show-current) ]] || fail 'Expected a named branch'
  for x in rebase-apply rebase-merge MERGE_HEAD CHERRY_PICK_HEAD REVERT_HEAD; do [[ ! -e $(git rev-parse --git-path "$x") ]] || fail 'Finish pending Git operation'; done
  [[ -z $(git status --porcelain) ]] || fail 'Commit/review working-tree changes before release'
  [[ $(git rev-parse 'refs/tags/v0.2.12^{commit}') == "$base" ]] || fail 'Unexpected v0.2.12 tag'
  git merge-base --is-ancestor "$base" HEAD || fail 'HEAD not based on v0.2.12'
  git diff --check "$base" HEAD
  python3 - <<'PY'
import xml.etree.ElementTree as E, subprocess, sys, json
assert E.parse('Directory.Build.props').findtext('.//Version')=='0.2.13'
p=E.parse('samples/StereoKit.Viewer.Android/StereoKit.Viewer.Android.csproj')
assert p.findtext('.//ApplicationDisplayVersion')=='0.2.13' and int(p.findtext('.//ApplicationVersion'))==39
assert p.findtext('.//ApplicationId')=='jp.takago.gaussiansplat.viewer'
upm=json.load(open('src/GaussianSplat.Unity/UPM/package.json'))
assert upm['name']=='jp.takago.gaussiansplat' and upm['version']=='0.2.13'
files=subprocess.check_output(['git','ls-files','-z']).decode().split('\0')
for name in ('magic-circle.glb','magic-circle-namuamidabutsu.glb'):
    if 'samples/GLB/'+name not in files: sys.exit('Missing tracked sample: '+name)
if any(f.startswith(('samples/GaussianArt.Core/','samples/GaussianArt/','tests/GaussianArtSmoke/')) for f in files): sys.exit('Old generator still tracked')
for f in files:
    if not f: continue
    if f.lower().endswith(('.splat','.ply','.apk','.aab','.keystore','.jks','.pfx','.pem','.log','.zip','.spz','.sog','.asog','.nupkg','.tgz','.dll')) or f.startswith(('dist/','test-logs/','samples/External/')) or f.rsplit('/',1)[-1]=='servers.json' or '/server-cache/' in '/'+f or f.rsplit('/',1)[-1].startswith('.env'):
        sys.exit('Unexpected tracked data/build/secret file: '+f)
    if f.lower().endswith('.glb') and f not in ['samples/GLB/'+n+'.glb' for n in ['torus-static','torus-animated','robot-animated','magic-circle','magic-circle-namuamidabutsu','summoning-circle-flat']]+['samples/ViewCheck/'+n+'.glb' for n in ['torus-face-on','torus-face-on-node','torus-pitch']]:
        sys.exit('Unexpected tracked GLB: '+f)
print('Version and tracked-file policy: PASS')
PY
}
check_tree
head=$(git rev-parse HEAD)
if [[ $mode == prepare ]]; then
  mkdir -p test-logs
  rm -f -- "$state"
  make release-check
  # Independent oracle; activate the pinned reference venv before prepare.
  bash tools/spz-reference.sh
  make build
  make quest-apk
  python3 tools/apk-notices.py
  make unity-package
  [[ -s $apk && -s $upm && -s $notices ]] || fail 'Missing APK, notices or UPM package'
  check_tree
  [[ $(git rev-parse HEAD) == "$head" ]] || fail 'HEAD changed during prepare'
  hash=$(sha256sum "$apk" | cut -d' ' -f1)
  upm_hash=$(sha256sum "$upm" | cut -d' ' -f1)
  notices_hash=$(sha256sum "$notices" | cut -d' ' -f1)
  # Local Git URL for testing the exact prepared package without remote writes.
  root=$(pwd -P)
  preview=$(mktemp -d "$root/test-logs/upm-preview.XXXXXX.git")
  git init --bare --quiet "$preview"
  git -C "$preview" config user.name 'GaussianSplat UPM preview'
  git -C "$preview" config user.email 'preview@example.invalid'
  preview_commit=$(cd "$preview" && python3 "$root/tools/upm-git-tree.py" "$root/$upm" "$tag" "$head")
  git -C "$preview" update-ref refs/heads/upm "$preview_commit"
  git -C "$preview" symbolic-ref HEAD refs/heads/upm
  preview_url=$(python3 -c 'from pathlib import Path; import sys; print(Path(sys.argv[1]).as_uri())' "$preview")
  printf '%s\n%s\n%s\n%s\n' "$head" "$hash" "$upm_hash" "$notices_hash" > "$state.tmp"
  mv "$state.tmp" "$state"
  printf 'Prepared locally; nothing pushed.\nCommit: %s\nAPK: %s\nSHA256: %s\nUPM: %s\nSHA256: %s\nAPK notices: %s\nSHA256: %s\n' "$head" "$apk" "$hash" "$upm" "$upm_hash" "$notices" "$notices_hash"
  echo 'Review REVIEW.txt inside the notices ZIP and UPM supplemental notices before --licenses-reviewed.'
  echo "Local Unity Git URL: ${preview_url}#upm"
  echo 'Install this APK and test this exact UPM Git preview; complete docs/V0213-RELEASE-CHECK.md before publishing.'
  echo 'Publish: bash publish.sh publish --with-apk --with-upm --device-verified --unity-verified --licenses-reviewed'
  exit 0
fi
command -v gh >/dev/null || fail 'GitHub CLI required'
[[ -f $state && -s $apk && -s $upm && -s $notices ]] || fail 'Run prepare first'
mapfile -t prepared < "$state"
[[ ${#prepared[@]} == 4 && ${prepared[0]} == "$head" && ${prepared[1]} == "$(sha256sum "$apk" | cut -d' ' -f1)" && ${prepared[2]} == "$(sha256sum "$upm" | cut -d' ' -f1)" && ${prepared[3]} == "$(sha256sum "$notices" | cut -d' ' -f1)" ]] || fail 'HEAD/APK/UPM/notices differs from prepared state; prepare again'
# Verify both the authenticated repository and remote main; do not override SSH settings.
[[ $(gh api "repos/$repo" --jq .full_name) == "$repo" ]] || fail 'GitHub repository verification failed'
if gh release view "$tag" --repo "$repo" >/dev/null 2>&1; then fail 'Release already exists; nothing overwritten'; fi
if git show-ref --verify --quiet "refs/tags/$tag"; then fail 'Local release tag already exists; inspect manually'; fi
remote_tag=$(git ls-remote origin "refs/tags/$tag")
[[ -z $remote_tag ]] || fail 'Remote tag already exists; inspect manually'
push_url=$(git remote get-url --push origin)
remote_tag=$(git ls-remote "$push_url" "refs/tags/$tag")
[[ -z $remote_tag ]] || fail 'Push endpoint tag already exists; inspect manually'
git fetch origin refs/heads/main
remote_main=$(git rev-parse FETCH_HEAD)
[[ $remote_main == "$expected_main" ]] || fail 'Remote main changed since release setup; reconcile before publishing'
git merge-base --is-ancestor "$remote_main" "$head" || fail 'Remote main has divergent commits; reconcile manually'
[[ $(git ls-remote --exit-code "$push_url" refs/heads/main | cut -f1) == "$remote_main" ]] || fail 'Fetch/push main differs'
check_tree
[[ $(git rev-parse HEAD) == "$head" ]] || fail 'HEAD changed'
source tools/publish-upm.sh
prepare_upm_commit
# Both annotated tags are immutable; no checkout, force-push or tag overwrite.
git tag -a "$tag" "$head" -m "GaussianSplat-DotNet $tag"
git tag -a "$upm_tag" "$upm_commit" -m "GaussianSplat-DotNet UPM $tag"
if ! git push --atomic origin "${head}:refs/heads/main" "refs/tags/$tag:refs/tags/$tag" "${upm_commit}:refs/heads/upm" "refs/tags/$upm_tag:refs/tags/$upm_tag"; then
  fail 'Atomic push failed or status unknown; local tags retained. Inspect all four remote refs before retry.'
fi
assets=(); if [[ $with_apk == true ]]; then assets+=("$apk" "$notices"); fi
if [[ $with_upm == true ]]; then assets+=("$upm"); fi
if ! gh release create "$tag" "${assets[@]}" --repo "$repo" --verify-tag --title "$tag" --notes-file RELEASE_NOTES.md; then
  fail 'Main/source tag and UPM branch/tag were pushed, but release creation failed or status unknown. Inspect gh release view and create manually if absent; do not rerun push blindly.'
fi
printf 'Published: https://github.com/%s/releases/tag/%s\nUnity Git URL: https://github.com/%s.git#%s\nLocal development branch retained.\n' "$repo" "$tag" "$repo" "$upm_tag"
