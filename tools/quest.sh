#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
root=$PWD
DOTNET=${DOTNET:-dotnet}
if ! command -v "$DOTNET" >/dev/null; then DOTNET="$HOME/.dotnet/dotnet"; fi
ANDROID_HOME=${ANDROID_HOME:-${ANDROID_SDK_ROOT:-$HOME/Android/Sdk}}
JAVA_HOME=${JAVA_HOME:-$HOME/Android/jdk}
ADB=${ADB:-$ANDROID_HOME/platform-tools/adb}
if [[ ! -x "$ADB" ]]; then ADB=adb; fi
pkg=jp.takago.gaussiansplat.viewer
remote=/sdcard/Android/data/$pkg/files/models
apk="$root/dist/GaussianSplat-Viewer-v0.3.0-preview1-arm64.apk"
project=samples/StereoKit.Viewer.Android/StereoKit.Viewer.Android.csproj
case "${1:-}" in
 build)
   # Invalidate a previous generated APK before starting a new build.
   rm -f -- "$apk"
   [[ -d "$ANDROID_HOME" && -d "$JAVA_HOME" ]] || { echo 'Set ANDROID_HOME and JAVA_HOME to existing SDK/JDK directories.' >&2; exit 1; }
   mkdir -p test-logs dist
   log="test-logs/$(date +%Y%m%d-%H%M%S)-quest-build.log"
   (
     "$DOTNET" --version
     "$DOTNET" workload list
     DOTNET="$DOTNET" ./tools/build.sh
     shader="$root/samples/StereoKit.Viewer/bin/Release/net10.0/Assets/gaussian.hlsl.sks"
     if [[ ! -s "$shader" ]]; then shader="$root/samples/StereoKit.Viewer/bin/Release/net10.0/Assets/gaussian.sks"; fi
     [[ -s "$shader" ]] || { echo 'Compiled shader missing' >&2; exit 1; }
     "$DOTNET" publish "$project" -c Release -p:AndroidSdkDirectory="$ANDROID_HOME" -p:JavaSdkDirectory="$JAVA_HOME" -p:GaussianSplatShaderPath="$shader"
     out="samples/StereoKit.Viewer.Android/bin/Release/net10.0-android/android-arm64/publish/$pkg-Signed.apk"
     [[ -s "$out" ]] || { echo "Signed APK not found: $out" >&2; exit 1; }
     python3 tools/check-quest-apk.py "$out" "$shader"
     cp "$out" "$apk"
     echo "APK: $apk"
   ) 2>&1 | tee "$log"
   ;;
 install)
   [[ -s "$apk" ]] || { echo 'Run make quest-apk first.' >&2; exit 1; }
   "$ADB" install -r "$apk"
   ;;
 start)
   # Cold launch with no extras, exactly the same mode as the Quest icon.
   "$ADB" shell am force-stop "$pkg"
   "$ADB" shell am start -W -n "$pkg/.MainActivity"
   ;;
 legacy-start)
   "$ADB" shell am force-stop "$pkg"
   "$ADB" shell am start -W -n "$pkg/.MainActivity" --ez legacy_viewer true
   ;;
 preview-start)
   count=${2:-50000}; radius=${3:-2}; panel=${4:-false}
   case "$count" in 25000|50000) ;; *) echo 'Preview count must be 25000 or 50000.' >&2; exit 2;; esac
   case "$radius" in 2|2.0|2.5|3|3.0) ;; *) echo 'Preview radius must be 2, 2.5 or 3.' >&2; exit 2;; esac
   case "$panel" in true|false) ;; *) exit 2;; esac
   # SingleTask Activity: always start a new XR process for new intent extras.
   "$ADB" shell am force-stop "$pkg"
   "$ADB" shell am start -W -n "$pkg/.MainActivity" --es model "$count-screen-area.splat" \
     --ei max_gaussians "$count" --ez train_preview true --ef preview_radius "$radius" --ez preview_panel "$panel"
   ;;
 perf-start)
   # Comparable launch profiles. No in-headset panel by default: avoid UI overhead.
   profile=${2:-baseline}; panel=${3:-false}
   case "$panel" in true|false) ;; *) exit 2;; esac
   count=50000; radius=2; scale=1; draw=true; freeze=false; tight=false; fast=false; update=false; period=0.2; cost=0; projectfast=false
   case "$profile" in
     baseline) ;;
     empty) draw=false ;;
     frozen) freeze=true ;;
     scale75) scale=0.75 ;;
     scale60) scale=0.60 ;;
     radius175) radius=1.75 ;;
     static) fast=true ;;
     tight) tight=true ;;
     combined) scale=0.75; tight=true; fast=true ;;
     live) update=true; scale=0.75; tight=true; fast=true; period=0.5 ;;
     combined60) scale=0.60; tight=true; fast=true ;;
     project75) scale=0.75; tight=true; fast=true; projectfast=true ;;
     cost75) scale=0.75; tight=true; fast=true; cost=1 ;;
     cost75strong) scale=0.75; tight=true; fast=true; cost=4 ;;
     live75) update=true; scale=0.75; tight=true; fast=true; period=0.5 ;;
     live75cost|recommended) update=true; scale=0.75; tight=true; fast=true; period=0.5; cost=1 ;;
     *) echo 'Profiles: baseline empty frozen scale75 scale60 radius175 static tight combined live combined60 project75 cost75 cost75strong live75 live75cost recommended' >&2; exit 2;;
   esac
   exec bash "$root/tools/quest.sh" live-start "$count" "$radius" "$panel" false true "$update" "$scale" "$draw" "$freeze" "$tight" "$fast" "$period" "$cost" "$projectfast"
   ;;
 live-start)
   count=${2:-50000}; radius=${3:-2}; panel=${4:-false}; grid=${5:-false}; stable=${6:-true}; update=${7:-true}
   scale=${8:-1}; draw=${9:-true}; freeze=${10:-false}; tight=${11:-false}; fast=${12:-false}; period=${13:-0.2}; cost=${14:-0}; projectfast=${15:-false}
   case "$count" in 25000|50000) ;; *) exit 2;; esac
   case "$radius" in 1|1.0|1.25|1.5|1.50|1.75|2|2.0|2.25|2.5|2.50|2.75|3|3.0) ;; *) echo "Live radius must be 1..3 in quarter steps." >&2; exit 2;; esac
   case "$scale" in 0.5|0.50|0.6|0.60|0.65|0.7|0.70|0.75|0.8|0.80|0.85|0.9|0.90|1|1.0|1.00) ;; *) echo "Invalid render scale (.5..1)." >&2; exit 2;; esac
   case "$period" in 0.2|0.20|0.5|0.50|1|1.0|2|2.0|3|3.0) ;; *) echo "Invalid selection interval." >&2; exit 2;; esac
   case "$cost" in 0|1|4) ;; *) echo "Invalid cost penalty (0,1,4)." >&2; exit 2;; esac
   for flag in "$panel" "$grid" "$stable" "$update" "$draw" "$freeze" "$tight" "$fast" "$projectfast"; do case "$flag" in true|false) ;; *) exit 2;; esac; done
   "$ADB" shell am force-stop "$pkg"
   "$ADB" shell am start -W -n "$pkg/.MainActivity" --es model train.splat --ei max_gaussians "$count" \
     --ez live_preview true --ef preview_radius "$radius" --ez preview_panel "$panel" --ez live_grid "$grid" --ez live_stable "$stable" --ez live_update "$update" \
     --ef live_scale "$scale" --ez live_draw "$draw" --ez live_freeze_sort "$freeze" --ez live_tight "$tight" --ez live_fast "$fast" --ef live_period "$period" --ef live_cost "$cost" --ez live_project_fast "$projectfast"
   ;;
 scene-start)
   mode=${2:-Weight2}; count=${3:-50000}; radius=${4:-2}; scale=${5:-0.75}
   [[ $# -le 5 ]] || exit 2
   case "$mode" in ScreenArea|Weight2|Weight4|Weight8|CenterFirst50|CenterFirst75|CenterFirst90|RoundedRect|ProgressiveRoundedRect|AdaptiveRoundedRect) ;; *) echo 'Invalid Scene mode' >&2; exit 2;; esac
   [[ "$count" =~ ^[0-9]{1,6}$ && $((10#$count)) -ge 1000 && $((10#$count)) -le 300000 ]] || exit 2
   case "$radius" in 1|1.0|1.25|1.5|1.75|2|2.0|2.25|2.5|2.75|3|3.0) ;; *) exit 2;; esac
   case "$scale" in 0.5|0.50|0.6|0.60|0.65|0.7|0.70|0.75|0.8|0.80|0.85|0.9|0.90|0.95|1|1.0|1.00) ;; *) exit 2;; esac
   "$ADB" shell am force-stop "$pkg"
   "$ADB" shell am start -W -n "$pkg/.MainActivity" --ez dynamic_viewer true --ez selection_candidate true --es scene_selection "$mode" --ei max_gaussians "$((10#$count))" --ef preview_radius "$radius" --ef live_scale "$scale"
   ;;
 candidate-start|baseline-start)
   # Session-only A/B override; keep launcher defaults and stored presets.
   flag=false; [[ "$1" != candidate-start ]] || flag=true
   "$ADB" shell am force-stop "$pkg"
   "$ADB" shell am start -W -n "$pkg/.MainActivity" --ez dynamic_viewer true --ez selection_candidate "$flag"
   ;;
 dynamic-start)
   model=${2:-}; count=${3:-}; radius=${4:-}; scale=${5:-}
   [[ $# -le 5 ]] || { echo "Camera mode removed; Screen Area is automatic." >&2; exit 2; }
   # Model names passed via adb shell are deliberately restricted; arbitrary names
   # can be selected in the in-headset model list instead.
   if [[ -n "$model" ]]; then
     [[ "$model" =~ ^[A-Za-z0-9_][A-Za-z0-9_.-]*\.(splat|ply|spz|glb|SPLAT|PLY|SPZ|GLB)$ ]] || { echo 'Use a simple SPLAT/PLY/SPZ/GLB basename, or omit MODEL to select inside the viewer.' >&2; exit 2; }
   fi
   [[ -z "$count" || ( "$count" =~ ^[0-9]{1,6}$ && $((10#$count)) -ge 1000 && $((10#$count)) -le 300000 ) ]] || { echo 'Budget must be 1000..300000.' >&2; exit 2; }
   case "$radius" in ''|1|1.0|1.25|1.5|1.75|2|2.0|2.25|2.5|2.75|3|3.0) ;; *) exit 2;; esac
   case "$scale" in ''|0.5|0.50|0.6|0.60|0.65|0.7|0.70|0.75|0.8|0.80|0.85|0.9|0.90|0.95|1|1.0|1.00) ;; *) exit 2;; esac
   extra=(--ez dynamic_viewer true)
   [[ -z "$model" ]] || extra+=(--es model "$model")
   [[ -z "$count" ]] || extra+=(--ei max_gaussians "$((10#$count))")
   [[ -z "$radius" ]] || extra+=(--ef preview_radius "$radius")
   [[ -z "$scale" ]] || extra+=(--ef live_scale "$scale")
   "$ADB" shell am force-stop "$pkg"
   "$ADB" shell am start -W -n "$pkg/.MainActivity" "${extra[@]}"
   ;;
 push|push-scene|push-object)
   model=${2:-${MODEL:-}}
   [[ -f "$model" ]] || { echo 'Use make quest-push MODEL=/path/to/model.splat' >&2; exit 1; }
   name=${model##*/}
   case "${name,,}" in *.splat|*.ply|*.spz|*.glb|*.cameras.json|cameras.json|*.transforms.json|*.transforms_train.json|transforms.json|transforms_train.json|cameras.txt|images.txt) ;; *) echo 'Use .splat, .ply, .spz, self-contained .glb or a supported camera sidecar (JSON / COLMAP text)' >&2; exit 1;; esac
   target=$remote
   case "$1" in push-scene) target="$remote/scenes";; push-object) target="$remote/objects";; esac
   "$ADB" shell mkdir -p "$target"
   "$ADB" push "$model" "$target/"
   echo 'Select Refresh model list inside the viewer.'
   ;;
 object-experiment)
   mode=${2:-}; guard=${3:-false}
   case "$mode" in Uniform|Importance|ImportanceArea|SurfaceArea|FixedScreenArea|Dynamic|Full|SpatialSurfaceArea|LocalCoverage|LocalCoverageFine|LocalCoverageUltraFine|LocalCoverageFineScale125|LocalCoverageFineScale150|LocalCoverageFineScale200|LocalCoverageFineAdaptive|LocalCoverageFineTangential) ;; *) echo 'Mode: Uniform|Importance|ImportanceArea|SurfaceArea|FixedScreenArea|Dynamic|Full|SpatialSurfaceArea|LocalCoverage|LocalCoverageFine|LocalCoverageUltraFine|LocalCoverageFineScale125|LocalCoverageFineScale150|LocalCoverageFineScale200|LocalCoverageFineAdaptive|LocalCoverageFineTangential' >&2; exit 2;; esac
   case "$guard" in true|false) ;; *) echo 'MatchDynamicGuard: true|false' >&2; exit 2;; esac
   [[ $# -le 3 ]] || exit 2
   tmp=$(mktemp); trap 'rm -f "$tmp"' EXIT
   printf '{"Mode":"%s","MatchDynamicGuard":%s}\n' "$mode" "$guard" > "$tmp"
   "$ADB" shell mkdir -p "$remote"
   "$ADB" push "$tmp" "$remote/object-experiment.json"
   echo 'Applies to the next Object load (remove/re-add existing objects).'
   ;;
 object-experiment-clear)
   "$ADB" shell rm -f "$remote/object-experiment.json"
   echo 'Default policy restored for the next Object load.'
   ;;
 servers)
   [[ -f "${2:-}" ]] || { echo 'Specify servers.json' >&2; exit 2; }
   "$ADB" shell mkdir -p "$remote"
   "$ADB" push "$2" "$remote/servers.json"
   echo 'Choose Server models > Import servers.json in Viewer. Remove the external file after import if it contains a key.'
   ;;
 log) "$ADB" logcat -s GaussianSplat-XR GaussianSplatViewer StereoKit SK AndroidRuntime DEBUG ;;
 stop) "$ADB" shell am force-stop "$pkg" ;;
 *) echo 'quest.sh build|install|start|candidate-start|baseline-start|scene-start MODE [COUNT RADIUS SCALE]  # MODE includes RoundedRect|legacy-start|preview-start COUNT RADIUS PANEL|perf-start PROFILE [PANEL]|live-start COUNT RADIUS PANEL GRID STABLE UPDATE [SCALE DRAW FREEZE_SORT TIGHT FAST PERIOD COST PROJECT_FAST]|dynamic-start [MODEL COUNT RADIUS SCALE]|push MODEL|push-scene MODEL|push-object MODEL|object-experiment MODE [true|false]|object-experiment-clear|log|stop'; exit 2;;
esac
