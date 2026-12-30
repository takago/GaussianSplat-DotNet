#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
DOTNET=${DOTNET:-dotnet}
if ! command -v "$DOTNET" >/dev/null; then DOTNET="$HOME/.dotnet/dotnet"; fi
"$DOTNET" --version
"$DOTNET" run -c Release --project tests/CoreSmoke/CoreSmoke.csproj
"$DOTNET" build -c Release samples/StereoKit.Viewer/StereoKit.Viewer.csproj
out=samples/StereoKit.Viewer/bin/Release/net10.0
for name in magic-circle.glb magic-circle-namuamidabutsu.glb; do
  cmp -- "samples/GLB/$name" "$out/BundledSamples/$name"
done
mkdir -p "$out/Assets"
if ! [[ -f "$out/Assets/gaussian.hlsl.sks" || -f "$out/Assets/gaussian.sks" ]]; then
  shader=$(find samples/StereoKit.Viewer -type f \( -name gaussian.hlsl.sks -o -name gaussian.sks \) -print -quit)
  if [[ -n "$shader" ]]; then
    cp "$shader" "$out/Assets/$(basename "$shader")"
  else
    echo 'ERROR: StereoKit MSBuild did not generate gaussian shader. See README, shader troubleshooting.' >&2
    exit 1
  fi
fi
printf '\nBuild OK. Run: ./run.sh [model.ply] [--spin]\n'
