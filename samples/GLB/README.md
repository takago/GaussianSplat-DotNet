# Gaussian splat GLB samples

Procedurally generated test assets for GaussianSplat-DotNet. glTF 2.0 binary, uncompressed KHR_gaussian_splatting, SH degree 0, linear Rec.709, POINTS primitives with COLOR_0 fallback. No private extensions.

- torus-static.glb: 5,000 splats.
- torus-animated.glb: 5,000 splats; 4 s rotation, translation and uniform scale clip.
- robot-animated.glb: 6,000 splats; 2 s hierarchical node animation (arms, forearms, head). Rigid parts, not skinning.

`python3 generate.py` recreates the three torus/robot fixtures; `python3 validate.py` checks container structure, accessors and selected attribute / animation invariants. Not a full Khronos validator. Desktop rendering and node animation were reported working during dev3 tests; Quest playback is unverified. A generic glTF viewer may show only fallback points. Animation looping is a player choice.

Spec: https://github.com/KhronosGroup/glTF/tree/main/extensions/2.0/Khronos/KHR_gaussian_splatting

## Bundled original GaussianArt samples

- `magic-circle.glb`: Astral Resonance, three animated layers.
- `magic-circle-namuamidabutsu.glb`: Nembutsu ring, three animated layers.

Both have a 12-second clip and were exported by the original C# CLI before its removal. The source remains at [v0.2.1](https://github.com/takago/GaussianSplat-DotNet/tree/v0.2.1/samples/GaussianArt). Select them under **+ Add Object** in the unified Viewer. Sample2 incorporates fixed glyph masks from Noto Serif CJK JP Bold (SIL OFL 1.1); see [notices](../../docs/THIRD-PARTY-NOTICES.md).

## AI World summoning effect

`summoning-circle-flat.glb` is a derived 9,648-splat version of Astral Resonance.
All Gaussian centers are on local Y=0, layer offsets and translation animation
are removed, and yaw rotations and the core scale animation are retained.
The Gaussians still have finite covariance/thickness. Recreate with
`python3 samples/GLB/flatten-circle.py` from the repository root. The original
art samples remain unchanged. This effect is the default in StereoKit AI World, Unity AI World and the Unity
Gaussian Summoning sample. The standalone Magic circle animation sample
continues to use the original three-layer artwork.
