# GaussianSplat-DotNet v0.1.5

[English](README.md) | [Quest操作](QUEST.md) | [train・roomの表示](docs/SAMPLE_MODELS.md) | [カメラ形式](docs/CAMERA_FORMATS.md) | [ライブラリ組み込み](docs/LIBRARY.md)

Pure C#によるモデル処理・視点依存選択・CPUソートと，HLSL・StereoKit 0.3.11によるGaussian Splatting描画ライブラリです．Linux・Meta Questに対応し，ビューワを使わず既存のStereoKitアプリにも組み込めます．新しいネイティブ依存はありません．

## Linuxで試す

.NET 10 SDK，make，bash，Python 3，NumPy，動作するGPUドライバを用意します．

```sh
make build
./run.sh "$HOME/Downloads/train.splat" --dynamic --max 50000 --radius 2 --interval 0.2
```

trainの取得と対応カメラの配置は[サンプルモデル](docs/SAMPLE_MODELS.md)を参照してください．任意の対応SPLAT・3DGS PLYでも起動できます．通常の固定描画やGLBアニメーションは `--dynamic` を付けないビューワを利用してください．

## Questで試す

.NET 10 Android workload，Android SDK・JDK・ADBとQuest開発者モードが必要です．

```sh
make quest-apk
make quest-install
make quest-push MODEL="$HOME/Downloads/train.splat"
make quest-push MODEL=samples/ViewCheck/train.cameras.json
make quest-dynamic MODEL=train.splat COUNT=50000 RADIUS=2 SCALE=0.75
```

Sceneを選び，Camera欄を確認してLoad selected modelを押してください．モデルを指定せず `make quest-dynamic` で起動するとモデル一覧から選択できます．APKの署名を維持して更新すれば，通常はアンインストールせずに転送済みデータを保持できます．詳細は[QUEST.md](QUEST.md)．

開発候補版のQuest統合ビューワはPLY/SPLAT/GLBを同じ画面から読み込めます．AutoではモデルのGaussian数とGLBアニメーションの有無から描画方式を選択します．従来の `make quest-start` は残しています．[統合ビューワの操作と実機試験](docs/QUEST-UNIFIED-VIEWER.md)．

## ObjectとScene

- Object：手元の物体として表示．正面約45 cm，目線より約25 cm下，最大辺約30 cmを目安に配置．Questでは片手・両手のgrabが最初から有効です．
- Scene：撮影時の視点から空間を観察．対応するカメラ情報がある場合は初期視点と水平補正，撮影視点間の移動を利用できます．Overview，Save Home／Go Homeも利用できます．

標準のPLY/SPLATは撮影カメラや重力方向を保持しません．モデルとは別に対応するカメラファイルを配置します．

```text
models/
  plush.splat
  train.splat
  train.cameras.json
  room.ply
  room.cameras.json
```

INRIAのcameras.json，対応するNerfstudio/NeRF transforms JSON，COLMAPテキストを自動探索・変換できます．同じ復元結果の座標系であることが必要です．平均カメラ上方向は水平の推定であり，地面の実測法線ではありません．カメラなしのSceneは手動で視点を設定してHomeを保存できます．[対応形式と制約](docs/CAMERA_FORMATS.md)．

## 品質と性能

初期設定は5万Gaussian，2.0σ，選択要求間隔0.2秒，コスト係数1，Quest解像度75％．既存の保存設定は上書きしません．Qualityで調整，Monitorで診断できます．旧v0.1.4のtrain実験ではQuest 2で平均約53.5 app FPSを記録しましたが，これはv0.1.5の測定値ではありません．新バージョンは最終実機試験が必要です．上限は約210万入力・30万描画，実際の性能は機種やモデルによります．

## StereoKitアプリに組み込む

`GaussianSplat.StereoKit.csproj` をProjectReferenceとして追加し，対応するコンパイル済みGaussianシェーダをホストアプリのAssetsへ配置します．`DynamicGaussianSource` と `DynamicGaussianRenderer` を使用し，ホスト側のフレームループでUpdate・Drawを呼びます．SK.Initialize／Shutdownはホスト側の責任です．[APIと最小サンプル](docs/LIBRARY.md)を参照してください．

## 外部モデルの利用条件

アプリ内ダウンロードはありません．外部モデルはPCで利用条件を確認して取得し，Questへ転送してください．本ライブラリはMITですが，外部モデルにそのライセンスを適用するものではありません．[train・roomの出典，ライセンス上の注意，取得と起動方法](docs/SAMPLE_MODELS.md)．
