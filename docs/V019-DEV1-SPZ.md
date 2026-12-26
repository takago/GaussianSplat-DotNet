# v0.1.9-dev1 — SPZ v4 decoder (historical CPU-only candidate)

See [dev2 integration](V019-DEV2-SPZ.md) for the current candidate; the scope and memory notes below describe dev1.

Base: official v0.1.8 `b9cb2051c3160c97a0213070d581257a9700739c`. No release version, APK, viewer, model-format dispatch, rendering or selection-kernel changes in dev1. The dependency is pinned to `ZstdSharp.Port` 0.9.1; .NET 10 and Android build/runtime verification are pending.

## Supported input

- Extension-free NGSP version 4, little endian, 32-byte header, TOC at offset 32; one independent Zstandard frame per attribute stream, five streams for SH0 and six for SH1–4. TOC entries are compressed/uncompressed uint64 sizes in order positions, alphas, colors, scales, rotations, SH.
- Default output RDF, like official PLY conversion; optional RUB output. Input is standard RUB. Position and rotation are transformed consistently; covariance equals M Σ Mᵀ for M=diag(1,-1,-1). Camera JSON is not transformed by the decoder; it must match the chosen output world frame. A PLY world frame is not necessarily RDF.
- Sign-extended 24-bit coordinates divided by 2^fractionalBits; linear scale exp(byte/16−10); alpha byte/255; RGB clamp(0.5 + SH0 * ((byte/255−0.5)/0.15)); 32-bit signed-magnitude smallest-three XYZW quaternion with largest component nonnegative. Output uses existing Gaussian.Create and GaussianSelection. Zero alpha is dropped, matching the effective 1/255 eligibility threshold. Higher SH streams are decoded/validated and discarded; SH0 only. Antialiased flag is reported by Inspect, not interpreted by the renderer.
- Explicitly reject extension flags/TOC extension zones (including coordinate-system overrides and appended extension frames), v1–3 gzip, other versions, dictionaries and concatenated frames. This restriction is deliberate until extension semantics and legacy value are evaluated; do not market as full SPZ v4 compatibility. The server should emit extension-free v4 until supported. No SPZ encoder in C#.

## API

```csharp
using var s = File.OpenRead("model.spz");
var info = SpzLoader.Inspect(s); // structural validation only, preserves position
var model = GaussianLoader.ReadSpz(s, SpzLoader.MaxRecords, requireFull: true);
```

The stream is readable, seekable, positioned at the start of a single SPZ ending at EOF. The caller owns it. Successful Read advances to EOF. `maxSplats`, sampling and `requireFull` match existing loader semantics. `SpzCoordinates.Rub` is available for explicit callers. No `GaussianModel.Load(path)` or Viewer integration yet.

## Safety and memory

2,097,152 source records, 256 MiB file and 256 MiB Zstandard window caps. Checked sizes, exact TOC/EOF boundaries and expected output sizes; independently inspect frame boundaries and reject invalid quaternion radicand. Decompress into bounded destination buffers, not an allocation based on untrusted frame content size. Higher SH is validated first and not retained. Small compressed buffers are pooled, large buffers are not pooled. No unbounded decompression or network input. Cancellation at reads, frame-block checks, between attributes and during model construction; a synchronous ZstdSharp Unwrap call cannot be interrupted. Peak memory is not yet optimized or measured: raw SH4 can be 144 MiB at the source limit, retained packed core attributes 40 MiB, and the existing selection List plus final Gaussian array can temporarily duplicate 128 MiB each. GC and multiple models may increase peak further. Do not assume the source cap implies Quest can load every file; measure in dev2/3. No changes to hot loops or rendering.

## Linux smoke test

Install .NET 10 SDK, Python 3 and zstd CLI (`sudo apt install zstd`). From repository root:

```sh
make spz-test 2>&1 | tee ~/Downloads/gsplat-v019-dev1.log
# Or run directly (if dotnet is under ~/.dotnet):
python3 tools/spz-fixtures.py generate test-logs/spz-fixtures
~/.dotnet/dotnet run -c Release --project tests/SpzSmoke -- test-logs/spz-fixtures
make test
```

Use `set -o pipefail` in bash when logging through tee. Fixtures are generated using the independent zstd CLI, not the C# decoder. The expected binary contains source and eligible counts plus per-record position, six covariance entries and RGBA. Tests cover SH0–4, all omitted quaternion indices, signed coordinate extrema, alpha endpoints, RDF/RUB, four sampling modes, cancellation, stream origin/ownership and malformed cases. Synthetic expected values are **not** an official implementation result.

## Official oracle (separate mandatory compatibility check)

Pinned official source: [Niantic SPZ 467602e5](https://github.com/nianticlabs/spz/tree/467602e5fb483717f1b83a7cc3b63a11d1f1b6ab). Python binding built separately from that commit, not needed for application runtime. Python 3.12+, C++ toolchain, git, CMake and network access may be required for the reference build.

```sh
python3 -m venv ~/spz-reference-venv
source ~/spz-reference-venv/bin/activate
python -m pip install 'spz @ git+https://github.com/nianticlabs/spz.git@467602e5fb483717f1b83a7cc3b63a11d1f1b6ab'
python tools/spz-fixtures.py official test-logs/spz-fixtures/sh3.spz test-logs/spz-fixtures/official-sh3.bin
dotnet run -c Release --project tests/SpzSmoke -- --compare test-logs/spz-fixtures/sh3.spz test-logs/spz-fixtures/official-sh3.bin
# Real PLY (RDF world) -> official v4 -> official RDF oracle:
python tools/spz-fixtures.py official test-logs/room.spz test-logs/room-expected.bin --from-ply ~/Downloads/room.ply
dotnet run -c Release --project tests/SpzSmoke -- --compare test-logs/room.spz test-logs/room-expected.bin
```

Use `~/.dotnet/dotnet` if not in PATH. This comparison includes official attribute conversion to RDF, covariance, color and alpha; deliberately discards high SH to match current renderer. Compare all synthetic degrees and real datasets. Record exact reference commit and log. File size, CPU decode milliseconds and process peak working set are logged; the latter includes runtime and prior process allocations, not decoder-only memory. Dedicated fresh-process PLY/SPLAT/SPZ benchmark and actual Linux/Quest draw verification are dev2/3 work.

## Verification status in preparation environment

Synthetic fixture generation, independent CLI decompression of valid fixture streams, Python syntax and patch application checked. .NET SDK, NuGet network and official Python binding unavailable here; **C# build, smoke execution and official-oracle comparison have not been run**. No Linux GPU or Quest device tests. Do not release before these gates pass.

## Next stages

1. dev1 gate: compile and run smoke tests; official oracle on synthetic and real v4 files; fix any mismatches.
2. dev2: integrate with v0.1.8 GaussianModel/DynamicGaussianSource/ViewerModelData/ViewerModelCatalog and Linux CLI; camera sidecars, extension policy and old versions evaluated separately.
3. dev3: Android/Quest unified viewer and ADB transfer, Scene/Object and multiple models, memory/latency measurements; preserve Fast/Balanced/High, prediction, Jacobian, fixed heap, shader and GaussianArt.
4. Server remains separate; client networking later includes per-server optional TLS certificate validation bypass, default OFF, explicit warning for development use. No certificate or network settings in this decoder.
