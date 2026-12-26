# v0.2.1-dev1 — Object quality experiment

Base: v0.2.0 (`7e7061e6175d2a4d67bec1819e515232846a9fd1`). This is an experiment, not a release. Normal placement policy, shader, Scene prefetch, GLB/animation, remote security/cache and quality presets are unchanged. Existing load options are not expanded. The v0.2.0 publish script must not be used with this development version.

## Quest / unified desktop

`object-experiment.json` in the root of the viewer's model directory (not in `objects/`) is optional, developer-only. It is read on the CPU load worker for each non-GLB Object load, including server-cached models. It overrides the existing per-load rendering mode for those objects only; invalid settings cause a load error, not a silent fallback. Existing models keep their selection until removed/reloaded. No file means existing v0.2.0 behavior. Scene and GLB ignore the file. Do not add it to a server manifest.

```
{"Mode":"Importance","MatchDynamicGuard":false}
```

| Mode | Description |
| --- | --- |
| Uniform | Exact existing eligible-array uniform ID selection |
| Importance | Fixed top-K alpha × abs(det(A)); bounded existing Fixed Heap, source-order output |
| FixedScreenArea | Fixed top-K from canonical normalized-space yaw 0, 1280×800, vertical FOV 60°, distance 1.5× largest normalized bounds extent (min 0.5 m) |
| Dynamic | Existing dynamic engine, current actual model-to-world transform; Object prefetch stays disabled |
| Full | Fixed full valid array, rejects loads exceeding available budget |

For fixed modes other than Full, valid count <= budget already bypasses ranking. FixedScreenArea is a repeatable canonical view, **not** the actual first headset pose or saved Home. It may miss detail on the reverse side; use rotation to test. The live Dynamic selection uses actual headset intrinsics/pose, not the canonical capture view. Selection and normalization are separate; all modes normalize from the entire eligible source. Fixed selection drops the source after construction. Existing dynamic record and scene budget caps remain enforced.

`MatchDynamicGuard=false` reproduces the fixed projection guard (none); `true` uses the existing dynamic reject guard (20% of shorter target edge). Dynamic always uses its existing guard regardless of this flag. The static shader optimization also differs in the original live Fixed/Dynamic paths; the PC capture controls that difference by using the same renderer path for each selection. Do not compare the different guards as though they were identical. Radius and per-model budget remain normal settings/launch overrides.

```
make quest-apk
make quest-install
make quest-push-object MODEL=$HOME/Downloads/first_3d.ply
bash tools/quest.sh object-experiment Uniform false
bash tools/quest.sh dynamic-start first_3d.ply 50000 2 0.70
# In the picker: Add Object. Keep pose/distance and lighting as constant as possible.
# Remove Object before reloading the same model with another setting:
bash tools/quest.sh object-experiment Importance false
# repeat with FixedScreenArea false; then all fixed modes true and Dynamic true
bash tools/quest.sh object-experiment-clear
```

To collect logs in a separate terminal: `make quest-log | tee object-uniform.log`. For memory use `adb shell dumpsys meminfo jp.takago.gaussiansplat.viewer` before loading, after settling, during rotation, and after removal. Do not confuse managed heap bytes with total PSS, or CPU upload submission time with GPU fence time. `ObjectExperiment` load log includes mode, valid/source/retained count, budget, guard, selection/model/session times; `ObjectTiming` logs scene-wide FPS/P95/P99 and per-session index/data upload, sort, select/prepare/commit, retention, updates, angular error. -1 upload time means renderer not initialized; Dynamic initial selection is deferred (load select/model_ms=0, eligible=0). Fixed select time is recorded once at load. Existing `SelectionTiming` gives detailed Dynamic timing/position error. For upload/commit times use changes in updates rather than treating repeated samples as new events.

Start with Uniform and Importance at 50k/2σ/0.70, then FixedScreenArea, then Dynamic. Compare isolated object first; repeat 25k/75k/100k and radius 2.5 or 3 only if useful. Compare guard false/true at identical settings. Full is allowed only for smaller models within budget. Test both locally pushed PLY and the *actual downloaded SPZ*, using the same budget. Add a Scene and second Object after single-object tests. Record stationary and repeated hand rotation/translation/scale separately, with warmup, at least 20 s per stationary run and repeated trials. Keep passthrough and panel visibility consistent. Quest FPS is not per-model. Dynamic Object does not predict hand motion; do not change Directional until evidence warrants it.

## PC reference captures

`make build` first (run.sh may otherwise reuse an old executable). A new process per capture bounds GPU resources. Use PLY/SPLAT/SPZ; all eligible records are loaded before normalization. Full is capped at 2,097,152 source records; large models may exceed RAM/VRAM/driver limits. No shader changes. Output is 1280×800 P6 PPM. Existing GPU screenshot and depth sort are reused. `Dynamic` here is an independent per-view selection (no temporal hysteresis/prefetch), not the actual live engine. It gives a static-view upper/control comparison, not a performance measurement of live Dynamic. FixedScreenArea always selects yaw 0 then renders any requested yaw. Full reference should also be captured at 3σ with no guard to compare with external viewers; compare same radius and guard first.

```
mkdir -p test-logs/object
for yaw in 0 90 180; do
  for bg in black white; do
    ./run.sh --object-capture "$HOME/Downloads/first_3d.ply" Full 1048576 2 "$yaw" "test-logs/object/full-$yaw-$bg.ppm" "$bg" reject20
    for mode in Uniform Importance FixedScreenArea Dynamic; do
      ./run.sh --object-capture "$HOME/Downloads/first_3d.ply" "$mode" 50000 2 "$yaw" "test-logs/object/$mode-$yaw-$bg.ppm" "$bg" reject20
    done
  done
done
python3 tools/object-image-metrics.py test-logs/object/full-0-black.ppm test-logs/object/full-0-white.ppm test-logs/object/Importance-0-black.ppm test-logs/object/Importance-0-white.ppm
```

NumPy metric: PSNR on each background and fraction of reference pixels with low background sensitivity (white minus black RGB <=0.10) that become high sensitivity (>=0.50) in candidate. This is a proxy for holes, not calibrated linear alpha (depends on screenshot transfer function/compositing). Confirm black/white background actually changes in the screenshot, compare images visually; SSIM and SuperSplat matched-camera validation remain follow-ups. `none` instead of `reject20` compares with no oversize guard. PLY vs SPZ independent bounds may differ due to quantization/filtering; record normalization logs, avoid treating their independently fitted images as exact pixel correspondences. Use existing `tools/spz-reference.sh` for encoder/decoder validation. Never redistribute user model unless license permits.

## Validation and stop gates

`make object-experiment-test`, `make viewer-scene-test`, `make spz-test`, `make remote-test`, `make gaussianart-test`, `make dynamic-test`, `make dev8-test`, `make build`, `make quest-apk`. C# test includes exact Uniform parity, stable importance ties, heap parity, canonical camera, full budget rejection, cancellation and settings. Actual GPU / Quest tests required; no release until verified. Keep dev1 default unchanged. If Importance provides sufficient coverage without excessive fill-rate loss, prefer fixed; otherwise evaluate live Dynamic cost and stability. Do not implement new predictive algorithms before the measurements.
