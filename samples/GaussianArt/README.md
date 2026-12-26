# GaussianArt — Phase 1 (v0.1.6-dev4 candidate)

Pure C# procedural animated Gaussian art. Two fixtures are available:

- `sample1`: the original three-layer Astral Resonance magic circle.
- `sample2`: a new ring with the phrase `南無阿弥陀仏` arranged around the circumference.

This is not yet an LLM app or an SVG parser.

From the repository root, with .NET 10:

```sh
make gaussianart-build
make gaussianart-test
make gaussianart-generate                      # sample1 by default
make gaussianart-demo
make gaussianart-sample2                       # generate sample2 only
make gaussianart-demo2                         # generate sample2 and open Viewer
```

Outputs are ignored by Git. By default, sample1 uses
`samples/GaussianArt/output/magic-circle.glb`. The convenience target for
sample2 writes `samples/GaussianArt/output/magic-circle-namuamidabutsu.glb`.

```sh
make gaussianart-generate ART_OUTPUT=/tmp/magic-clean.glb ART_FLAGS=--no-glow
make gaussianart-generate ART_SAMPLE=sample2 ART_OUTPUT=/tmp/namu.glb
make gaussianart-demo ART_SPACING=0.018 ART_MAX=20000
./run.sh samples/GaussianArt/output/magic-circle-namuamidabutsu.glb --max 20000 --size 1.2 --controls
```

`ART_SPACING` controls the maximum nominal distance between samples; thin strokes
may require closer spacing. The budget is a hard cap, not a truncation target.
Increase spacing or disable glow when the cap is exceeded (thin-stroke spacing
can still be limited by stroke width). The 12-second clip loops in the Viewer.
For Quest, use the unified Viewer:

```sh
make quest-push MODEL=samples/GaussianArt/output/magic-circle-namuamidabutsu.glb
make quest-dynamic MODEL=magic-circle-namuamidabutsu.glb
```

Select the model in Models if you do not pass `MODEL=...`. Quest animated
playback and performance must be tested on device.

Sample2 uses six fixed rendered text masks from Noto Serif CJK JP Bold
(Noto CJK, SIL Open Font License 1.1). The masks are sample artwork converted
to Gaussian strokes; no font file or runtime font dependency is included.
See https://github.com/notofonts/noto-cjk for the font project.
