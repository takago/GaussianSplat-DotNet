#!/usr/bin/env bash
set -euo pipefail
root=$(cd "$(dirname "$0")" && pwd)
DOTNET=${DOTNET:-dotnet}
if ! command -v "$DOTNET" >/dev/null; then DOTNET="$HOME/.dotnet/dotnet"; fi
out="$root/samples/StereoKit.Viewer/bin/Release/net10.0"
if [[ ! -f "$out/Viewer.dll" || ( ! -f "$out/Assets/gaussian.hlsl.sks" && ! -f "$out/Assets/gaussian.sks" ) ]]; then "$root/tools/build.sh"; fi
exec "$DOTNET" "$out/Viewer.dll" "$@"
