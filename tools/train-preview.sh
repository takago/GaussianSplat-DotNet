#!/usr/bin/env bash
# Opt-in desktop preview of the screen-area subsets from dev4-step1.
set -euo pipefail
cd "$(dirname "$0")/.."
count=${1:-50000}
if (($#)); then shift; fi
case "$count" in 25000|50000) ;; *) echo 'Usage: tools/train-preview.sh [25000|50000] [viewer options...]' >&2; exit 2;; esac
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
exec ./run.sh "$model" --max "$count" --sampling uniform --radius 3 --variance 0 \
    --max-sigma-px 0 --max-sigma-fraction 0.2 --oversize reject \
    --center-margin 0 --near-sigma 0 --min-opacity 0 --splat-scale 1 \
    --scene-view --cameras samples/ViewCheck/train.cameras.json --camera-index 0 "$@"
