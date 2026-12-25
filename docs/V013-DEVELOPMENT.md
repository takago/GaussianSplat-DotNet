# v0.1.3-dev1 development candidate

Base: v0.1.0. Three local commits; no tag, push or release. Do not use the old v0.1.0 publish.sh for this candidate.

## Scope
- Shared normalization and quality application; extracted Quest loading and legacy camera data. Existing defaults retained.
- Prefix selection is an experiment, not a guaranteed importance sort. It may select fewer than the budget due to existing alpha rejection. GLB selection is unchanged.
- Original 3DGS camera JSON, static PLY/SPLAT reference capture in source coordinates (no fit), Quest sidecar `model.cameras.json`. Quest retains the HMD projection and 300k cap.
- Experimental CPU visibility filter only in explicit desktop reference capture; full sort still performed, reduced index submission may help. Interactive and stereo culling deferred until per-eye matrices and performance can be verified.
- Static upload staging array no longer retained after initial upload; GPU vertex/index/texture formats unchanged. No GPU memory reduction claimed.
- AndroidXrProcess and MainActivity unchanged. Existing make targets and app ID retained.

## Build and regression

```
./test.sh prepare
./test.sh robot
./test.sh model /path/to/plush.splat --max 50000 --controls
make quest-apk
make quest-install
make quest-start
```

Test Exit and relaunch 3 times; open system menu and resume. Verify panel priority, visibility, one/two-hand grabbing, object/scene modes, train camera fallback and sidecar. Confirm same signing key; do not uninstall just to update.

## Reference capture (Linux, static models only)

```
./test.sh model /path/to/train.splat --max 2000000 --cameras samples/ViewCheck/train.cameras.json --camera-index 0 --radius 3 --capture /tmp/train-full.ppm
./test.sh model /path/to/train.splat --max 300000 --cameras samples/ViewCheck/train.cameras.json --camera-index 0 --radius 3 --capture /tmp/train-300k.ppm
./test.sh model /path/to/train.splat --max 300000 --sampling prefix --cameras samples/ViewCheck/train.cameras.json --camera-index 0 --radius 3 --capture /tmp/train-prefix.ppm
./test.sh model /path/to/train.splat --max 300000 --cameras samples/ViewCheck/train.cameras.json --camera-index 0 --radius 3 --cpu-cull --capture /tmp/train-cull.ppm
```

Start at 50k; advance to 300k, then 1M only if memory and rendering remain stable. `--max` is a cap, not a guarantee of full count. Capture paths must not exist. Camera JSON uses original 3DGS fields position, rotation, width, height, fx, fy (centered principal point). Check image orientation with asymmetric fixture, color and projection against upstream before trusting metrics. Compare cull on/off images at identical settings; report count, timings and differences. PPM is a diagnostic image, not a new model format. GPU timings and actual peak memory are not measured by the capture. A single capture is not a sustained performance benchmark.

For Quest copy `train.splat` and optionally `train.cameras.json` using `make quest-push MODEL=...`; sidecar overrides fallback. Use existing reference controls in Scene mode. Model and camera must use same coordinate convention.

## Deferred
True importance selection, per-eye frustum union, spatial partition, view-dependent LOD, GPU storage/instancing changes, SH, Vulkan. Evaluate after baseline evidence. No 1M Quest claim. Do not publish until Linux and Quest regressions pass.
