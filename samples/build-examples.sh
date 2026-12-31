#!/usr/bin/env bash
# Build the developer samples; run a GPU-free smoke test.
set -euo pipefail
cd "$(dirname "$0")/.."
DOTNET=${DOTNET:-dotnet}
if ! command -v "$DOTNET" >/dev/null; then DOTNET="$HOME/.dotnet/dotnet"; fi
"$DOTNET" --version
for name in Core.Basic StereoKit.Object StereoKit.Scene StereoKit.Animation StereoKit.Hub StereoKit.TextTo3D StereoKit.ImageTo3D StereoKit.Simple StereoKit.Summoning; do
    "$DOTNET" build -c Release "samples/$name/$name.csproj"
done
"$DOTNET" run --no-build -c Release --project samples/Core.Basic -- --demo
printf '\nSample build and CPU demo completed. Rendering, Hub and Quest require separate tests.\n'
