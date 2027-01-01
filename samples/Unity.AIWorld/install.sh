#!/usr/bin/env bash
# Add AI World only to an existing v0.2.13 Unity installation. Close Unity first.
set -euo pipefail
root=$(cd "$(dirname "$0")/../.." && pwd -P)
[[ $# == 1 ]] || { echo 'Usage: install.sh /path/to/UnityProject' >&2; exit 2; }
project=$(cd "$1" && pwd -P)
[[ -d "$project/Assets" && -f "$project/Packages/manifest.json" ]] || exit 2
out="$project/Assets/GaussianAIWorldDev2"
[[ ! -e "$out" && ! -e "$out.meta" ]] || { echo 'AI World folder already exists; back up/remove it explicitly before reinstall.' >&2; exit 2; }
[[ -s "$project/Assets/StreamingAssets/GaussianSplatDotNet/robot-animated.glb" && -s "$project/Assets/StreamingAssets/GaussianSplatDotNet/magic-circle.glb" ]] || { echo 'Import v0.2.13 Examples and model assets first.' >&2; exit 2; }
cd "$root"
dotnet build -c Release samples/GaussianAIWorld.Hub.Unity/GaussianAIWorld.Hub.Unity.csproj
stage=$(mktemp -d "$project/.aiworld.XXXXXX")
trap 'rm -rf -- "$stage"' EXIT
mkdir -p "$stage/Plugins"
cp samples/GaussianAIWorld.Shared/bin/Release/netstandard2.1/GaussianAIWorld.Shared.dll "$stage/Plugins/"
cp samples/GaussianAIWorld.Hub.Unity/bin/Release/netstandard2.1/GaussianAIWorld.Hub.Unity.dll "$stage/Plugins/"
cp samples/Unity.AIWorld/Runtime/GaussianAIWorldExample.cs "$stage/"
mv "$stage" "$out"
echo "Installed $out. Add GaussianAIWorldExample to an empty GameObject."
