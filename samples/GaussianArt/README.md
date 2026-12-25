# GaussianArt — Phase 1 (v0.1.6-dev1 candidate)

Pure C# procedural animated Gaussian art. The first fixture is a three-layer
magic circle with opposing rotations, floating petals, pulsing center and
vertical ornaments. This is not yet an LLM app or an SVG parser.

From the repository root, with .NET 10:

```sh
make gaussianart-build
make gaussianart-test
make gaussianart-generate    # no graphics required
make gaussianart-demo        # build and open ordinary StereoKit Viewer
```

Output: `samples/GaussianArt/output/magic-circle.glb` (ignored by Git).
The generate/demo targets replace that output; choose `ART_OUTPUT` for a new file.

```sh
make gaussianart-generate ART_OUTPUT=/tmp/magic-clean.glb ART_FLAGS=--no-glow
make gaussianart-demo ART_SPACING=0.018 ART_MAX=20000
./run.sh samples/GaussianArt/output/magic-circle.glb --max 20000 --size 1.2 --controls
```

`ART_SPACING` controls the maximum nominal distance between samples; thin strokes
may require closer spacing. The budget is a hard cap, not a truncation target.
Increase spacing or disable glow when the cap is exceeded (thin-stroke spacing
can still be limited by stroke width). The 12-second clip loops in the Viewer.
For Quest, use ordinary Viewer, not `quest-dynamic`:

```sh
make quest-push MODEL=samples/GaussianArt/output/magic-circle.glb
make quest-start
```

Select `magic-circle.glb` in Models. Quest animated playback and performance must
be tested on device. See [design and tests](../../docs/GAUSSIANART.md).
