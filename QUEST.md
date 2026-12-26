# Quest Viewer v0.2.0

## Installation / 導入

Use .NET 10 with the Android workload, Android SDK/JDK, ADB and Quest developer mode. `ANDROID_HOME` / `JAVA_HOME` can override the defaults `$HOME/Android/Sdk` / `$HOME/Android/jdk`. Build and install using the same signing key as the installed app; do not uninstall unless necessary (app data may be lost).

```sh
make quest-apk
make quest-install
make quest-push-scene MODEL=/path/to/room.ply
make quest-push-scene MODEL=/path/to/room.cameras.json
make quest-push-object MODEL=/path/to/object.glb
make quest-start
```

APK: `dist/GaussianSplat-Viewer-v0.2.0-arm64.apk`. The app icon starts the unified viewer, too.

## Main panel / メインパネル

- Passthrough: VR/MR切替．パネル縮小中も操作可能．対応しない環境ではVRのまま使用できます．Quest 2の実景はモノクロです．
- Select Scene: 背景を1つ選択／置換．No Sceneで背景のみを除去．
- Background camera controls: Scene名の下にカメラ番号と切替操作が表示されます．Previous/Next，First view，Return to camera（カメラ数により表示が異なります）．Objectの選択や配置を維持します．
- Add Object: 物体の追加．名前を選択するか直接つまんで操作します．両手で拡縮できます．Hide/Show，個別アニメーション操作を利用できます．
- Transform: 選択モデルの位置・姿勢・拡縮・Home設定．Quality: アプリ全体の品質プリセット．Monitor: 性能情報．
- Minimize panel: 詳細パネルを閉じ，パススルーと展開操作だけを残します．

Scene/objects folders are distinct: `models/scenes/` and `models/objects/`. PLY/SPLAT/extension-free SPZ v4/GLB are supported in either; camera sidecars stay next to their matching scene. Flat files are intentionally absent from normal menus. `make quest-push` is reserved for explicit legacy/benchmark paths. No automatic deletion or migration. Use [sample downloads](docs/SAMPLE_MODELS.md).

## Settings and limits

| Preset | Per-model budget | XR resolution | Initial total cap |
| --- | ---: | ---: | ---: |
| Fast | 30,000 | 60% | 75,000 |
| Balanced (default) | 50,000 | 70% | 75,000 |
| High | 75,000 | 100% | 100,000 |

Quality is global. Select a preset to save it, then exit and restart the viewer. Active settings and current scene are unchanged before restart; unsaved scene placement is lost on restart. Old JSON and explicit launch overrides retain precedence (Custom if not matching a preset). More capacity options expands the existing session-only total cap adjustment up to 300,000. Four instances maximum. High may be slow on Quest 2; choose Balanced or Fast if needed. A replacement can temporarily retain old and new resources; insufficient budgets or memory can prevent a load. GLB supports uncompressed Gaussian attributes/SH0 and node animation; no view-dependent GLB selection. Transparency is sorted per instance, not globally. Real-world occlusion and complete scene persistence are not implemented.

## Dynamic selection / 動的選別

3種類のプリセットはRadius 2σ，Interval 0.20秒，Directional / Jacobian / Fixed，Selection profile OFFで共通です．従来方式は設定JSON・ライブラリAPI・回帰試験で引き続き利用できます．Directionalは頭部回転の予測による近似であり，予測が外れることもあります．

`make quest-log` reports FPS and per-request `PrefetchSelection`; use `current_version=True` when comparing settings. Details: [selection design](docs/V017-SELECTION.md).

## Commands

```sh
make quest-start
make quest-dynamic MODEL=train.splat COUNT=50000 RADIUS=2 SCALE=0.7
make quest-legacy
make quest-log
make quest-stop
```

Explicit launches stop the previous process; unsaved placement is lost. Legacy performance tests (`make quest-live`) use the flat model directory and old benchmark route. See [startup details](docs/QUEST-STARTUP.md), [Scene/Object policy](docs/QUEST-SCENE-OBJECT.md), [passthrough](docs/QUEST-PASSTHROUGH.md), [camera formats](docs/CAMERA_FORMATS.md). Older dev-stage documents are historical; this page describes the current UI.

## SPZ v4 check

```sh
make spz-test
make quest-push-object MODEL=test-logs/spz-fixtures/demo.spz
make quest-push-scene MODEL=/path/to/room.spz
make quest-push-scene MODEL=/path/to/room.cameras.json
make quest-start
```

`Add Object` / `Select Scene` で選択します．SPZはRDFへデコードされるため，カメラ情報も同一世界座標である必要があります．旧形式と拡張付きSPZは対象外です．[試験手順](docs/V019-DEV2-SPZ.md)．

## Remote models

See [server integration](docs/V020-DEV1-SERVER.md). Import a profile with `make quest-servers CONFIG=/path/to/servers.json`; select Server models from Select Scene or Add Object. Only import a trusted public signing key. Keep TLS verification on except in deliberate development settings. Static high-density Objects retain the existing Fixed uniform sampling; sparse appearance is a known quality limitation, not a new network decoding mode.
