# v0.2.3 release candidate (dev15)

Base: published v0.2.2 and dev1–dev14 experiments. No further algorithm search.

## Policy

| Viewer preset | Scene budget | XR scale |
| --- | ---: | ---: |
| Fast | 30,000 | 0.60 |
| Balanced | 50,000 | 0.75 |
| High (default) | 100,000 | 0.75 |

All use AdaptiveRoundedRect for Scenes and LocalCoverageFineAdaptive for unified Objects. Radius 2, interval 0.2 s, existing prediction/retention/fast projection. Desktop non-XR scale is 1.0. Do not increase Quest 3/3S Scene defaults without measurements. The High unified total cap leaves 25k headroom on Quest 2 (125k); Quest 3/3S retain 200k. It does not allocate unused capacity. Object device budgets and explicit overrides are unchanged.

The old exact Fast preset maps to Fast; old exact Balanced/High to High. A custom settings record is returned unchanged. Migration is in-memory only, so the settings file is not overwritten until a user saves a preset. The old `DynamicQuality` constructor, factory and serialized enum values are unchanged. Existing `candidate-start` still means Weight2 and adaptive Object; `baseline-start` means ScreenArea and SurfaceArea. For normal use choose High in Quality, save, restart.

Production tile quota helpers were moved from `SceneCoverageExperiment.cs` to `ScreenAreaSelector.TileQuota.cs` without algorithm changes. The experimental matrix and merge/scale code remain available for reproducibility. No new GPU shader or scene scale/merge default, no new UI controls, no boundary fade or shell-specific temporal hysteresis. See the dev14 design for limitations of the alpha proxy.

## Build and local regression (no push)

```sh
make build
make viewer-scene-test
make dev15-evaluation-test
bash tools/quest.sh build && bash tools/quest.sh install
bash tools/quest.sh start
```

- Check normal startup log: `scene_selection=AdaptiveRoundedRect adaptive_object=True budget=100000 radius=2.00 scale=0.75` for a fresh/High XR configuration. If custom/low quality, use Quality > High and restart. Verify legacy comparison commands still work.
- With matching camera sidecars, inspect train.splat, room.splat and UniSHARP test_room.spz on Quest. Compare the wide view, central holes and head-turn behavior with dev14 and Weight2. At 100k/75%, check FPS/P95/P99, selection latency, and PSS over several minutes; compare identical settings. Check 50k Balanced and Fast remain usable.
- Test yosi Object and small Full models; inspect load-time quality and grab/scale. Add/remove Objects alongside a Scene; verify remaining capacity and multiple model interactions.
- Verify GLB Astral/Nembutsu animation, passthrough, Scene camera navigation, relaunch, local/remote model lists, SPZ/PLY/SPLAT and trust/cache behavior. Keep TLS and signature validation unchanged.
- The reproducible PC room-A SIGSEGV from dev11 was deferred by the developer; cause not established. Do not treat failed tests as passes. Recheck final normal Viewer and document any remaining failure. No formal final APK FPS/peak memory numbers or Quest 3/3S verification yet.

## Release

Review the clean branch, commit changes, activate the pinned official SPZ reference environment (see [SPZ guide](V019-DEV2-SPZ.md)), then:

```sh
bash publish.sh --check-origin
bash publish.sh prepare
```

This verifies the v0.2.2 base ancestry, version, tracked files, release regression tests, SPZ oracle, desktop and APK build; records HEAD and SHA-256. Install and verify that exact APK. Only after all required checks and device validation:

```sh
bash publish.sh publish --with-apk --device-verified
```

No force push. Remote main must still equal the v0.2.2 base and the v0.2.3 tag/release must not exist. Never publish on a failed build.
