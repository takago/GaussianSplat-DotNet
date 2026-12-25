# Quest viewer — v0.1.5（開発候補版）

## 汎用動的ビューワ（新規）

```sh
make quest-apk
make quest-install
make quest-push MODEL=~/Downloads/train.splat
make quest-dynamic MODEL=train.splat
# モデル選択画面から開始
make quest-dynamic
# 従来Screen Area（既定）以外の比較モード
make quest-dynamic MODEL=train.splat CAMERA=stereo
# 明示的に近似カメラを使う場合
make quest-dynamic MODEL=train.splat CAMERA=head
# 起動時の上書き（省略時は保存済み設定）
make quest-dynamic MODEL=train.splat COUNT=50000 RADIUS=2 SCALE=0.75
make quest-log
```

任意の対応SPLAT・3DGS PLYに使用可能．カメラJSONは不要．Questの既定 `CAMERA=reference` は対応JSONがあればv0.1.4のScreen Area選択を使用し，なければhead近似を使用する．head/stereoは比較用．`Camera: OpenXR stereo` は左右眼取得に成功した場合，`Head approximation` は近似時．前者の描画との座標・時刻の一致は実機で要検証．Modelsで別モデル，ModeでObject/Scene，Move / rotateで移動・回転・拡縮（Objectモードでは片手・両手grabも利用可能），Qualityで品質調整・保存・読込．GPU容量を超える予算は起動時のCOUNTで指定する．解像度の変更も再起動時に反映．通常のQuest起動・終了処理とv0.1.4比較用 `quest-live` は維持．新エンジンの性能は未測定．[実機チェック](docs/V015-RELEASE-CHECK.md)を参照．


Android ARM64 / OpenXR，StereoKit 0.3.11．.NET 10 Android workload，Android SDK，JDK，ADBが必要．既定のSDK/JDKは `~/Android/Sdk` と `~/Android/jdk`．必要に応じて `ANDROID_HOME`，`JAVA_HOME`，`DOTNET` を設定する．

### 任意の初期視点（参照カメラ）

```sh
make quest-push MODEL=samples/ViewCheck/train.cameras.json
make quest-dynamic MODEL=train.splat
```

モデルと同名の `.cameras.json` があれば，読み込み後に最初の撮影視点へ自動配置する（Sceneモード，1 m/source unit）．`Return to camera` で現在の参照視点へ戻る．Move / rotate の `Previous view` / `Next view` / `First view` で撮影位置を選択できる．既定のreference方式では現在の頭部姿勢と参照カメラの焦点距離を用いて選択する．Move / rotate の `View roll -90` / `View roll +90` は頭部位置を支点にSceneを回転し，位置を失わずに傾きを補正する．JSONは必須ではなく，モデル座標に対応する場合だけ利用する．Linuxではモデルと同じディレクトリに配置する．`--flip-y` のモデルでは参照配置を行わない．

## 通常ビューワ

```sh
make quest-apk
make quest-install
make quest-push MODEL=/path/to/model.splat
make quest-start
```

APK：`dist/GaussianSplat-Viewer-v0.1.5-arm64.apk`．アプリIDは `jp.takago.gaussiansplat.viewer`．開発署名を維持して更新する．通常はアンインストールしない（転送済みモデルを保持するため）．モデルは `/sdcard/Android/data/jp.takago.gaussiansplat.viewer/files/models/` に転送される．ModelsのRefresh model listで選択．PLY，SPLAT，対応する自己完結GLBを使用する．

Models，Move，Rotation，Quality，Projectionは独立したパネル．Recenter panelsで再配置．Panels in front / Model visibleで視認性を調整する．Modelsは25k/50k/100k/300k上限とUniform/Opacity/Prefix/Importanceを選べる．Objectモードは片手・両手操作，Sceneモードは移動・スケールと参照カメラを備える．モデルと同じベース名の `.cameras.json` を転送すると参照情報を利用できる（座標系が一致する必要がある）．ProjectionパネルはReject/Clamp，固定・相対sigma，Center/Eye guardを設定する．Legacyは新ガードを無効化．通常の起動時設定は従来のまま．

## 動的Gaussian選択（train専用実験モード）

[README](README.md) の外部モデル取得手順に従い，元の `train.splat` と対応するカメラ情報を転送する．

```sh
./tools/quest.sh push ~/Downloads/train.splat
./tools/quest.sh push samples/ViewCheck/train.cameras.json
make quest-live
# 小さな診断・操作パネル付き：
./tools/quest.sh perf-start recommended true
```

推奨は50,000 Gaussian，2.0σ，解像度75%，コスト係数1，要求周期500 ms，安定化あり，静的高速シェーダとtight boundsあり，空間グリッドなし，代替投影なし．`recommended` は検証した `live75cost` の別名．パネルなしを標準とし，パネルによる視界遮蔽と負荷を避ける．モデルはCPUに保持し，視点に応じて選択したセットをGPUに反映する．初期座標変換は描画と選択で整合させる．参照カメラの内部パラメータを使用しており，実際の左右眼投影に基づく選択ではない．素早い頭部移動には遅れがある．任意のモデルに対応する一般ライブLODではない．

### 比較・診断

| プロファイル | 用途 |
|---|---|
| recommended / live75cost | 推奨実験設定 |
| live75 / live | 従来Screen Area・動的選択 |
| combined | 75%・固定選択・比較基準 |
| baseline | 100%・固定選択・従来シェーダ |
| empty / frozen | 描画停止／ソート固定（診断専用） |
| scale60 / combined60 | 60%解像度の比較用（標準ではない） |
| project75 | 代替投影計算（個別性能未検証） |
| cost75 / cost75strong | 固定選択のコスト係数比較（1 / 4） |

```sh
./tools/quest.sh perf-start live75
make quest-log
make quest-stop
make quest-start
```

起動ログの `v0.1.4`，`display`，`cost_penalty` と `update` を確認する．解像度は起動時のみ変更．パネルではDraw，Live selection，Sort，Budget，Radius，Tight bounds，Static shader，Fast projection，Cost penalty，Select intervalを変更できる．ソート固定は画質を保証しない．`select_ms` は選択・モデル準備，`prepare_ms` はワーカーの転送データ準備，`commit_ms` はXRスレッドの反映時間．`draw_cpu_ms` はGPU時間ではない．`request_age_ms` と `view_error_deg` は追従性の参考値．区間FPSはアプリループの計測でありコンポジタFPSではない．

## 固定参照プレビュー（従来モード）

対応する部分モデルを [実験ガイド](docs/VIEW-SELECTION-EXPERIMENT.md) の手順で生成後，実行する．

```sh
./tools/train-quest-preview.sh 50000 2 false
```

この固定プレビューではGaussianセットは視点に追従しない．専用描画ループと有効な描画解像度を待つ処理は維持している．通常モードとの切替には新しいXRプロセスを使う．

## 検証と制約

Quest 2の開発試験で動的選択・座標変換・推奨プロファイルを目視確認した．約53.5 app FPS（11区間平均），最大区間64 FPS．72 FPS持続，長時間・温度・一般モデルの回帰試験，複数視点の定量画質は未確認．空間グリッドはPCで逆効果だったため標準無効．詳しくは [測定結果](docs/V014-RESULTS.md) と [リリース前チェック](docs/V014-RELEASE-CHECK.md)．
