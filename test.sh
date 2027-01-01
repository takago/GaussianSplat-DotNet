#!/usr/bin/env bash
set -euo pipefail
root=$(cd -- "$(dirname -- "$0")" && pwd)
cd "$root"
case ${1:-help} in
  help|-h|--help) cat <<'EOF'
GaussianSplat-DotNet v0.3.0-preview1 test pack (Linux)
  ./test.sh prepare          environment + GLB validation + build + inspect
  ./test.sh static           static GLB, rotating for visual inspection
  ./test.sh animated         GLB TRS animation
  ./test.sh robot            articulated GLB animation
  ./test.sh robot-static     initial pose only
  ./test.sh bench            CPU sorting benchmark
  ./test.sh stress 50000     synthetic SPLAT GPU load test (50000 / 100000 / 300000)
  ./test.sh stress 100000 --sync-sort  comparison to asynchronous sorting
  ./test.sh sweep 50000      automatic fixed-view + orbit benchmark, CSV
  ./test.sh sweep 50000 --width 640 --height 400
  ./test.sh matrix           automatic 50k quality comparison (8 sweeps; no-draw excluded)
  ./test.sh matrix --full    include 100k, 300k, 1M and 1080p
  ./test.sh sweep 50000 --radius 2.5 --alpha-cutoff 0.0078125 --tight-bounds
  ./test.sh sweep 50000 --no-draw
  ./test.sh sweep-model /path/to/model.glb [viewer options]
  ./test.sh model /path/to/model.ply [viewer options]
  ./test.sh robot --xr       OpenXR (Linux runtime required, not Quest APK)
All output is saved in test-logs/. Close each viewer normally before starting another.
EOF
  exit 0;;
esac
mode=$1; shift
mkdir -p test-logs
log=$(mktemp "test-logs/$(date +%Y%m%d-%H%M%S)-${mode//[^a-zA-Z0-9_-]/_}-XXXXXX.log")
# A foreground pipeline preserves the test command exit status and waits for tee.
run_test() {
  set -euo pipefail
  echo "=== GaussianSplat v0.3.0-preview1 / $mode / $(date -Is) ==="
  DOTNET=${DOTNET:-dotnet}
  if ! command -v "$DOTNET" >/dev/null 2>&1; then DOTNET="$HOME/.dotnet/dotnet"; fi
  if [[ "$mode" == prepare ]]; then
    echo '=== Environment ==='
    uname -sm
    printf 'Session: %s\n' "${XDG_SESSION_TYPE:-unknown}"
    if command -v lscpu >/dev/null; then lscpu | grep -E '^(Architecture|CPU\(s\)|Model name):' || true; fi
    if command -v nvidia-smi >/dev/null; then nvidia-smi --query-gpu=name,driver_version,memory.total --format=csv || true; fi
    echo '=== Independent GLB fixture validation ==='
    python3 samples/GLB/validate.py
  fi
  if ! command -v "$DOTNET" >/dev/null 2>&1; then echo 'ERROR: .NET 10 SDK not found. Set DOTNET=/path/to/dotnet.' >&2; return 1; fi
  export DOTNET
  if [[ "$mode" == prepare ]]; then
    "$DOTNET" --version
    "$DOTNET" --list-sdks
    "$DOTNET" --list-sdks | grep -q '^10\.' || { echo 'ERROR: .NET 10 SDK required.' >&2; return 1; }
    echo '=== Build (includes CoreSmoke) ==='
    make build
    echo '=== Loader inspection (no GPU initialization) ==='
    for model in torus-static torus-animated robot-animated; do ./run.sh "samples/GLB/$model.glb" --inspect; done
    echo 'PASS: preparation completed. GPU rendering has NOT been tested.'
    return
  fi
  case "$mode" in
    static) ./run.sh samples/GLB/torus-static.glb --spin "$@";;
    animated) ./run.sh samples/GLB/torus-animated.glb "$@";;
    robot) ./run.sh samples/GLB/robot-animated.glb "$@";;
    robot-static) ./run.sh samples/GLB/robot-animated.glb --static "$@";;
    bench) make bench;;
    matrix) python3 tools/quality-matrix.py "$@";;
    stress|sweep) n=${1:-50000}; [[ $# -eq 0 ]] || shift; case "$n" in 50000|100000|300000|1000000) ;; *) echo 'Use 50000, 100000, 300000 or 1000000.' >&2; return 2;; esac
      model="test-logs/torus-$n.splat"; python3 tools/make-stress.py "$n" "$model"; if [[ "$mode" == sweep ]]; then ./run.sh "$model" --max "$n" --sweep "${log%.log}.csv" "$@"; else ./run.sh "$model" --max "$n" --spin "$@"; fi;;
    sweep-model) [[ $# -ge 1 ]] || { echo "Specify model path." >&2; return 2; }; ./run.sh "$@" --sweep "${log%.log}.csv";;
    model) [[ $# -ge 1 ]] || { echo 'Specify model path.' >&2; return 2; }; ./run.sh "$@";;
    *) echo "Unknown test: $mode" >&2; return 2;;
  esac
}
# Avoid disabling errexit inside run_test: capture status in the outer shell only.
set +e
( run_test "$@" ) 2>&1 | tee "$log"
statuses=("${PIPESTATUS[@]}")
set -e
rc=${statuses[0]}; if (( statuses[1] != 0 )); then rc=${statuses[1]}; fi
printf 'Exit status: %s\n' "$rc" | tee -a "$log"
printf 'Log: %s/%s\n' "$root" "$log"
exit "$rc"
