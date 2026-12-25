# Gaussian splat GLB samples

Procedurally generated test assets for GaussianSplat-DotNet. glTF 2.0 binary, uncompressed KHR_gaussian_splatting, SH degree 0, linear Rec.709, POINTS primitives with COLOR_0 fallback. No private extensions.

- torus-static.glb: 5,000 splats.
- torus-animated.glb: 5,000 splats; 4 s rotation, translation and uniform scale clip.
- robot-animated.glb: 6,000 splats; 2 s hierarchical node animation (arms, forearms, head). Rigid parts, not skinning.

`python3 generate.py` recreates the samples; `python3 validate.py` checks container structure, accessors and selected attribute / animation invariants. Not a full Khronos validator. Desktop rendering and node animation were reported working during dev3 tests; Quest playback is unverified. A generic glTF viewer may show only fallback points. Animation looping is a player choice.

Spec: https://github.com/KhronosGroup/glTF/tree/main/extensions/2.0/Khronos/KHR_gaussian_splatting
