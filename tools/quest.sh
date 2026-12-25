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
apk="$root/dist/GaussianSplat-Viewer-v0.1.4-dev5-arm64.apk"
project=samples/Viewer.Android/Viewer.Android.csproj
case "${1:-}" in
 build)
   [[ -d "$ANDROID_HOME" && -d "$JAVA_HOME" ]] || { echo 'Set ANDROID_HOME and JAVA_HOME to existing SDK/JDK directories.' >&2; exit 1; }
   mkdir -p test-logs dist
   log="test-logs/$(date +%Y%m%d-%H%M%S)-quest-build.log"
   (
     "$DOTNET" --version
     "$DOTNET" workload list
     DOTNET="$DOTNET" ./tools/build.sh
     shader="$root/samples/Viewer/bin/Release/net10.0/Assets/gaussian.hlsl.sks"
     if [[ ! -s "$shader" ]]; then shader="$root/samples/Viewer/bin/Release/net10.0/Assets/gaussian.sks"; fi
     [[ -s "$shader" ]] || { echo 'Compiled shader missing' >&2; exit 1; }
     "$DOTNET" publish "$project" -c Release -p:AndroidSdkDirectory="$ANDROID_HOME" -p:JavaSdkDirectory="$JAVA_HOME" -p:GaussianSplatShaderPath="$shader"
     out="samples/Viewer.Android/bin/Release/net10.0-android/android-arm64/publish/$pkg-Signed.apk"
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
   "$ADB" shell am start -W -n "$pkg/.MainActivity"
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
 live-start)
   count=${2:-50000}; radius=${3:-2}; panel=${4:-false}; grid=${5:-false}; stable=${6:-true}; update=${7:-true}
   case "$count" in 25000|50000) ;; *) exit 2;; esac
   case "$radius" in 2|2.0|2.5|3|3.0) ;; *) exit 2;; esac
   for flag in "$panel" "$grid" "$stable" "$update"; do case "$flag" in true|false) ;; *) exit 2;; esac; done
   "$ADB" shell am force-stop "$pkg"
   "$ADB" shell am start -W -n "$pkg/.MainActivity" --es model train.splat --ei max_gaussians "$count" \
     --ez live_preview true --ef preview_radius "$radius" --ez preview_panel "$panel" --ez live_grid "$grid" --ez live_stable "$stable" --ez live_update "$update"
   ;;
 push)
   model=${2:-${MODEL:-}}
   [[ -f "$model" ]] || { echo 'Use make quest-push MODEL=/path/to/model.splat' >&2; exit 1; }
   case "${model,,}" in *.splat|*.ply|*.glb|*.cameras.json) ;; *) echo 'Use .splat, .ply, self-contained .glb or model.cameras.json' >&2; exit 1;; esac
   "$ADB" shell mkdir -p "$remote"
   "$ADB" push "$model" "$remote/"
   echo 'Select Refresh model list inside the viewer.'
   ;;
 log) "$ADB" logcat -s GaussianSplat-XR GaussianSplatViewer StereoKit SK AndroidRuntime DEBUG ;;
 stop) "$ADB" shell am force-stop "$pkg" ;;
 *) echo 'quest.sh build|install|start|preview-start COUNT RADIUS PANEL|live-start COUNT RADIUS PANEL GRID STABLE UPDATE|push MODEL|log|stop'; exit 2;;
esac
