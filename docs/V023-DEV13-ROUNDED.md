# v0.2.3-dev13 Rounded-Rectangle Scene Selection

This patch adds `RoundedRect` / `ProgressiveRoundedRect` as a live Scene selection mode.

## Goal

Prefer a continuous central view over sparse full-frame coverage. The selector chooses
the smallest rounded-rectangle tile region that contains enough eligible current-view
candidates for the budget, then runs the existing weighted tile fair-share selection
inside that region only.

- Continuous region: expand from the center outwards.
- Rounded corners: less abrupt than a hard rectangle.
- Same Jacobian projection, hysteresis, prediction and async upload path as dev12.

## Quest test

```bash
bash tools/quest.sh scene-start RoundedRect 50000 2 0.75
bash tools/quest.sh scene-start RoundedRect 100000 2 0.75
```

## Notes

- The rounded-rectangle mask uses 12 progressive shells on the existing 32x20 tile grid.
- Full-screen coverage is still possible when the budget is high enough.
- No shader changes are included in this patch.
