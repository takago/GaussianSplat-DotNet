# Quest viewer — v0.1.5 / unified viewer development candidate

## 汎用動的ビューワ（統合版）

開発候補版では `make quest-dynamic` でPLY/SPLAT/GLBを選択できます．Autoは小規模PLY/SPLATをFixed，大規模をDynamic，GLBを静止またはAnimatedとして扱います．従来の通常ビューワは `make quest-start` で起動できます．[統合ビューワの制約と検証手順](docs/QUEST-UNIFIED-VIEWER.md)．

```sh
make quest-apk
make quest-install
make quest-push MODEL=~/Downloads/train.splat
make quest-push MODEL=samples/ViewCheck/train.cameras.json
make quest-dynamic MODEL=train.splat
# モデル選択画面から開始
make quest-dynamic
# 起動時の上書き（省略時は保存済み設定）
make quest-dynamic MODEL=train.splat COUNT=50000 RADIUS=2 SCALE=0.75
make quest-log
```

任意の対応SPLAT・3DGS PLYに使用可能．選択はv0.1.4のScreen Areaに統一．カメラJSONがあれば撮影時の内部パラメータと移動先に使用し，なければ頭部姿勢・近似90度垂直FOV・描画寸法から内部パラメータを作る．`CAMERA` 指定は廃止．左右眼の通常描画は維持．近似FOVでの画質・性能は未検証．ModelsでモデルとObject/Sceneを選び，Load selected modelで読み込む．Navigation / transformまたはObject controlで移動・回転・拡縮（Objectモードでは片手・両手grabが既定で有効），Qualityで品質調整・保存・読込．GPU容量を超える予算は起動時のCOUNTで指定する．解像度の変更も再起動時に反映．通常のQuest起動・終了処理とv0.1.4比較用 `quest-live` は維持．v0.1.5の定量性能は未測定．[実機チェック](docs/V015-RELEASE-CHECK.md)を参照．


Android ARM64 / OpenXR，StereoKit 0.3.11．.NET 10 Android workload，Android SDK，JDK，ADBが必要．既定のSDK/JDKは `~/Android/Sdk` と `~/Android/jdk`．必要に応じて `ANDROID_HOME`，`JAVA_HOME`，`DOTNET` を設定する．

### 任意の初期視点（参照カメラ）

```sh
make quest-push MODEL=samples/ViewCheck/train.cameras.json
make quest-dynamic MODEL=train.splat
```

モデルと同名の `.cameras.json` があればSceneを初期候補とし，Load selected modelで最初の撮影視点へ配置する（Sceneモード，1 m/source unit）．保存済みHomeがあれば優先する．`Return to camera` で現在の参照視点へ戻る．Navigation / transform の `Previous view` / `Next view` / `First view` で撮影位置を選択できる．参照カメラ付きSceneでは現在の頭部姿勢と参照カメラの焦点距離を用いて選択する．初期配置・撮影視点への復帰では全撮影カメラの平均上方向をXRの+Yに合わせ，頭のピッチ・ロールは無視する．これは重力の推定であり，実際の地面が水平になる保証はない．必要に応じてNavigation / transformのPitch / Rollで1度単位の微調整を行う．JSONは必須ではなく，モデル座標に対応する場合だけ利用する．Linuxではモデルと同じディレクトリに配置する．`--flip-y` のモデルでは参照配置を行わない．

### 基本操作

- Object：正面約45 cm・目線下約25 cm・最大辺約30 cmを目安に配置．Hand grabはON．Bring to handで初期配置に戻る．
- Scene：撮影位置で水平補正．Overviewで一時的に縮小表示し，Return from overviewで元の配置へ戻る．
- Save Home / Go Home：モデル・モード別に配置・角度・スケールを保存・復元．再起動時も頭部の水平向きを基準に復元．
- Quality：Intervalの新規既定値は0.2秒．保存済み設定は上書きしない．Advancedで詳細設定．Monitorで性能とカメラ診断．
- カメラ自動探索・変換の詳細と制約は [カメラ形式ガイド](docs/CAMERA_FORMATS.md) を参照．汎用ファイル名はモデルとの対応を確認してから読み込む．

### train・roomを表示する

[サンプルモデルガイド](docs/SAMPLE_MODELS.md) の取得手順を確認する．モデルと撮影カメラ情報の利用条件は本ライブラリのMITライセンスとは独立している．

```sh
make quest-push MODEL="$HOME/Downloads/train.splat"
make quest-push MODEL=samples/ViewCheck/train.cameras.json
make quest-dynamic MODEL=train.splat COUNT=50000 RADIUS=2 SCALE=0.75
# room（7,000 iteration版のPLYと対応するカメラJSON）
make quest-push MODEL="$HOME/Downloads/room.ply"
make quest-push MODEL="$HOME/Downloads/room.cameras.json"
make quest-dynamic MODEL=room.ply COUNT=50000 RADIUS=2 SCALE=0.75
```

ヘッドセットでSceneを選択し，Camera欄で正しいJSONを確認してLoad selected modelを押す．初回の撮影視点を試す際はRestore HomeをOFFにする．QualityでIntervalを0.20 sに設定する．既存設定があれば新規既定値より優先される．

通常のPLY/SPLATには撮影カメラ姿勢・重力・実寸スケールは含まれない．同名のカメラJSONは別途転送する．その他のJSONやCOLMAPテキストの転送方法は[カメラ形式ガイド](docs/CAMERA_FORMATS.md)を参照．ビューワのアプリ内ダウンロード機能は廃止した．以前取得済みのファイルは削除しない．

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

[サンプルモデルガイド](docs/SAMPLE_MODELS.md) の外部モデル取得手順に従い，元の `train.splat` と対応するカメラ情報を転送する．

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
