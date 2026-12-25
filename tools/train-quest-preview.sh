#!/usr/bin/env bash
# Push the exact offline-selected model and camera sidecar; launch the opt-in preset.
set -euo pipefail
cd "$(dirname "$0")/.."
count=${1:-50000}; radius=${2:-3}; panel=${3:-false}
case "$count" in 25000|50000) ;; *) echo 'Usage: tools/train-quest-preview.sh [25000|50000] [2|2.5|3] [true|false (panel)]' >&2; exit 2;; esac
case "$radius" in 2|2.0|2.5|3|3.0) ;; *) echo 'Invalid radius' >&2; exit 2;; esac
case "$panel" in true|false) ;; *) echo 'Panel must be true or false' >&2; exit 2;; esac
model=''
if [[ -n ${TRAIN_PREVIEW_DIR:-} ]]; then
    model="$TRAIN_PREVIEW_DIR/$count-screen-area.splat"
else
    for d in test-logs/view-selection-*/; do
        p="$d$count-screen-area.splat"
        [[ -s "$p" ]] || continue
        if [[ -z "$model" || "$p" -nt "$model" ]]; then model="$p"; fi
    done
fi
[[ -n "$model" && -s "$model" ]] || { echo "Missing $count-screen-area.splat; run tools/view-selection.py first or set TRAIN_PREVIEW_DIR." >&2; exit 1; }
[[ $(wc -c < "$model") -eq $((count*32)) ]] || { echo 'Unexpected SPLAT length; refusing to launch.' >&2; exit 1; }
tmp=$(mktemp -d); trap 'rm -rf -- "$tmp"' EXIT
cp samples/ViewCheck/train.cameras.json "$tmp/$count-screen-area.cameras.json"
./tools/quest.sh push "$model"
./tools/quest.sh push "$tmp/$count-screen-area.cameras.json"
echo "Put on the headset and look straight ahead. Starting preview camera 0."
./tools/quest.sh preview-start "$count" "$radius" "$panel"
