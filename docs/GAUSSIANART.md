> Historical v0.2.1 generator design. C# generation was removed in v0.2.2; commands below apply to the [v0.2.1 tag](https://github.com/takago/GaussianSplat-DotNet/tree/v0.2.1/samples/GaussianArt). Current samples: [GLB files](../samples/GLB/README.md).

# GaussianArt Phase 1 — design and verification

> Historical development notes. For current v0.1.6 operation see [Quest guide](../QUEST.md) and [GaussianArt sample](https://github.com/takago/GaussianSplat-DotNet/tree/v0.2.1/samples/GaussianArt/README.md).

Base: v0.1.5, main 47d37ee8b30b35bfea9be902994148ba74f6f38e.
This candidate adds an opt-in sample only. It does not modify the existing
GaussianSplat.Core, StereoKit renderer, shader, Viewer, Android app, release
scripts or global version. The proposed branch is `dev/v0.1.6-dev1`.

## Architecture

- `samples/GaussianArt.Core`: CPU-only scene, geometry, animation, export;
  project reference to existing GaussianSplat.Core. No LLM, GUI or native code.
- `samples/GaussianArt`: CLI, generation and existing-loader round trip.
- `tests/GaussianArtSmoke`: console smoke test; no new packages.

The authored attributes retain sigma and quaternion separately, avoiding a
covariance decomposition during export. `ArtScene.ToGltfScene()` also provides
an in-memory representation for a later preview host.

Stroke geometry uses arc-length sampling of polylines; closed contours do not
repeat their first sample at the end. Circle and petal inputs are analytically
sampled into polylines. The tangent is the long Gaussian axis; a stable frame
handles near-vertical segments. Width is interpreted approximately as FWHM.
Stroke spacing is limited by both global spacing and width. Corners, intersections,
near-overlapping strokes and the core/halo sorting are visual quality experiments,
not guaranteed exact vector rasterization. The broader, lower-opacity halo is
ordinary alpha-blended Gaussian geometry, not HDR, bloom or additive emission.

Three independently animated nodes (plus a root) use a 12-second clip. Outer
rotation +1 turn, middle -2 turns and two vertical oscillations, center +2 turns
and three cycles of vertical movement and scaling. Rotation keys are no more
than 45 degrees apart; all motions are periodic. Coordinates are Y-up, XZ design
plane, and offsets are local. The ordinary Viewer applies its own display fit.

GLB writer implements the same subset as `samples/GLB/generate.py`: self-contained
GLB 2, float32 POSITION/ROTATION/SCALE/OPACITY/SH0/COLOR_0, POINTS, linear Rec.709,
node TRS and LINEAR keyframes. All binary arrays are 4-byte aligned. POSITION and
time accessors include bounds. Geometry attributes consume 72 bytes/Gaussian
before headers/animation. No custom extensions. Output is first written to a
same-directory temporary GLB, reloaded by the existing loader, and only then replaced. No general-purpose GLB exporter
or claim of full extension conformance is made.

## Local verification

```sh
make gaussianart-build
make gaussianart-test
make gaussianart-generate
make build
./run.sh samples/GaussianArt/output/magic-circle.glb --inspect --max 20000
make gaussianart-demo
make test
```

Smoke test covers degenerate segment cleanup, anisotropy, vertical tangents,
closed seam, bounded geometry, glow count, deterministic GLB, chunk/buffer
structure, existing loader round trip, independent rotations, bob/pulse, and
loop continuity with/without modulo playback. It is not a full Khronos validator.

Visual acceptance: three distinguishable moving layers, no gaps or severe
flicker, visible central 3D ornament at oblique/side angles, smooth looping.
Compare glow/no glow and 2/3 sigma with the normal Viewer; note sort/upload/FPS
logs. Check the ordinary Viewer torus/robot regression (`./test.sh animated`,
`./test.sh robot`). Quest test: transfer the generated GLB to the ordinary Viewer,
select it, observe animation and controls; do not use dynamic PLY/SPLAT mode.

This development candidate was prepared without a local .NET SDK, GPU or Quest.
Build, smoke execution, actual visual quality and device performance remain
unverified. The smoke tests are intended to expose mismatches, not to assert
prior results. Do not publish before local verification.

## Deferred

Phase 2 will define a bounded JSON design format, SVG path subset, adaptive
Bezier subdivision, and additional 3D shapes based on visual results. Phase 3
will integrate Gateway with strict data validation. GUI and Quest app are later.
No full SVG, arbitrary generated code, dynamic LOD for GLB, per-Gaussian color
animation, custom 3DGS format, or new native dependency is introduced here.
