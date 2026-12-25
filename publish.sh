#!/usr/bin/env bash
# Initial public preview only. No force push, no changes to other repositories.
set -euo pipefail
cd -- "$(dirname -- "$0")"
repo=takago/GaussianSplat-DotNet
tag=v0.1.0-dev3-quest1
fail(){ echo "ERROR: $*" >&2; exit 1; }
[[ -f src/GaussianSplat.Core/GaussianSplat.Core.csproj && -f RELEASE_NOTES.md ]] || fail 'Run from the extracted preview directory.'
root=$(pwd -P)
check_root(){ [[ -d .git && $(git rev-parse --show-toplevel) == "$root" ]] || fail 'Not a standalone Git repository at this directory.'; }
check_files(){
  python3 - <<'PY'
import pathlib, subprocess, sys
files=subprocess.check_output(['git','ls-files','-z']).decode().split('\0')
allowed_glb={f'samples/GLB/{n}.glb' for n in ['torus-static','torus-animated','robot-animated']} | {f'samples/ViewCheck/{n}.glb' for n in ['torus-face-on','torus-face-on-node','torus-pitch']}
for f in filter(None,files):
    p=pathlib.Path(f)
    if (not p.is_file() or p.is_symlink() or p.stat().st_size>2*1024*1024 or
        any(x in {'bin','obj','test-logs','dist','External','__pycache__'} for x in p.parts) or
        p.suffix.lower() in {'.ply','.splat','.spz','.sog','.asog','.apk','.aab','.nupkg','.zip','.log','.sks','.pem','.pfx','.jks','.keystore'} or
        (p.suffix.lower()=='.glb' and f not in allowed_glb) or p.name.startswith('.env')):
        sys.exit(f'Unexpected tracked file: {f}')
print('Tracked file audit: PASS')
PY
}
case "${1:-help}" in
prepare)
  # Refuse to initialize inside another Git worktree.
  if git rev-parse --is-inside-work-tree >/dev/null 2>&1; then check_root; else
    [[ ! -e .git ]] || fail 'Unexpected .git entry.'
    git init -b main
  fi
  check_root
  [[ $(git branch --show-current) == main ]] || fail 'Expected main branch.'
  [[ -z $(git remote) ]] || fail 'Existing remote; use a fresh extracted preview directory.'
  python3 samples/GLB/validate.py
  python3 samples/ViewCheck/validate.py
  ./test.sh prepare
  # Explicit source roots only; .gitignore excludes external data and generated artifacts.
  git add -- .gitignore LICENSE README.md RELEASE_NOTES.md TESTING.md QUEST.md Directory.Build.props Makefile run.sh test.sh publish.sh docs samples src tests tools
  check_files
  git diff --cached --stat
  if ! git diff --cached --quiet; then git commit -m 'Initial experimental GaussianSplat-DotNet preview'; fi
  echo 'Prepared locally. No repository created and nothing pushed.'
  echo 'Review README.md, LICENSE, RELEASE_NOTES.md and git status.'
  echo 'If public MIT distribution is approved, run: bash publish.sh publish --accept-mit'
  ;;
publish)
  [[ ${2:-} == --accept-mit ]] || fail 'Review LICENSE first; use publish --accept-mit to approve public MIT distribution.'
  check_root
  [[ $(git branch --show-current) == main ]] || fail 'Expected main branch.'
  [[ -z $(git status --porcelain) ]] || fail 'Uncommitted or untracked files. Review git status.'
  check_files
  command -v gh >/dev/null || fail 'GitHub CLI required.'
  [[ $(gh api user --jq .login) == takago ]] || fail 'Authenticate gh as takago first.'
  if ! git remote get-url origin >/dev/null 2>&1; then
    [[ -z $(git remote) ]] || fail 'Unexpected remote.'
    if gh repo view "$repo" --json nameWithOwner >/dev/null 2>&1; then
      fail 'Repository already exists; refusing to attach automatically. Review it manually.'
    fi
    gh repo create "$repo" --public --description 'Experimental .NET Gaussian Splatting library and StereoKit viewer'
    git remote add origin git@github.com:takago/GaussianSplat-DotNet.git
  fi
  # Validate both effective URLs after insteadOf/pushInsteadOf processing.
  python3 - "$(git remote get-url origin)" "$(git remote get-url --push origin)" <<'PY'
import sys, re, urllib.parse
for url in sys.argv[1:]:
    if re.fullmatch(r'(?:git@)?(?:github\.com|ssh\.github\.com):takago/GaussianSplat-DotNet(?:\.git)?',url,re.I): continue
    u=urllib.parse.urlsplit(url)
    if (u.scheme in {'https','ssh','git'} and u.hostname in {'github.com','ssh.github.com'} and u.path.rstrip('/').removesuffix('.git').lower()=='/takago/gaussiansplat-dotnet' and not u.query and not u.fragment): continue
    sys.exit('Origin is not the expected GitHub repository; refusing to push.')
print('Origin identity: PASS')
PY
  [[ $(gh repo view "$repo" --json nameWithOwner,visibility --jq '.nameWithOwner+":"+.visibility') == "$repo:PUBLIC" ]] || fail 'Unexpected repository identity or visibility.'
  # Existing branch/tag may only refer to this exact local commit. Never force push.
  head=$(git rev-parse HEAD)
  refs=$(git ls-remote origin refs/heads/main "refs/tags/$tag" "refs/tags/$tag^{}")
  remote_main=$(awk '$2=="refs/heads/main" {print $1}' <<< "$refs")
  remote_tag=$(awk -v t="refs/tags/$tag" '$2==t {print $1}' <<< "$refs")
  remote_peeled=$(awk -v t="refs/tags/$tag^{}" '$2==t {print $1}' <<< "$refs")
  [[ -z $remote_main || $remote_main == "$head" ]] || fail 'Remote main has other history; refusing.'
  [[ -z $remote_tag || ${remote_peeled:-$remote_tag} == "$head" ]] || fail 'Remote tag differs; refusing.'
  if git rev-parse -q --verify "refs/tags/$tag" >/dev/null; then
    [[ $(git rev-parse "$tag^{commit}") == "$head" ]] || fail 'Local tag differs; refusing.'
  else
    git tag -a "$tag" -m 'Experimental source preview (Quest unverified)'
  fi
  git push -u origin main
  git push origin "refs/tags/$tag"
  if ! gh release view "$tag" --repo "$repo" >/dev/null 2>&1; then
    gh release create "$tag" --repo "$repo" --verify-tag --prerelease --title "$tag (experimental preview)" --notes-file RELEASE_NOTES.md
  fi
  echo "https://github.com/$repo/releases/tag/$tag"
  ;;
*) echo 'bash publish.sh prepare | publish --accept-mit'; exit 2;;
esac
