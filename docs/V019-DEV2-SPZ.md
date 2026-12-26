# v0.1.9-dev2 — SPZ integration and validation candidate

Historical integration candidate; the final version and publication procedure are in [release checklist](V019-RELEASE-CHECK.md), and developer measurements in [results](V019-RESULTS.md). The commands below also apply to v0.1.9.

Base: v0.1.8 `b9cb2051c3160c97a0213070d581257a9700739c` + dev1 patch. Combines planned dev2/3/4 implementation work; actual build/device results must be obtained before release. No changes to HLSL, GaussianRenderer, sort, Screen Area, Directional, Jacobian, Fixed Heap, budgets, or quality presets. No server networking in this version. Future remote-client HTTPS verification bypass remains per-server, explicit opt-in, default off.

## Implementation

- `GaussianModel.Load`, `DynamicGaussianSource.Load`, Viewer policy and catalogue, ordinary Linux/Quest paths and categorized upload support `.spz` / `.SPZ`.
- Quest Scene uses Dynamic, Object uses Fixed by default, with the existing overrides. The worker prepares the source and normalized model before committing on the XR thread. The existing combined dynamic-source and allocation limits remain. Fixed still normalizes against the full eligible source before sampling; no new GPU path.
- Full SPZ loads allocate one exact-sized Gaussian array after counting nonzero alpha. This avoids the dev1 List plus ToArray duplication (up to 128 MiB additional copy at maximum count); not a measured peak-memory reduction. Packed attributes still occupy up to 40 MiB and SH4 validation can transiently allocate 144 MiB. No parallel expansion or extra native runtime. Cancellation is cooperative; a synchronous ZstdSharp call cannot be interrupted.
- `ModelLoad` logs CPU preparation time (including normalization, excluding camera import and GPU commit), file size, source/retained counts and current process-wide managed heap; not peak memory or first-display latency.
- Candidate version 0.1.9-dev2, Android versionCode 18, same application ID and signature policy. Historical publisher is blocked except origin checks; do not publish this candidate.

## Compatibility decision

SPZ v4 without extensions is required for the server MVP. v3 gzip reuses smallest-three but needs a bounded sequential gzip parser and legacy header tests. v2 needs old quaternion reconstruction as well. v1 uses float16 and has low expected value. Defer all gzip formats until actual external files or server interoperability require them; use official conversion to v4 when needed. Do not silently skip extension flags, since coordinate and attribute semantics may change. Full extension support needs a dedicated specification/fixture investigation. High SH is verified and discarded; the renderer remains SH0. `SpzLoader.Inspect` is structural only. Official sources are pinned in [dev1](V019-DEV1-SPZ.md).

## Test steps

```sh
sudo apt install zstd
make spz-test
make release-check
make build
./run.sh test-logs/spz-fixtures/demo.spz --inspect --max 50000
./run.sh test-logs/spz-fixtures/demo.spz --max 50000
./run.sh test-logs/spz-fixtures/demo.spz --dynamic --max 50000
```

The demo is independent synthetic data, not an official SPZ sample. Smoke also exercises path dispatch, normalization, Fixed/Dynamic policy, malformed file handling and catalog. Mock ADB checks transfers and startup without a device.

### Official parity and conversion

Use Python 3.12+, the official source commit below and the existing system toolchain; a C++ reference build is not an application runtime dependency. On systems without `python3-venv` install it. Run from the repo root.

```sh
python3 -m venv ~/spz-reference-venv
source ~/spz-reference-venv/bin/activate
python -m pip install 'spz @ git+https://github.com/nianticlabs/spz.git@467602e5fb483717f1b83a7cc3b63a11d1f1b6ab'
bash tools/spz-reference.sh "$HOME/Downloads/train.splat"
```

Omit the model argument for SH0–4 synthetic parity only. Alternatively pass a matching original 3DGS `.ply`. The SPLAT conversion assumes the source world is RDF, as does the PLY path; do not use it on data in another world convention without transforming metadata. SPLAT conversion reconstructs log sigma, logit opacity, normalized XYZW and SH0; endpoints are clipped before logit and quantize back to 0/255. The official encoder produces `test-logs/spz-reference/converted.spz`, overwriting that generated output on subsequent runs; the input is not modified. If the official encoder produces extension-bearing output, the candidate intentionally refuses it; record the rejection rather than strip metadata. The compare tests validate position, covariance and RGBA against the official RDF decode, not original unquantized geometry. Record reference package provenance and exact source commit.

```sh
cp test-logs/spz-reference/converted.spz "$HOME/Downloads/train.spz"
python3 tools/spz-bench.py --repeat 3 "$HOME/Downloads/train.splat" "$HOME/Downloads/train.spz"
```

If using a PLY input, use the matching PLY and SPZ paths instead. All three formats may be supplied when derived from the same original model. The benchmark builds once and runs one full load in each fresh process, interleaved by round. CSV has file bytes, counts, decode time, total managed allocation, managed heap delta after GC, before/after RSS and peak process RSS. No cache flush, shader, normalization or GPU work. Different retained counts/SH and quantization must be accounted for. Report median and spread, not a single run. For rendering quality compare the same fixed view and budget, with matching sidecars and output coordinate systems; separately compare original data against official-decoded and C#-decoded SPZ. Quantization may change eligibility, ranking and visual appearance.

### Quest device check

```sh
make quest-apk
make quest-install
make quest-push-object MODEL=test-logs/spz-fixtures/demo.spz
make quest-push-scene MODEL="$HOME/Downloads/train.spz"
make quest-push-scene MODEL=samples/ViewCheck/train.cameras.json
make quest-start
```

Use the camera sidecar only if it matches the source and world frame. In the headset select the Scene and then Add Object; compare to the same original SPLAT/PLY using Balanced, 50k, 70%, radius 2, with the same trajectory. Check direct grabbing, scene replacement, capture camera navigation, passthrough, old PLY/SPLAT/GLB, cancellation, and repeated loading of malformed files without losing the current scene. `make quest-log` gives `ModelLoad` and frame/selection statistics. `adb shell dumpsys meminfo jp.takago.gaussiansplat.viewer` before load and after stabilization (and repeated loads) gives device PSS snapshots, not true peak; monitor during load separately if needed. Measure user-visible first display separately from CPU prep. Restart before comparable runs; check temperature and current settings. No claim of unchanged FPS without tests. Large source count caps do not guarantee memory fit.

## Release gates / status

Preparation environment: independent fixture generation, Python syntax, mock ADB and mathematical regression, patch apply/diff inspection. .NET and Quest hardware unavailable here. C# build, all managed smoke/official comparison, GPU/display/Quest memory tests, real benchmark values are pending. After successful local testing, review any failures, update the evidence and prepare a new v0.1.9 release script (do not use the v0.1.8 publisher). No push performed.
