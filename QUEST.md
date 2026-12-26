# Quest Viewer v0.1.7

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

APK: `dist/GaussianSplat-Viewer-v0.1.7-arm64.apk`. The app icon starts the unified viewer, too.

## Main panel / メインパネル

- Passthrough: VR/MR切替．パネル縮小中も操作可能．対応しない環境ではVRのまま使用できます．Quest 2の実景はモノクロです．
- Select Scene: 背景を1つ選択／置換．No Sceneで背景のみを除去．
- Background camera controls: Scene名の下にカメラ番号と切替操作が表示されます．Previous/Next，First view，Return to camera（カメラ数により表示が異なります）．Objectの選択や配置を維持します．
- Add Object: 物体の追加．名前を選択するか直接つまんで操作します．両手で拡縮できます．Hide/Show，個別アニメーション操作を利用できます．
- Transform: 選択モデルの位置・姿勢・拡縮・Home設定．Quality: 個別の品質．Settings: 合計予算・次回起動時の解像度．Monitor: 性能情報．
- Minimize panel: 詳細パネルを閉じ，パススルーと展開操作だけを残します．

Scene/objects folders are distinct: `models/scenes/` and `models/objects/`. PLY/SPLAT/GLB are supported in either; camera sidecars stay next to their matching scene. Flat files are intentionally absent from normal menus. `make quest-push` is reserved for explicit legacy/benchmark paths. No automatic deletion or migration. Use [sample downloads](docs/SAMPLE_MODELS.md).

## Settings and limits

Fresh defaults: 50,000 budget, radius 2σ, interval 0.20 s, render scale 0.70, aggregate cap 75,000 or startup budget if higher. Fresh dynamic Viewer presets also enable Directional prefetch, Jacobian and Fixed Heap. Saved presets override defaults; explicit command-line values override both. Changes to render scale require restart. Up to four instances including the background. A replacement can temporarily retain old and new resources; insufficient budgets or memory can prevent a load. GLB supports uncompressed Gaussian attributes/SH0 and node animation; no view-dependent GLB selection. Transparency is sorted per instance, not globally. Real-world occlusion and complete scene persistence are not implemented.

## Dynamic selection / 動的選別

QualityでPrefetchを切り替え，AdvancedでMethod（Directional / Dual camera），Kernel（Legacy / Fast / Jacobian），Heap（Standard / Fixed）を変更できます．推奨はDirectional / Jacobian / Fixed，Selection profile OFFです．既存設定から移行するにはReset quality → Save settings．新しいモデルにも保存した設定が適用されます．Directionalは頭部の回転を予測する近似であり，移動やロールのみの先読みにはDual cameraを使用できます．予測が外れることもあります．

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
