# v0.2.3-dev14 AdaptiveRoundedRect (experimental)

Compared with dev13's unconditional RoundedRect, keep the full-view Weight2
selection whenever the central view is adequately covered or contraction does not
produce a substantial improvement. Keep the launcher defaults unchanged.

The selected current-view IDs are reprojected into a 64x40 normalized grid; only
its central 32x20 cells are evaluated. A smoothed projected covariance and
opacity-weighted Gaussian alpha estimate accumulate transmittance. The deficit
is the mean shortfall below alpha 0.85 (0 is best). This is a CPU proxy for
central alpha coverage, not a reference-image error or a GPU pixel measurement.
It cannot distinguish transparent space from unwanted holes. Sub-grid averaging,
shader variance/guard differences and stereo projection may affect accuracy.

- Weight2 first. Deficit <= 0.08: return its identical selected IDs.
- Otherwise compare RoundedWide (dev13 minimum shell + two shells, capped at
  full view). Accept a candidate only if deficit improves by at least 0.04
  AND by at least 20% of the incumbent deficit.
- If still inadequate, compare dev13 RoundedTight using the same improvement
  rule. Wider wins ties. At most three coverage evaluations. There is no
  additional projection scan of the full source; selection uses existing pooled
  candidates and the existing independent prefetch reserve.
- Full saturation retains all candidates without evaluation. No shader/UI changes.
- The existing ID retention and prefetch remain; no separate temporal shell
  hysteresis or edge fade is implemented. A soft proxy does not guarantee no holes.

## Quest

The dev13 compile fix (`int[] AllocateRoundedRect`) must already be present.

```bash
make build && bash tools/quest.sh build && bash tools/quest.sh install
bash tools/quest.sh scene-start AdaptiveRoundedRect 50000 2 0.75
bash tools/quest.sh scene-start AdaptiveRoundedRect 100000 2 0.75
```

Compare against `Weight2`, `CenterFirst90`, and `RoundedRect` with the same
budget and camera JSON. The `AdaptiveCoverage` log includes decision,
baseline_deficit, selected_deficit, evaluations, select_ms and current_version.
Use `bash tools/quest.sh log | tee ...` and move the head to trigger new requests.
Verify train/room.splat preserve the wide view, test_room improves central
continuity, and selection time / frame latency are acceptable. The threshold
values are experimental and require real-device validation.

## PC

```bash
python3 tools/dev13-evaluate.py \
  --test-room ~/Downloads/test_room.spz \
  --test-room-cameras ~/Downloads/test_room.cameras.json \
  --real-room ~/Downloads/room.splat \
  --train ~/Downloads/train.splat \
  --modes LiveWeight2 LiveCenterFirst90 LiveRoundedRect LiveAdaptiveRoundedRect \
  --counts 50000 100000 --out test-logs/v023-dev14 --no-build
```

Use `--real-room-cameras` for a known room pose; the existing default is a guessed
origin and cannot establish a visual regression until checked. Optionally add
`--live-modes Weight2 AdaptiveRoundedRect` to measure live timing.
