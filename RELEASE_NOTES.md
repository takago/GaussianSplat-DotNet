# v0.1.3 — experimental pre-release

## Changes since v0.1.0

- Shared model normalization and render quality settings; refactored Quest model loading and reference views.
- Original-coordinate reference-camera captures and Quest model camera sidecars. Prefix and static Importance sampling for PLY/SPLAT.
- Opt-in projected covariance rejection/clamping, relative sigma and center/eye-plane safeguards; separate Quest Projection panel.
- Experimental offline Screen Area, Screen Detail and Screen Balanced selection (Python/NumPy); comparison tools, validated reference reuse and resume for the view-selection experiment. Optional recorded acceptance of post-capture SIGSEGV only with validated output; not a crash fix.
- Dedicated opt-in desktop and Quest train previews. Quest preview frame loop is isolated and waits for valid eye dimensions before loading; earlier Mono ARM64 assertion was no longer observed in the developer's subsequent successful preview test. Exact JIT cause remains unknown.
- Quest preview script defaults to 50k/2σ; normal viewer defaults and XR lifecycle logic retained.

## Observed results (development builds)

Linux train, camera 0, 1959×1090, Reject 20% of short edge, radius 3σ; relative PSNR against full guarded render (1,026,282 retained of 1,026,508 records):

| Count | Importance | Screen Area | Screen Detail | Screen Balanced |
|---:|---:|---:|---:|---:|
| 25,000 | 12.63 | 18.75 | 18.48 | 18.66 |
| 50,000 | 14.67 | 21.29 | 21.17 | 21.24 |

Static Importance: 100k 17.15 dB; 300k 23.09 dB. Single view, not ground truth or an FPS benchmark. Individual CPU culling was not beneficial in the single-capture tests and remains off for live rendering. No live selection, GPU storage reduction or LOD is claimed.

Quest 2: developer confirmed train preview visible with fix1; 3σ flickered, 2σ looked smooth. No sustained FPS measurement or multi-view validation. Earlier plush test (~71 FPS at 50k) is a different scene and is not a train benchmark. Full release build/device regression is required separately. The release changes metadata, documentation and shell preview defaults, not the validated renderer or XR loop.

External scans and generated subsets/test logs are not distributed. The optional development-signed APK is ARM64. See README.md, QUEST.md, and docs/THIRD-PARTY-NOTICES.md.
