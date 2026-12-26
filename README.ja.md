# GaussianSplat-DotNet v0.1.8

Linux・Meta Quest向けの3D Gaussian Splatting描画ライブラリ／ビューワです．Pure C#によるモデル処理とCPUソート，HLSLによる描画，StereoKitを利用します．

## 特徴

- Scene（背景）とObject（物体）を分けて管理し，同時描画できます（合計最大4個）．
- QuestではObjectを直接つまんで移動・回転・拡縮できます．パススルーにも対応します．
- PLY／SPLATのSceneは視点依存選択（Dynamic），ObjectはFixedが標準です．GLBのアニメーションは自動判定します．
- Dynamic Sceneでは視点移動の予測とDirectional先読みを利用できます．Jacobian投影とFixed HeapでCPU選別を効率化します．
- GaussianArtでは2種類の動く魔法陣を生成できます．

## Questで使う

.NET 10 SDKのAndroid workload，Android SDK／JDK，ADB，Quest開発者モードを用意します．

```sh
make quest-apk
make quest-install
make quest-push-scene MODEL=/path/to/train.splat
make quest-push-scene MODEL=/path/to/train.cameras.json
make quest-start
```

Questのアプリアイコンからも同じ統合Viewerが起動します．`Select Scene` で背景を選び，`Add Object` で物体を追加します．Scene名の直下からカメラ位置を切り替えられます（対応するカメラデータが必要です）．パススルーはメインパネルの最上部です．背景の変更でObjectは消えません．`No Scene` で背景だけを取り除けます．

```sh
make gaussianart-generate
make gaussianart-sample2
make quest-push-object MODEL=samples/GaussianArt/output/magic-circle.glb
make quest-push-object MODEL=samples/GaussianArt/output/magic-circle-namuamidabutsu.glb
```

従来の平坦なmodels直下のファイルは通常メニューに表示されません．対応する分類フォルダへ再転送してください．既存データを自動削除する機能はありません．[詳細なQuest操作方法](QUEST.md)・[train／roomの取得](docs/SAMPLE_MODELS.md)．

## Linuxで使う

```sh
make build
./run.sh /path/to/model.splat --dynamic --max 50000 --radius 2
make gaussianart-demo
make gaussianart-demo2
```

Linux側は従来のViewerです．Dynamic Viewerでは同じ品質プリセットを利用できますが，Questの統合Scene／Object UIは含まれません．

## 品質設定

QualityからFast（30,000個・60％），Balanced（50,000個・70％，推奨），High（75,000個・100％，Quest 2では重くなる場合あり）の3種類を選択できます．選択時に保存され，再起動後にモデル予算と描画解像度がまとめて反映されます．現在のモデルは変更されません．Linuxの非XR表示では解像度は100％です．

いずれもRadius 2σ，Interval 0.20秒，Directional先読み，Jacobian，Fixed Heapを使用します．既存設定と起動引数は引き続き有効で，一致しない設定はCustomと表示します．内部アルゴリズムの切替は通常UIから除き，ライブラリAPIや設定JSONは維持します．
先読みは頭部回転に伴う描画欠落を減らすためのもので，FPS向上を保証するものではありません．実測結果と制約は[選別技術資料](docs/V017-SELECTION.md)に記載しています．

## 開発と制約

`make release-check` で回帰検査を実行できます．[ライブラリ利用方法](docs/LIBRARY.md)・[GaussianArt](samples/GaussianArt/README.md)・[リリースノート](RELEASE_NOTES.md)・[内部構成](docs/V018-REFACTORING.md)．モデル間の透明合成は厳密な全体ソートではありません．パススルーに実物による遮蔽はありません．GLBのDynamic選択，SPZ対応，LLM／SVGによる自動生成は未実装です．外部データは同梱しません．

### 開発候補：SPZ v4（dev1）

`GaussianLoader.ReadSpz(Stream, ...)` によるCPU側の試験実装を追加．拡張なしのv4，SH0描画属性のみ．Viewer・ファイル名指定での読み込みには未統合．`make spz-test` と[技術資料](docs/V019-DEV1-SPZ.md)を参照．C#ビルド・実行・実機検証は未完了．
