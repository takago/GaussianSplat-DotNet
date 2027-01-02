#!/usr/bin/env bash
# Install a local source sample into an existing Unity 6 URP project. No project settings overwritten.
set -euo pipefail
root=$(cd "$(dirname "$0")/../.." && pwd -P)
update=false
if [[ ${1:-} == --update ]]; then update=true; shift; fi
[[ $# == 1 ]] || { echo "Usage: $0 [--update] /path/to/UnityProject" >&2; exit 2; }
project=$(cd "$1" && pwd -P)
[[ -d "$project/Assets" && -f "$project/Packages/manifest.json" && -f "$project/ProjectSettings/ProjectVersion.txt" ]] || { echo 'Not a Unity project.' >&2; exit 2; }
asset="$project/Assets/GaussianSplatDotNet"
stream="$project/Assets/StreamingAssets/GaussianSplatDotNet"
if $update; then
    [[ -d "$asset" && -d "$stream" && -f "$asset/Runtime/GaussianSplatPlayer.cs" ]] || { echo 'Existing GaussianSplatDotNet install not found; omit --update for a fresh install.' >&2; exit 2; }
    [[ ! -L "$asset" && ! -L "$stream" ]] || { echo 'Refusing symlinked install folders.' >&2; exit 2; }
else
    [[ ! -e "$asset" && ! -e "$stream" && ! -e "$asset.meta" && ! -e "$stream.meta" ]] || { echo 'Sample already exists. Close Unity and use --update to preserve existing .meta GUIDs.' >&2; exit 2; }
fi
python3 - "$project/Packages/manifest.json" <<'PY'
import json,sys
from pathlib import Path
p=Path(sys.argv[1]); deps=json.loads(p.read_text())['dependencies']
if 'jp.takago.gaussiansplat' in deps or (p.parent/'jp.takago.gaussiansplat').exists():
    raise SystemExit('UPM package already installed. Do not combine UPM and Assets/GaussianSplatDotNet installations.')
if 'com.unity.render-pipelines.universal' not in deps:
    raise SystemExit('Use a Universal 3D (URP) project or install URP first.')
if 'com.unity.nuget.newtonsoft-json' not in deps:
    raise SystemExit('Install com.unity.nuget.newtonsoft-json (3.2.2 recommended) using Unity Package Manager, then retry. Manifest unchanged.')
PY
DOTNET=${DOTNET:-dotnet}
if ! command -v "$DOTNET" >/dev/null; then DOTNET="$HOME/.dotnet/dotnet"; fi
cd "$root"
"$DOTNET" build -c Release src/GaussianSplat.Unity.Core/GaussianSplat.Unity.Core.csproj
# Copy only the required managed assemblies. Unity supplies Newtonsoft.Json and the BCL.
dll="$root/src/GaussianSplat.Unity.Core/bin/Release/netstandard2.1/GaussianSplat.Unity.Core.dll"
[[ -s "$dll" ]] || { echo 'Missing compatibility assembly.' >&2; exit 1; }
# Stage first, outside Assets. Do not overwrite user files.
stage=$(mktemp -d "$project/.gaussiansplat-install.XXXXXX")
trap 'rm -rf -- "$stage"' EXIT
mkdir -p "$stage/code/Plugins" "$stage/code/Runtime" "$stage/code/Shaders" "$stage/code/Editor" "$stage/models"
cp "$dll" "$stage/code/Plugins/"
for dep in ZstdSharp.dll System.Runtime.CompilerServices.Unsafe.dll; do
    source="$(dirname "$dll")/$dep"
    [[ -s "$source" ]] || { echo "Missing restored dependency: $dep" >&2; exit 1; }
    cp "$source" "$stage/code/Plugins/"
done
# Do not create a second copy of an assembly already imported by a different package.
# Test-only assemblies in PackageCache may be inactive; report them but leave the
# decision to the developer rather than editing another package or Unity's cache.
python3 - "$project" "$asset" <<'PYDEPS'
from pathlib import Path
import sys
project, managed = map(Path, sys.argv[1:])
for name in ('ZstdSharp.dll', 'System.Runtime.CompilerServices.Unsafe.dll'):
    for root in (project/'Assets', project/'Packages', project/'Library'/'PackageCache'):
        if not root.is_dir(): continue
        for path in root.rglob(name):
            if managed in path.parents: continue
            if root.name == 'PackageCache':
                print(f'NOTICE: inspect possible package assembly conflict (may be test-only): {path}', file=sys.stderr)
            else:
                raise SystemExit(f'Existing dependency outside managed assets: {path}. Resolve duplicate assembly ownership before installing.')
PYDEPS
cp src/GaussianSplat.Unity/Runtime/*.cs samples/Unity.Animation/Runtime/*.cs samples/Unity.Simple/Runtime/*.cs samples/Unity.Object/Runtime/*.cs samples/Unity.Hub/Runtime/*.cs samples/Unity.TextTo3D/Runtime/*.cs samples/Unity.ImageTo3D/Runtime/*.cs "$stage/code/Runtime/"
cp src/GaussianSplat.Unity/Shaders/*.shader "$stage/code/Shaders/"
cp src/GaussianSplat.Unity/Editor/*.cs samples/Unity.Animation/Editor/*.cs "$stage/code/Editor/"
cp LICENSE "$stage/code/LICENSE.txt"
cp docs/THIRD-PARTY-NOTICES.md "$stage/code/THIRD-PARTY-NOTICES.txt"
for model in robot-animated torus-animated torus-static magic-circle magic-circle-namuamidabutsu summoning-circle-flat; do
    cp "samples/GLB/$model.glb" "$stage/models/"
done
mkdir -p "$project/Assets/StreamingAssets"
if $update; then
    # Preserve all existing .meta files and unrelated files. Explicit --update replaces only
    # the known distributed source/DLL/shader files, and leaves existing GLBs untouched.
    # Back up outside Assets so Unity does not import duplicate scripts.
    backup=$(mktemp -d "$project/.gaussiansplat-backup.XXXXXX")
    cp -a -- "$asset" "$backup/code"
    cp -a -- "$stream" "$backup/models"
    for meta in "$asset.meta" "$stream.meta"; do
        if [[ -f "$meta" ]]; then cp -a -- "$meta" "$backup/$(basename "$(dirname "$meta")")-$(basename "$meta")"; fi
    done
    echo "Previous assets backed up: $backup"
    python3 - "$stage" "$asset" "$stream" <<'PYINSTALL'
from pathlib import Path
import shutil,sys
stage,assets,models=map(Path,sys.argv[1:])
# Preflight all managed destinations before writing. Preserve .meta files by never touching them.
work=[]
for srcroot,dstroot,replace in ((stage/'code',assets,True),(stage/'models',models,False)):
    for src in sorted(srcroot.rglob('*')):
        if not src.is_file(): continue
        rel=src.relative_to(srcroot); dst=dstroot/rel
        for part in (dst,*dst.parents):
            if part==dstroot.parent: break
            if part.is_symlink(): raise SystemExit(f'Refusing symlinked destination: {part}')
        if dst.exists() and not dst.is_file(): raise SystemExit(f'Not a file: {dst}')
        if not replace and dst.exists(): continue
        work.append((src,dst))
# The prior managed install included this dependency solely for Hub content
# signing. Its copy and .meta are in the backup; do not touch other packages.
obsolete=[assets/'Plugins/BouncyCastle.Cryptography.dll', assets/'Plugins/BouncyCastle.Cryptography.dll.meta']
for dst in obsolete:
    if dst.parent.is_symlink() or dst.is_symlink() or (dst.exists() and not dst.is_file()):
        raise SystemExit(f'Refusing unexpected obsolete dependency path: {dst}')
for src,dst in work:
    dst.parent.mkdir(parents=True,exist_ok=True)
    shutil.copy2(src,dst)
for dst in obsolete:
    if dst.exists(): dst.unlink()
print(f'Updated {len(work)} files; existing .meta GUIDs and model files preserved.')
PYINSTALL
else
    [[ ! -e "$asset" && ! -e "$stream" ]] || { echo 'Destination appeared during install.' >&2; exit 1; }
    mv -T -- "$stage/code" "$asset"
    if ! mv -T -- "$stage/models" "$stream"; then
        echo "Code installed but model copy failed: $asset. Remove the installed sample before retry." >&2; exit 1
    fi
fi
printf 'Installed:\n  %s\n  %s\nOpen Unity, choose GaussianSplat > Samples > Robot animation (Scene preview), then Play.\n' "$asset" "$stream"
