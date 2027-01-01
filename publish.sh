#!/usr/bin/env bash
# Stable release: atomic fast-forward of main/upm and creation of immutable tags.
set -Eeuo pipefail
repo=takago/GaussianSplat-DotNet
tag=v0.3.1
upm_tag=upm-$tag
apk=dist/GaussianSplat-Viewer-$tag-arm64.apk
upm=dist/jp.takago.gaussiansplat-${tag#v}.tgz
notices=dist/GaussianSplat-Viewer-$tag-NOTICES.zip
state=test-logs/release-$tag.state
fail(){ printf 'ERROR: %s\n' "$*" >&2; exit 1; }
usage(){ cat <<'HELP'
  bash publish.sh --check-origin
  bash publish.sh prepare [--with-apk]
  bash publish.sh publish --unity-verified --unity-voice-verified --voice-verified --licenses-reviewed [--with-apk --device-verified]
  # --with-upm is accepted for compatibility; the single UPM is always attached.
prepare: run release checks, official SPZ parity (activate reference venv),
         build UPM (and optional Quest Viewer APK + notices), record HEAD and hashes.
publish: after testing the exact UPM and reviewing licenses, publish two immutable
         tags, fast-forward main/upm, and create a regular GitHub release.
         StereoKit voice with v0.4.1 must be tested; Unity voice must be tested; SRD remains experimental.
HELP
}
mode=${1:-help}; case "$mode" in help|-h|--help) usage; exit 0;; esac
shift
with_apk=false; device_verified=false; unity_verified=false; licenses_reviewed=false; voice_verified=false; unity_voice_verified=false
case "$mode" in
  --check-origin) [[ $# == 0 ]] || fail 'Unexpected arguments';;
  prepare|publish) for arg in "$@"; do case "$arg" in
    --with-apk) with_apk=true;;
    --with-upm) :;;
    --unity-verified) [[ $mode == publish ]] || fail 'Verification flags are for publish'; unity_verified=true;;
    --device-verified) [[ $mode == publish ]] || fail 'Verification flags are for publish'; device_verified=true;;
    --unity-voice-verified) [[ $mode == publish ]] || fail 'Verification flags are for publish'; unity_voice_verified=true;;
    --voice-verified) [[ $mode == publish ]] || fail 'Verification flags are for publish'; voice_verified=true;;
    --licenses-reviewed) [[ $mode == publish ]] || fail 'Verification flags are for publish'; licenses_reviewed=true;;
    *) fail 'Unknown option';;
  esac; done;;
  *) usage; exit 2;;
esac
if [[ $mode == publish ]]; then
  [[ $unity_verified == true && $unity_voice_verified == true && $voice_verified == true && $licenses_reviewed == true ]] || fail 'Test exact single UPM including Unity voice, StereoKit voice v0.4.1, and review licenses before publish'
  [[ $with_apk == false || $device_verified == true ]] || fail 'Verify exact optional Quest Viewer APK before publish'
fi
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
base=$(git rev-parse --verify 'refs/tags/v0.3.0^{commit}') || fail 'Missing v0.3.0 base tag; fetch the official tag'
check_tree(){
  [[ -n $(git branch --show-current) ]] || fail 'Expected a named branch'
  for x in rebase-apply rebase-merge MERGE_HEAD CHERRY_PICK_HEAD REVERT_HEAD; do [[ ! -e $(git rev-parse --git-path "$x") ]] || fail 'Finish pending Git operation'; done
  [[ -z $(git status --porcelain) ]] || fail 'Commit/review working-tree changes before release'
  [[ $(git rev-parse 'refs/tags/v0.3.0^{commit}') == "$base" ]] || fail 'Unexpected v0.3.0 tag'
  git merge-base --is-ancestor "$base" HEAD || fail 'HEAD not based on v0.3.0'
  git diff --check "$base" HEAD
  python3 - <<'PY'
import xml.etree.ElementTree as E, subprocess, sys, json
assert E.parse('Directory.Build.props').findtext('.//Version')=='0.3.1'
for name in ('GaussianAIWorld.Shared', 'GaussianAIWorld.Hub.Unity', 'GaussianAIWorld.Hub', 'StereoKit.AIWorld'):
    assert E.parse(f'samples/{name}/{name}.csproj').findtext('.//Version')=='0.3.1'
voice=E.parse('samples/StereoKit.AIWorld/StereoKit.AIWorld.csproj')
for name in ('VoiceEngine.Core','VoiceEngine.StereoKit'):
    assert [e.get('Version') for e in voice.findall('.//PackageReference') if e.get('Include')==name]==['0.4.1']
p=E.parse('samples/StereoKit.Viewer.Android/StereoKit.Viewer.Android.csproj')
assert p.findtext('.//ApplicationDisplayVersion')=='0.3.1' and int(p.findtext('.//ApplicationVersion'))==41
assert p.findtext('.//ApplicationId')=='jp.takago.gaussiansplat.viewer'
upm=json.load(open('src/GaussianSplat.Unity/UPM/package.json'))
assert upm['name']=='jp.takago.gaussiansplat' and upm['version']=='0.3.1'
assert upm['dependencies']['jp.takago.voiceengine']=='0.4.1'
files=subprocess.check_output(['git','ls-files','-z']).decode().split('\0')
for name in ('magic-circle.glb','magic-circle-namuamidabutsu.glb','summoning-circle-flat.glb'):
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
artifacts=("$upm")
if [[ $with_apk == true ]]; then artifacts+=("$apk" "$notices"); fi
record(){
  printf '%s\n%s\n' "$head" "$with_apk"
  sha256sum "${artifacts[@]}"
}
if [[ $mode == prepare ]]; then
  mkdir -p test-logs
  rm -f -- "$state"
  make release-check
  bash tools/spz-reference.sh
  make build
  d=${DOTNET:-dotnet}; if ! command -v "$d" >/dev/null; then d="$HOME/.dotnet/dotnet"; fi
  "$d" build -c Release -p:AIWorldVoice=true samples/StereoKit.AIWorld/StereoKit.AIWorld.csproj
  make unity-package
  if [[ $with_apk == true ]]; then
    make quest-apk
    python3 tools/apk-notices.py
  fi
  for asset in "${artifacts[@]}"; do [[ -s $asset ]] || fail "Missing asset: $asset"; done
  check_tree
  [[ $(git rev-parse HEAD) == "$head" ]] || fail 'HEAD changed during prepare'
  root=$(pwd -P)
  preview=$(mktemp -d "$root/test-logs/upm-preview.XXXXXX.git")
  git init --bare --quiet "$preview"
  git -C "$preview" config user.name 'GaussianSplat UPM preview'
  git -C "$preview" config user.email 'preview@example.invalid'
  preview_commit=$(cd "$preview" && python3 "$root/tools/upm-git-tree.py" "$root/$upm" "$tag" "$head")
  git -C "$preview" update-ref refs/heads/upm "$preview_commit"
  git -C "$preview" symbolic-ref HEAD refs/heads/upm
  preview_url=$(python3 -c 'from pathlib import Path; import sys; print(Path(sys.argv[1]).as_uri())' "$preview")
  record > "$state.tmp"; mv "$state.tmp" "$state"
  echo 'Prepared locally; nothing pushed.'; cat "$state"
  echo "Local Unity Git URL: ${preview_url}#upm"
  echo 'See docs/V031-RELEASE-CHECK.md. Test the exact single UPM including Unity voice and StereoKit voice v0.4.1; optional APK must be device-tested.'
  exit 0
fi
command -v gh >/dev/null || fail 'GitHub CLI required'
[[ -f $state ]] || fail 'Run prepare first'
for asset in "${artifacts[@]}"; do [[ -s $asset ]] || fail "Missing asset: $asset"; done
[[ $(record) == "$(cat "$state")" ]] || fail 'HEAD, options or artifact hashes changed; prepare again'
[[ $(gh api "repos/$repo" --jq .full_name) == "$repo" ]] || fail 'GitHub repository verification failed'
if gh release view "$tag" --repo "$repo" >/dev/null 2>&1; then fail 'Release already exists; nothing overwritten'; fi
push_url=$(git remote get-url --push origin)
for ref in "$tag" "$upm_tag"; do
  if git show-ref --verify --quiet "refs/tags/$ref"; then fail "Local tag exists: $ref"; fi
  [[ -z $(git ls-remote origin "refs/tags/$ref") ]] || fail "Remote tag exists: $ref"
  [[ -z $(git ls-remote "$push_url" "refs/tags/$ref") ]] || fail "Push endpoint tag exists: $ref"
done
# Confirm official stable base tag and both fetch/push endpoints.
remote_base=$(git ls-remote origin 'refs/tags/v0.3.0' 'refs/tags/v0.3.0^{}')
[[ -n $remote_base && $remote_base == "$(git ls-remote "$push_url" 'refs/tags/v0.3.0' 'refs/tags/v0.3.0^{}')" ]] || fail 'Stable tag differs between endpoints'
peeled=$(awk '$2=="refs/tags/v0.3.0^{}"{print $1}' <<< "$remote_base")
if [[ -z $peeled ]]; then peeled=$(awk '$2=="refs/tags/v0.3.0"{print $1}' <<< "$remote_base"); fi
[[ $peeled == "$base" ]] || fail 'Local stable tag differs from official tag'
check_tree
[[ $(git rev-parse HEAD) == "$head" && $(record) == "$(cat "$state")" ]] || fail 'HEAD or artifacts changed'
# Never publish over divergent or unexpected source history.
git fetch --no-tags origin refs/heads/main
remote_main=$(git rev-parse FETCH_HEAD)
[[ $remote_main == "$base" ]] || fail 'Remote main differs from v0.3.0; reconcile before publishing'
[[ $(git ls-remote --exit-code "$push_url" refs/heads/main | cut -f1) == "$remote_main" ]] || fail 'Fetch/push main differs'
git merge-base --is-ancestor "$remote_main" "$head" || fail 'Remote main diverges'
# Preserve the existing UPM branch history and use the exact prepared tarball.
source tools/publish-upm.sh
prepare_upm_commit
check_tree
[[ $(git rev-parse HEAD) == "$head" && $(record) == "$(cat "$state")" ]] || fail 'HEAD or artifacts changed'
git tag -a "$tag" "$head" -m "GaussianSplat-DotNet $tag"
git tag -a "$upm_tag" "$upm_commit" -m "GaussianSplat-DotNet UPM $tag"
if ! git push --atomic origin "$head:refs/heads/main" "refs/tags/$tag:refs/tags/$tag" "$upm_commit:refs/heads/upm" "refs/tags/$upm_tag:refs/tags/$upm_tag"; then
  fail 'Atomic push failed or status unknown; local tags retained. Inspect all four remote refs before retry.'
fi
if ! gh release create "$tag" "${artifacts[@]}" --repo "$repo" --verify-tag --title "$tag" --notes-file RELEASE_NOTES.md; then
  fail 'Branches and tags pushed but release creation failed/status unknown; inspect gh release view and create manually if absent.'
fi
printf 'Published: https://github.com/%s/releases/tag/%s\nUnity Git URL: https://github.com/%s.git#%s\nLocal development branch retained.\n' "$repo" "$tag" "$repo" "$upm_tag"
