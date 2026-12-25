# Quest viewer — v0.1.3（実験版）

Android ARM64 / OpenXR，StereoKit 0.3.11．.NET 10 Android workload，Android SDK，JDK，ADBが必要．既定のSDK/JDKは `~/Android/Sdk` と `~/Android/jdk`．必要に応じて `ANDROID_HOME`，`JAVA_HOME`，`DOTNET` を設定する．

```sh
make quest-apk
make quest-install
make quest-start
make quest-push MODEL=/path/to/model.splat
```

APK：`dist/GaussianSplat-Viewer-v0.1.3-arm64.apk`．開発署名を維持して更新する．通常はアンインストールしない（転送済みモデルを保持するため）．モデルは `/sdcard/Android/data/jp.takago.gaussiansplat.viewer/files/models/` に転送される．ModelsのRefresh model listで選択．PLY，SPLAT，対応する自己完結GLBを使用する．

## 通常ビューワ

Models，Move，Rotation，Quality，Projectionは独立したパネル．Recenter panelsで再配置．Panels in front / Model visibleで視認性を調整する．Modelsは25k/50k/100k/300k上限とUniform/Opacity/Prefix/Importanceを選べる．Objectモードは片手・両手操作，Sceneモードは移動・スケールと参照カメラを備える．モデルと同じベース名の `.cameras.json` を転送すると参照情報を利用できる（座標系が一致する必要がある）．

ProjectionパネルはReject/Clamp，固定・相対sigma，Center/Eye guardを設定する．Legacyは新ガードを無効化．通常の起動時設定は従来のまま．

## 列車の試験用プレビュー（通常モードとは独立）

READMEの手順で `tools/view-selection.py` によりカメラ0番の部分モデルを生成し，Questを装着して正面を向いて実行する．

```sh
./tools/train-quest-preview.sh                 # 50000 / 2σ / panel off
./tools/train-quest-preview.sh 50000 2 true   # 小さな操作・FPSパネル
./tools/train-quest-preview.sh 25000 2 false
./tools/train-quest-preview.sh 50000 3 false # 比較用（負荷増加）
```

モデルとカメラを転送し，新しいXRプロセスで起動する．5万個，Reject相対20%，2σ，MSAA 1x要求，1 m/source unitがスクリプトの既定値．描画解像度が有効になるまでモデル読み込みを待つ．選択は事前計算であり，視点移動に追従して選択し直す機能はない．

```sh
make quest-log
make quest-stop
make quest-start
```

Quest 2でfix1の列車プレビューの起動と描画を確認した．3σでちらつき，2σでは滑らかという目視所見がある．FPSや温度，長時間動作，左右眼整合性は未計測．通常ビューワの全機能回帰試験，Exit→再起動，システムメニューからの復帰も確認すること．XRの一プロセス一ライフタイム対策を維持する．

## Experimental live selection (v0.1.4-dev5)

The opt-in `tools/quest.sh live-start` mode requires full `train.splat` and
`train.cameras.json`. See [the test matrix](docs/V014-DEV5.md) for exact commands,
flags, performance logs and limitations. Ordinary launches and `preview-start`
continue to use their existing modes.

## Experimental performance diagnostics (v0.1.4-dev6)

`./tools/quest.sh perf-start baseline` starts a fixed 50k reference test.
See [DEV6 test guide](docs/V014-DEV6.md) for resolution, draw/sort, shader and
live selection comparisons. `perf-start live true` enables the in-headset panel.
Verify the `DEV6` startup banner and swapchain size before comparing FPS.

## Experimental DEV7 comparison

See [DEV7](docs/V014-DEV7.md). Compare `perf-start combined`, `project75`, `cost75`, `live75` and `live75cost`; `combined60` is a lower-resolution fallback. All profiles use the existing full train.splat and camera sidecar. `DEV7` logs distinguish selection, worker preparation, XR-thread commit and view lag. The new projection and cost-aware ranking are opt-in.
