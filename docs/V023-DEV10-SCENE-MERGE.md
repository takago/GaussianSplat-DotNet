# v0.2.3-dev10: overlap-aware Scene merge diagnostics

Experimental capture paths only. Normal Scene/Object rendering, shader, selection policy,
normalization and source files are unchanged. No original photograph or training needed.

- `Merge75{Full,Dynamic,Tile}`: dev9 legacy merge control, with rejection counters.
- `Merge75Overlap{Full,Dynamic,Tile}`: same six voxel passes and 32 probes per record,
  but alpha is estimated using the orthographic Gaussian overlap integral in the
  representative tangent plane. Reuses index storage and compacts the work array in place.
- `Merge50Wide{Full,Dynamic,Tile}`: overlap alpha, 64 probes, up to eight passes (adds
  two coarser 64-grid passes), 50% target. May stop after at least four passes if two
  consecutive passes each merge less than 0.2% of the current population. No change
  to color, shape, orientation, depth or growth thresholds. Target is a lower bound,
  not a guaranteed reduction. Early stop is a heuristic and can miss coarser matches.

For projected covariance matrices P,Q and center difference d, the product integral
(divided by 2*pi) is sqrt(det(P)*det(Q)/det(P+Q))*exp(-d^T(P+Q)^-1*d/2).
Subtract the alpha-weighted product from the sum of the two alpha-weighted areas,
then divide by the representative projected area. This approximates integrated
transmittance along one orthographic direction, not finite-radius perspective
compositing, RGB layer order, or exact appearance. Alpha can still saturate; report it.
The 3D covariance moments and color weights remain as in dev9. Different alpha changes
later pairing decisions, so overlap and legacy need not produce identical IDs/counts.

New counters are mutually exclusive per examined candidate (first failed condition);
used candidates are counted separately. `probes = sum(rejected) + input - output`.
`probe_limited` counts unsuccessful searches with an unvisited candidate remaining,
not the number of missed compatible candidates. Empty cells are not probes.

```
make dev10-evaluation-test
python3 tools/dev10-evaluate.py --room ~/Downloads/test_room.spz \
  --train ~/Downloads/train.splat --out test-logs/scene-v023-dev10
```

Default: 11 candidates + original Full, 18 views, black/white, 432 captures.
For a faster run specify `--modes Dynamic CenterTileCoverageFineWeight2 Merge75Full
Merge75Tile Merge75OverlapFull Merge75OverlapTile Merge50WideFull Merge50WideTile`
(324 captures). Resume with `--resume --no-build`. New output directory is required
for different settings. `make build` includes CoreSmoke unless `--no-build` is used.

Results: `merge-summary.csv`, `merge-comparison.csv`, `merge-rejections.csv` for each
model; `scene-v023-dev10-lite.tar.gz` next to the output directory. Counts and hashes
must agree across cameras/backgrounds/selection modes for each merge policy. Full
compares with original Full, not another reduced model. Gap metrics exclude views
without a background signal; bounded deltas require matched counts. RSS includes
loading and renderer allocation, not only merge workspace. Reuse is an implementation
change, not a verified memory reduction. Python numeric and report tests are not a
substitute for C# CoreSmoke, GPU image or live Quest evaluation.
