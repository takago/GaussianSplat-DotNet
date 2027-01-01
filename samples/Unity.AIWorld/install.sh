#!/usr/bin/env bash
# Add/update AI World in an existing v0.2.13 Unity installation. Close Unity first.
set -euo pipefail
root=$(cd "$(dirname "$0")/../.." && pwd -P)
update=false
if [[ ${1:-} == --update ]]; then update=true; shift; fi
[[ $# == 1 ]] || { echo 'Usage: install.sh [--update] /path/to/UnityProject' >&2; exit 2; }
project=$(cd "$1" && pwd -P)
[[ -d "$project/Assets" && -f "$project/Packages/manifest.json" && -f "$project/ProjectSettings/ProjectVersion.txt" ]] || { echo 'Not a Unity project.' >&2; exit 2; }
# Preflight before building; repeat before writing. No changes to manifest or base renderer.
python3 "$root/samples/Unity.AIWorld/install-assets.py" "$project" "$update"
DOTNET=${DOTNET:-dotnet}
if ! command -v "$DOTNET" >/dev/null; then DOTNET="$HOME/.dotnet/dotnet"; fi
cd "$root"
"$DOTNET" build -c Release samples/GaussianAIWorld.Hub.Unity/GaussianAIWorld.Hub.Unity.csproj
stage=$(mktemp -d "$project/.aiworld.XXXXXX")
trap 'rm -rf -- "$stage"' EXIT
mkdir -p "$stage/code/Plugins"
cp samples/GaussianAIWorld.Shared/bin/Release/netstandard2.1/GaussianAIWorld.Shared.dll "$stage/code/Plugins/"
cp samples/GaussianAIWorld.Hub.Unity/bin/Release/netstandard2.1/GaussianAIWorld.Hub.Unity.dll "$stage/code/Plugins/"
cp samples/Unity.AIWorld/Runtime/{GaussianAIWorldExample,GaussianWorldController,GaussianWorldPanel,GaussianWorldApiSmoke}.cs "$stage/code/"
cp samples/GLB/summoning-circle-flat.glb "$stage/"
python3 "$root/samples/Unity.AIWorld/install-assets.py" "$project" "$update" "$stage"
