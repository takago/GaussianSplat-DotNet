#!/usr/bin/env bash
# Run the pinned official Python binding from an already activated environment.
set -euo pipefail
cd "$(dirname "$0")/.."
DOTNET=${DOTNET:-dotnet}
if ! command -v "$DOTNET" >/dev/null; then DOTNET="$HOME/.dotnet/dotnet"; fi
[[ $# -le 1 ]] || { echo 'Usage: tools/spz-reference.sh [matching-RDF-input.ply|.splat]' >&2; exit 2; }
# Avoid using a relative input path after changing to an output directory.
python=${PYTHON:-python3}
"$python" -c 'import spz,numpy; print("Official spz module:", spz.__file__)'
out=test-logs/spz-reference
mkdir -p "$out"
"$python" tools/spz-fixtures.py generate "$out"
"$DOTNET" build -c Release tests/SpzSmoke/SpzSmoke.csproj
dll=tests/SpzSmoke/bin/Release/net10.0/SpzSmoke.dll
for degree in 0 1 2 3 4; do
  "$python" tools/spz-fixtures.py official "$out/sh$degree.spz" "$out/official-sh$degree.bin"
  "$DOTNET" "$dll" --compare "$out/sh$degree.spz" "$out/official-sh$degree.bin"
done
if [[ $# == 1 ]]; then
  [[ -f "$1" ]] || { echo "Missing model: $1" >&2; exit 1; }
  case "${1,,}" in
    *.ply) kind=--from-ply;;
    *.splat) kind=--from-splat;;
    *) echo 'Use RDF PLY or SPLAT' >&2; exit 2;;
  esac
  "$python" tools/spz-fixtures.py official "$out/converted.spz" "$out/converted-expected.bin" "$kind" "$1"
  "$DOTNET" "$dll" --compare "$out/converted.spz" "$out/converted-expected.bin"
fi
echo 'PASS official SPZ oracle comparisons'
