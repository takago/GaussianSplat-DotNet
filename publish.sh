#!/usr/bin/env bash
# GaussianSplat-DotNet v0.1.0 experimental release. Run from current repo root.
set -euo pipefail
repo=takago/GaussianSplat-DotNet
version=0.1.0
tag=v$version
apk=dist/GaussianSplat-Viewer-v0.1.0-arm64.apk
state=test-logs/release-v0.1.0.state
fail(){ printf 'ERROR: %s\n' "$*" >&2; exit 1; }
usage(){ cat <<'EOF'
Run from the existing GaussianSplat-DotNet Git repository root.
  bash ~/Downloads/publish-gaussiansplat-v010.sh prepare
  bash ~/Downloads/publish-gaussiansplat-v010.sh publish
  bash ~/Downloads/publish-gaussiansplat-v010.sh publish --with-apk
prepare: update release metadata/docs, build and test, audit, commit locally.
publish: push main and v0.1.0 without force, create experimental pre-release.
--with-apk: also attach the locally built development-signed ARM64 APK.
No external scans, generated binaries or private files are committed.
EOF
}
mode=${1:-help}
case "$mode" in help|-h|--help) usage; exit 0;; prepare) [[ $# == 1 ]] || fail 'prepare takes no arguments';; publish) [[ $# == 1 || ( $# == 2 && ${2:-} == --with-apk ) ]] || fail 'Unknown publish option';; *) usage; exit 2;; esac
for cmd in git python3 gh make sha256sum; do command -v "$cmd" >/dev/null || fail "$cmd is required"; done
root=$(pwd -P)
[[ $(git rev-parse --show-toplevel 2>/dev/null) == "$root" ]] || fail 'Run from the repository root.'
[[ $(git branch --show-current) == main ]] || fail 'Expected main branch.'
[[ -f src/GaussianSplat.Core/GaussianSplat.Core.csproj && -f samples/Viewer.Android/QuestViewer.cs ]] || fail 'Not the renamed GaussianSplat-DotNet repository.'
check_origin(){
  # Honor SSH port 443, ProxyCommand and url.*.insteadOf/pushInsteadOf.
  python3 - <<'PY'
import re, subprocess, sys
for args in [('remote','get-url','--all','origin'),('remote','get-url','--push','--all','origin')]:
    urls=subprocess.check_output(['git',*args],text=True).splitlines()
    if len(urls)!=1 or not re.fullmatch(r'(?:(?:git@)?(?:github\.com|ssh\.github\.com):|(?:ssh|https|git)://(?:git@)?(?:github\.com|ssh\.github\.com)(?::\d+)?/)takago/GaussianSplat-DotNet(?:\.git)?/?',urls[0],re.I):
        sys.exit('Origin fetch/push is not the expected single repository. No push performed.')
print('Origin identity: PASS')
PY
  [[ $(gh api user --jq .login) == takago ]] || fail 'Authenticate gh as takago.'
  [[ $(gh repo view "$repo" --json nameWithOwner,visibility --jq '.nameWithOwner+":"+.visibility') == "$repo:PUBLIC" ]] || fail 'Expected existing public repository.'
  git ls-remote --exit-code origin refs/heads/main >/dev/null
  git fetch --no-tags origin main
  git merge-base --is-ancestor FETCH_HEAD HEAD || fail 'Remote main has new/divergent commits; reconcile first.'
}
check_origin
# Require the known fixes rather than silently releasing an older checkout.
python3 - <<'PY'
from pathlib import Path
v=Path('samples/Viewer.Android/QuestViewer.cs').read_text()
r=Path('src/GaussianSplat.StereoKit/GaussianRenderer.cs').read_text()
a=Path('samples/Viewer.Android/MainActivity.cs').read_text()
for needle,s in [('AndroidXrProcess.Start',a),('Separate panels and train reference views v1.',v),('Quest panel priority v1.',v),('SetPanelPriority(bool enabled)',r),('Bring model within reach',v),('TrainViews',v),('grab.Step',v)]:
    if needle not in s: raise SystemExit('Missing expected fix: '+needle+'; apply previous fixes and retry.')
for name in ['AndroidXrProcess.cs','GrabMath.cs','ModelGrab.cs']:
    if not (Path('samples/Viewer.Android')/name).is_file(): raise SystemExit('Missing '+name)
print('Expected Quest features: PASS (source markers only)')
PY
# Check the full candidate source set; do not stage arbitrary new files.
audit(){ python3 - "$1" <<'PY'
from pathlib import Path
import subprocess,sys,re
mode=sys.argv[1]
def paths(*args): return {s.decode() for s in subprocess.check_output(['git','ls-files','-z',*args]).split(b'\0') if s}
new_allowed={'docs/QUEST-RELAUNCH.md','docs/THIRD-PARTY-NOTICES.md','samples/Viewer.Android/AndroidXrProcess.cs','samples/Viewer.Android/GrabMath.cs','samples/Viewer.Android/ModelGrab.cs'}
tracked=paths('--cached'); untracked=paths('--others','--exclude-standard')
if untracked-new_allowed:
    print('Unexpected untracked files (move outside repo or review explicitly):',*sorted(untracked-new_allowed),sep='\n',file=sys.stderr);sys.exit(1)
allowed_glb={f'samples/GLB/{x}.glb' for x in ['torus-static','torus-animated','robot-animated']}|{f'samples/ViewCheck/{x}.glb' for x in ['torus-face-on','torus-face-on-node','torus-pitch']}
for f in sorted(tracked|untracked):
    p=Path(f)
    if mode=='work' and not p.exists() and not p.is_symlink(): continue # tracked deletion, review diff
    if not p.is_file() or p.is_symlink() or p.stat().st_size>2*1024*1024 or any(x in {'bin','obj','dist','test-logs','External','__pycache__'} for x in p.parts) or p.name.startswith('.env') or p.suffix.lower() in {'.ply','.splat','.spz','.sog','.asog','.apk','.aab','.zip','.nupkg','.log','.sks','.pem','.pfx','.jks','.keystore','.bak'} or (p.suffix.lower()=='.glb' and f not in allowed_glb):
        sys.exit('Unexpected release file: '+f)
    if '.bak_' in p.name: sys.exit('Backup file: '+f)
print('Source file audit: PASS')
PY
}
check_tag(){
  local h=$1 refs rt rp
  if git show-ref --verify --quiet "refs/tags/$tag"; then [[ $(git rev-parse "$tag^{commit}") == "$h" ]] || fail 'Local release tag points elsewhere.'; fi
  refs=$(git ls-remote origin "refs/tags/$tag" "refs/tags/$tag^{}")
  rt=$(awk -v t="refs/tags/$tag" '$2==t{print $1}' <<< "$refs")
  rp=$(awk -v t="refs/tags/$tag^{}" '$2==t{print $1}' <<< "$refs")
  [[ -z $rt || ${rp:-$rt} == "$h" ]] || fail 'Remote release tag points elsewhere.'
}
if [[ $mode == prepare ]]; then
  # Never overwrite an existing release tag with an unpublished new commit.
  if git show-ref --verify --quiet "refs/tags/$tag" || [[ -n $(git ls-remote origin "refs/tags/$tag") ]]; then fail 'v0.1.0 tag already exists; use publish for an already prepared release or choose a new version.'; fi
  audit work
  mkdir -p test-logs docs
  rm -f "$state"
  python3 - <<'PY'
from pathlib import Path
import re
# Only release metadata and documentation, not rendering or gesture logic.
def sub(path,pattern,new):
    p=Path(path);s=p.read_text();s,n=re.subn(pattern,new,s)
    if n!=1: raise SystemExit('Unexpected version/asset field: '+path)
    p.write_text(s)
sub('Directory.Build.props',r'<Version>[^<]+</Version>','<Version>0.1.0</Version>')
p=Path('samples/Viewer.Android/Viewer.Android.csproj');s=p.read_text()
s,n=re.subn(r'<ApplicationVersion>(\d+)</ApplicationVersion>',lambda m:f'<ApplicationVersion>{max(2,int(m[1]))}</ApplicationVersion>',s)
if n!=1: raise SystemExit('Unexpected Android version code')
s,n=re.subn(r'<ApplicationDisplayVersion>[^<]+</ApplicationDisplayVersion>','<ApplicationDisplayVersion>0.1.0</ApplicationDisplayVersion>',s)
if n!=1: raise SystemExit('Unexpected Android display version')
p.write_text(s)
sub('tools/quest.sh',r'apk="\$root/dist/[^"\n]+\.apk"','apk="$root/dist/GaussianSplat-Viewer-v0.1.0-arm64.apk"')
p=Path('tools/quest.sh');s=p.read_text().replace('logcat -s GaussianSplatViewer','logcat -s GaussianSplat-XR GaussianSplatViewer');s=s.replace('GaussianSplat-XR GaussianSplat-XR','GaussianSplat-XR');p.write_text(s)
PY
  cat > README.md <<'EOF'
# GaussianSplat-DotNet

Experimental 3D Gaussian Splatting library and viewer for .NET and StereoKit. Independent of MotionAI-DotNet, VoiceEngine-DotNet and Unity. No custom asset format or modified StereoKit runtime.

**v0.1.0 — experimental pre-release.** Basic Linux and Meta Quest rendering have been observed on hardware. Large scenes remain a work in progress; this is not a production renderer or a full glTF conformance implementation.

## Quick start: Linux

Install .NET 10 SDK, bash, make, Python 3 and a working graphics environment. StereoKit 0.3.11 is restored by NuGet.

```sh
./test.sh prepare
./test.sh model samples/ViewCheck/torus-face-on.glb
./test.sh robot
./test.sh model /path/to/model.splat --max 300000 --controls
```

Use `--flip-y` if needed, `--inspect` for metadata without GPU initialization, and `./test.sh help` for tests. Generated GLB fixtures are included; external scans are not.

## Quick start: Meta Quest

Requires the .NET 10 Android workload, Android SDK/JDK, ADB and developer mode on Quest.

```sh
make quest-apk
make quest-install
make quest-start
# After first launch, transfer a local model:
make quest-push MODEL=/path/to/model.splat
```

The development-signed ARM64 APK is `dist/GaussianSplat-Viewer-v0.1.0-arm64.apk`. Use the same signing key when updating. App ID: `jp.takago.gaussiansplat.viewer`. See [QUEST.md](QUEST.md) for controls and limitations.

## Features

- Original 3DGS PLY and 32-byte SPLAT; a subset of uncompressed `KHR_gaussian_splatting` GLB/glTF (SH0).
- glTF node TRS animation and hierarchical rigid parts; custom StereoKit HLSL anisotropic rendering.
- Pure C# SIMD/radix sorting; asynchronous sorting for static models; quality controls and uniform/opacity-weighted sampling.
- Desktop benchmarks and Quest viewer: model selection, direct hand manipulation, object/scene modes, independent panels, scene navigation and experimental train reference views.
- XR process lifecycle protection after relaunch; optional viewer-only panel-priority rendering and model visibility.

## Evidence and limits

The developer observed the torus and `plush.splat` on Quest 2, with roughly 71 FPS at 50,000 Gaussians in the latter test. The double-image relaunch issue was resolved in the developer's test. The train became recognizable from reference views, but remained visually cluttered. These are earlier interactive observations, not a benchmark of every feature in the final release. Actual refresh rate/MSAA and GPU timings were not independently measured. The final panel-priority change needs headset regression testing.

At present the Quest viewer selects at most 300,000 splats; uniform or opacity-weighted selection is not a true LOD. Large scene quality/performance, accurate camera alignment, memory use, stereo sort order and repeated model changes need further evaluation. Higher SH, GPU sorting, SPZ/SOG/ASOG, VRMA, Gaussian skeletal skinning, MR passthrough and general cameras.json import are not implemented. Panel priority is a viewer-only overlay option, not a solution for correct mixed-geometry occlusion. See [TESTING.md](TESTING.md) and [desktop measurements](docs/TEST-RESULTS.md).

## Layout and development policy

- `src/GaussianSplat.Core`: model loading, animation and CPU sorting.
- `src/GaussianSplat.StereoKit`: rendering adapter.
- `samples/Viewer`, `samples/Viewer.Android`: desktop and Quest viewers.
- `tests`, `tools`: smoke tests, benchmarks and build tools.

Prefer official StereoKit rendering support when available. Keep the backend replaceable; evaluate benefit, feasibility, complexity and maintenance cost before adding features.

Specification: [KHR_gaussian_splatting](https://github.com/KhronosGroup/glTF/tree/main/extensions/2.0/Khronos/KHR_gaussian_splatting). Dependency: [StereoKit](https://github.com/StereoKit/StereoKit). Train camera data attribution: [third-party notices](docs/THIRD-PARTY-NOTICES.md).

## 日本語の概要

StereoKit上で3DGSを表示・再生する実験用.NETライブラリ．LinuxとQuest 2で基本描画を確認した．Quest版は独立した操作パネル，手によるモデル操作，Object・Sceneモードを備える．大規模風景の品質と性能は今後の課題．MotionAI-DotNetとは統合しない．

License: MIT. Third-party dependencies retain their respective licenses.
EOF
  cat > QUEST.md <<'EOF'
# GaussianSplat Viewer / Quest (v0.1.0 experimental)

Android ARM64 / OpenXR，StereoKit 0.3.11．MotionAI-DotNetやVoiceEngine-DotNetへの依存はない．

## ビルド・インストール

.NET 10 Android workload，Android SDK，JDK，adb，NuGetへのアクセスが必要．既定のSDK/JDKは `~/Android/Sdk` と `~/Android/jdk`．必要に応じて ANDROID_HOME / JAVA_HOME / DOTNET を設定する．

```sh
make quest-apk
make quest-install
make quest-start
```

開発署名APK：`dist/GaussianSplat-Viewer-v0.1.0-arm64.apk`．アプリID：`jp.takago.gaussiansplat.viewer`．更新には同一署名が必要．モデルを残すため通常はアンインストールしない．ビルドログは `test-logs/`．

## モデルの転送

```sh
make quest-push MODEL=/path/to/plush.splat
```

初回起動後，`/sdcard/Android/data/jp.takago.gaussiansplat.viewer/files/models/` に転送する．ModelsのRefresh model listを押して選択．PLY，SPLAT，自己完結GLBの対応範囲に限る．外部モデルは同梱しない．

## 操作

メインパネルからModels，Move，Rotation，Qualityの各パネルを個別に表示する．Recenter panelsでパネルを再配置．Panels in frontとModel visibleでパネルの視認性を調整できる．

- Models：モデル選択，25,000/50,000/100,000/300,000の読み込み上限，Uniform/Opacity選択，Reload．
- Objectモード：片手のピンチで移動・回転，両手で拡大縮小と回転．Bring model within reachは近づける際に縮小する．Distanceはリアルタイム反映．直接操作を無効にして従来のハンドルに戻せる．
- Sceneモード：スケールと位置を調整し，6方向への移動，Overview/Walk inを利用．train.splatには実験的な10参照視点がある．一般的なcameras.jsonの読み込みは未対応．
- Rotation：Pitch/Yaw/Roll，リセット，対応GLBのアニメーション制御．
- Quality：描画半径，alpha cutoff，pixel variance，max sigma，minimum opacity，splat scale．

## 動作確認と制限

初期上限50,000，MSAA 1x要求，renderScaling=1．Quest 2でトーラス・ぬいぐるみの描画を確認し，ぬいぐるみ50,000点で約71 FPSを観測．再起動時の二重表示はXR終了後に自プロセスを破棄する方式で解消した．trainは参照視点で認識可能になったが画質は不十分．最終版のパネル優先設定や全機能の回帰試験は未確認．

近距離や風景で負荷が大きくなる可能性がある．両眼共通の近似ソート，間引き，SH0，メモリ使用量に制限がある．Panel priorityはビューワ用であり，一般の混合3Dシーンで正しい遮蔽を保証しない．

```sh
make quest-log
make quest-stop
```

ログにはFPS，ソート時間，モデル数，XRプロセスのライフサイクル等が記録される．[第三者データの出典](docs/THIRD-PARTY-NOTICES.md)．
EOF
  cat > RELEASE_NOTES.md <<'EOF'
# v0.1.0 — experimental pre-release

First numbered release of GaussianSplat-DotNet after the initial GSplat-DotNet preview and repository rename.

- Independent .NET core, StereoKit renderer, Linux viewer, Android ARM64/OpenXR Quest viewer.
- PLY/SPLAT and limited Gaussian glTF/GLB support, node TRS animation, CPU radix sorting and quality controls.
- Quest lifecycle/relaunch fix, direct one-/two-hand manipulation, reach scaling and live distance adjustment.
- Object/Scene modes, separate control panels, train reference views, opacity-weighted sampling and optional panel-priority rendering/model visibility.

Earlier hardware observations: Linux desktop synthetic and scanned models; Quest 2 torus and plush, approximately 71 FPS at 50,000 splats; relaunch duplicate image resolved. Train can be recognized but its visual quality remains inadequate. Final panel-priority behavior and full release regression have not been confirmed on device. Builds and static tests are required before publication; they do not replace headset tests.

Experimental limitations: higher SH, true view-dependent LOD/culling, generic camera import, large-scene quality, GPU sorting, compressed formats and MR passthrough. No external scans are redistributed. The source archives are available; an ARM64 development-signed APK may be attached separately if explicitly selected.

See README.md, QUEST.md, TESTING.md and docs/THIRD-PARTY-NOTICES.md.
EOF
  cat > docs/THIRD-PARTY-NOTICES.md <<'EOF'
# Third-party notices

The train reference camera data in `samples/Viewer.Android/QuestViewer.cs` is adapted from [antimatter15/splat, main.js](https://github.com/antimatter15/splat/blob/main/main.js). The upstream MIT license is reproduced below. External Gaussian scene files are not redistributed.

## antimatter15/splat

MIT License

Copyright (c) 2023 Kevin Kwok

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
EOF
  # The old initial-preview publisher is no longer suitable for this repo.
  script=$(realpath "$0")
  if [[ $script != "$root/publish.sh" ]]; then cp -- "$script" publish.sh; fi
  chmod +x publish.sh
  audit work
  python3 samples/GLB/validate.py
  python3 samples/ViewCheck/validate.py
  ./test.sh prepare
  # Avoid accepting a stale APK after build failure.
  rm -f "$apk"
  make quest-apk
  [[ -s $apk ]] || fail 'Expected newly built APK missing.'
  # Stage only tracked paths and known new release source/docs.
  git add -u -- .
  for p in docs/QUEST-RELAUNCH.md docs/THIRD-PARTY-NOTICES.md samples/Viewer.Android/{AndroidXrProcess,GrabMath,ModelGrab}.cs; do [[ ! -f $p ]] || git add -- "$p"; done
  audit staged
  git diff --cached --check
  git diff --cached --stat
  if ! git diff --cached --quiet; then git commit -m 'Release v0.1.0: Quest viewer and experimental scene navigation'; fi
  [[ -z $(git status --porcelain) ]] || fail 'Working tree is not clean after commit.'
  head=$(git rev-parse HEAD)
  check_tag "$head"
  printf '%s\n%s\n' "$head" "$(sha256sum "$apk" | awk '{print $1}')" > "$state"
  printf '\nPrepared locally; nothing pushed.\nCommit: %s\nAPK: %s\nReview: git show --stat HEAD; README.md; QUEST.md; RELEASE_NOTES.md\nPublish: bash publish.sh publish [--with-apk]\n' "$head" "$apk"
else
  [[ -f $state ]] || fail 'Run prepare successfully first.'
  mapfile -t prepared < "$state"
  [[ ${#prepared[@]} == 2 && ${prepared[0]} == "$(git rev-parse HEAD)" ]] || fail 'HEAD differs from prepared commit; prepare again.'
  [[ -z $(git status --porcelain) ]] || fail 'Working tree not clean; review changes.'
  audit staged
  head=${prepared[0]}
  [[ -s $apk && $(sha256sum "$apk" | awk '{print $1}') == "${prepared[1]}" ]] || fail 'Prepared APK is missing or has changed; prepare again.'
  check_tag "$head"
  if git show-ref --verify --quiet "refs/tags/$tag"; then :; else
    # If retrying after a remote tag was created, retrieve the exact tag object.
    if [[ -n $(git ls-remote origin "refs/tags/$tag") ]]; then git fetch origin "refs/tags/$tag:refs/tags/$tag"; else git tag -a "$tag" -m 'GaussianSplat-DotNet v0.1.0 (experimental pre-release)' "$head"; fi
  fi
  check_tag "$head"
  git push --atomic origin HEAD:refs/heads/main "refs/tags/$tag:refs/tags/$tag"
  if gh release view "$tag" --repo "$repo" >/dev/null 2>&1; then
    echo 'Release already exists. No release assets or notes overwritten.'
  else
    assets=(); if [[ ${2:-} == --with-apk ]]; then assets+=("$apk"); fi
    gh release create "$tag" "${assets[@]}" --repo "$repo" --verify-tag --prerelease --title 'v0.1.0 (experimental pre-release)' --notes-file RELEASE_NOTES.md
  fi
  echo "https://github.com/$repo/releases/tag/$tag"
fi
