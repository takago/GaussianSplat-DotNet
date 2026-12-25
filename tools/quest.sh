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
apk="$root/dist/GaussianSplat-Viewer-v0.1.3-dev3-arm64.apk"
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
 *) echo 'quest.sh build|install|start|push MODEL|log|stop'; exit 2;;
esac
