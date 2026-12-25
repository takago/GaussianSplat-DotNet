# v0.1.3-dev4 step 1: offline view selection (experimental tools only)

> Historical development notes below. For current release commands and hardware evidence, see [current release notes](../RELEASE_NOTES.md) and [README](../README.md).

Goal: determine whether 25k–50k static splats can reproduce a full scene better than the existing alpha×volume Importance method before changing the Quest renderer. The v0.1.3-dev3 C# / HLSL / APK are unchanged. No live LOD, model merging, or FPS improvement is claimed.

Requirements: Python 3 with NumPy (`sudo apt install python3-numpy` on Ubuntu/Mint), existing working dev3 desktop viewer. No rebuild required if dev3 is already built. Only 32-byte SPLAT, not PLY/GLB.

```sh
python3 tools/check-view-selection.py
python3 tools/view-selection.py ~/Downloads/train.splat \
  --cameras samples/ViewCheck/train.cameras.json \
  --counts 25000 50000 \
  --reference-dir test-logs/reference-matrix-lqmrk2on \
  --allow-post-capture-segv
```

This captures 8 images, using the existing full-count reference if its model/camera SHA-256, camera index, guard configuration and PPM dimensions/completion log match. The camera defaults to index 0, radius 3, Reject at 20% of the short edge, no center/near guard, normal colors, no CPU culling. PSNR and MAE are compared to full-count rendering, not ground truth. `--allow-post-capture-segv` is explicitly opt-in, accepts only exit -11 with a complete, size-checked PPM and matching completion log, records the nonzero exit and warning; it does not fix a crash. The reused historical reference has no independently verified process exit code. No stale incomplete capture is accepted. Re-run the same arguments with `--resume test-logs/view-selection-...` to reuse validated completed cases. The source/camera/plan and cached image hashes must match.

Selection methods:
- `importance`: existing alpha × 3D sigma volume (baseline, original viewer).
- `screen-area`: alpha × sqrt(det(projected covariance)) × approximate visible bounding box fraction.
- `screen-detail`: alpha × sqrt(visible area) to reduce preference for large ellipses.
- `screen-balanced`: screen-area with 25% of budget distributed evenly among occupied 8×8 screen tiles, remaining budget globally ranked. Tile uses projected center (clamped to screen). This is a heuristic, not geometry-aware merging.

CPU projection uses the original camera coordinates, normalized camera rotation columns, quaternion-decoded axes, perspective Jacobian, reference near/far center range (.2, 200), Reject sigma threshold, radius-dependent bounding-box overlap. It approximates the GPU projection (double precision, no actual ellipse intersection, occlusion or alpha composition). The selected records retain original position, rotation, scale, color, opacity and source order; no rescaling or retraining. For a view with fewer eligible splats than the cap, export fewer, with actual count printed. Subset output is intentionally view-specific; other viewpoints can lose geometry. Do not use as a general Quest quality preset yet.

Outputs: `test-logs/view-selection-*/` with selected `.splat` files, PPM captures, logs, per-case JSON and `comparison.csv`. `--select-only` exports without calling the renderer. Repeat with `--camera-index 2` (omit `--reference-dir` to acquire a matching full reference) only after checking the first view. To share just results, archive CSV, JSON, PPM and TXT files (exclude subset SPLAT unless needed).

Tests: synthetic known projection, camera rotation, anisotropy, deterministic ranking, tile quota, PPM/log validation, mocked post-capture SIGSEGV and resume. Real train model and Quest performance require device-side experiments. Do not extrapolate static PSNR to FPS or multi-view quality.
