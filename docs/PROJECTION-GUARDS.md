# v0.1.3-dev3: experimental projected Gaussian safeguards

> Historical development notes below. For current release commands and hardware evidence, see [current release notes](../RELEASE_NOTES.md) and [README](../README.md).

Dev2 device logs: train.splat, camera 0, 1959x1090, 1,026,282 retained of 1,026,508 source records. The unbounded image was obscured; fixed sigma rejection at 128–256 px produced recognizable detail. This establishes the importance of oversized projected splats, not the ultimate cause or equivalence to other renderers. The previous CPU visibility experiment reduced the submitted count by about 10.5%; it stays off by default and is not used on Quest.

## Controls

- Default: all new guards disabled; `--max-sigma-px` alone retains dev2 rejection behavior.
- `--oversize clamp` with a positive limit caps the two projected covariance eigenvalues independently. Peak alpha unchanged; not mass-preserving or physically exact. `reject` removes the entire oversized splat.
- `--max-sigma-fraction 0.2`: sigma limit is 20% of shorter target edge (218 px for 1959x1090). Mutually exclusive with a positive fixed limit. It scales with resolution, not camera FOV.
- `--center-margin 1.2`: discard centers outside ±1.2 NDC; even a visible edge-overlapping splat may be discarded. 0 disables.
- `--near-sigma 1`: reject a center whose perspective depth is within one axial sigma of the eye plane. 0 disables. This is an approximate eye-plane guard, not exact near-plane clipping/integration.
- CPU reference visibility remains conservative for these reductions. It intentionally does not mirror them or optimize their cost.

Quest: open **Projection** from the main panel. Scene reject/clamp 20% are opt-in presets (radius 2.5); use Relative or Fixed sigma slider, independent Center/Eye buttons. Legacy projection disables all guards, leaving the current radius and other quality settings unchanged. Quality presets reset guards. The reported eye dimensions are used; the actual eye render-target size may differ. No automatic per-mode change. Keep panel priority and model visibility controls. The app ID, storage, lifecycle and make targets are unchanged.

## Test sequence

1. `./test.sh prepare`; run existing torus/robot and orientation fixture with all guards off. Compare with dev2 images (same resolution/settings). Confirm `--oversize clamp --max-sigma-px 0` has no effect.
2. `python3 tools/projection-matrix.py ~/Downloads/train.splat --cameras samples/ViewCheck/train.cameras.json --full` (start with `--max 300000` if memory is limited). The tool captures independent settings and saves PPM, logs, manifest, CSV under `test-logs/projection-matrix-*`. `reject256` is only a diagnostic reference, not ground truth. No GPU timing or sustained FPS claim.
3. Repeat for `--views 0 4 8 --cases reject128 clamp128 clamp256 center12 eye1 clamp256-center12` if the first run is satisfactory. Inspect background/detail and edge artifacts; compare to the upstream renderer at matching pose/projection/colors before setting defaults.
4. Re-evaluate sampling using the selected projection mode: `python3 tools/reference-matrix.py ~/Downloads/train.splat --cameras samples/ViewCheck/train.cameras.json --counts 50000 100000 300000 --full --max-sigma-px 256 --oversize reject`. Change to clamp only if warranted by step 2. PSNR versus a guarded full capture is a relative metric, not external ground truth.
5. Quest: build/install via existing make commands. Verify exit/relaunch three times, system menu/resume, panels/hand controls; compare plush (legacy) and train (50k/100k/300k), fixed/relative rejection and clamp. Record FPS from logcat, visual appearance and any stereo discrepancies. Do not increase the Quest cap before memory/thermal validation.

## Validation limits

Local source/patch/static and numeric checks only. `python3 tools/check-projection-math.py` checks the spectral formula in double precision (10,000 cases), not GPU float32 execution; both matrix tools were tested with mock PPM captures. All six GLB fixtures passed existing structural checks; .NET/HLSL compiler and hardware unavailable in the packaging environment. No changes to sorting, GPU formats, LOD or XR lifecycle. `publish.sh` remains the historical v0.1.0 release helper; do not run it for this candidate.
