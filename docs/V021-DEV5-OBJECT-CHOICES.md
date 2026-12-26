# v0.2.1-dev5 — source-sized Object choices

Object picker choices now use local source metadata (also for downloaded server models), the device profile, remaining aggregate reservation and optional explicit launch budget. Scene quality and rendering algorithms are unchanged.

| Source count | Quest 2 choices (100k remaining) |
|---:|---|
| 5,000 | Full 5,000 (automatic; no quality button) |
| 42,000 | Fast 30,000 / Full 42,000 |
| 82,000 | Fast 30,000 / Balanced 50,000 / High 75,000 / Full 82,000 |
| 1,048,576 | Fast 30,000 / Balanced 50,000 / High 75,000 / Ultra 100,000 |

Quest 3/3S use the existing doubled presets. Full requires the source count to fit both the remaining reservation and the maximum offered per-model budget (Ultra, or a larger explicit Custom). Presets at or above the source count are replaced by Full. If the remaining reservation falls between presets and Full cannot fit, Available offers that capped count without duplicating another choice. No load is allowed at zero remaining capacity or at the existing model limit. A single choice is shown as a label only, not a button; Add Object remains the explicit load action. Default preference is Balanced, or the existing explicit Custom; if not offered, select the greatest offered budget no larger than the preference (or the smallest option). Exact Custom budgets remain supported without duplicate buttons.

Pending local metadata shows a reading status before enabling Add Object. An unknown count after inspection falls back to budget choices. Downloaded files are inspected locally, not sized from an untrusted manifest. GLB never offers decimation choices: only Full, if the known count fits, or a bounded all-or-error load for unknown count. Loader validation remains authoritative. A Full request is rejected if the loaded source count exceeds its budget (e.g. changed file); refresh to retry. Filtering can reduce the retained count below source count. Explicit developer selection experiments still override normal selection.

`make viewer-scene-test` adds exact and matrix cases for choices and default resolution. On Quest check small GLB/PLY/SPZ, large SPZ, exhausted/partial remaining budget, and a downloaded Object. Inspect `ObjectLoad` for preset and budget. No changes to SurfaceArea, global quality, Scene, signatures, TLS, or GPU code.
