# GaussianSplat-DotNet v0.2.3

Linux・Meta Quest向けの3D Gaussian Splatting描画ライブラリ／ビューワです．Pure C#によるモデル処理とCPUソート，HLSLによる描画，StereoKitを利用します．

## 特徴

- Scene（背景）とObject（物体）を分けて管理し，同時描画できます（合計最大4個）．
- QuestではObjectを直接つまんで移動・回転・拡縮できます．パススルーにも対応します．
- PLY／SPLAT／SPZのSceneは視点依存選択（Dynamic），Objectは統合ViewerでLocalCoverageFineAdaptiveが標準です．SceneはAdaptiveRoundedRectで中央の被覆不足に応じて選択領域を調整します．予算内に収まるObjectは全数保持し，サイズ補正しません．GLBのアニメーションは自動判定します．ローカルとサーバのモデル一覧ではロード前の元Gaussian数を表示します（実描画件数とは異なります）．
- Dynamic Sceneでは視点移動の予測とDirectional先読みを利用できます．Jacobian投影とFixed HeapでCPU選別を効率化します．
- 2種類の動く魔法陣GLBを標準同梱します．生成機能やサーバ接続は不要です．

## Questで使う

.NET 10 SDKのAndroid workload，Android SDK／JDK，ADB，Quest開発者モードを用意します．

```sh
make quest-apk
make quest-install
make quest-push-scene MODEL=/path/to/train.spz
make quest-push-scene MODEL=/path/to/train.cameras.json
make quest-start
```

Questのアプリアイコンからも同じ統合Viewerが起動します．`Select Scene` で背景を選び，`Add Object` で物体を追加します．Scene名の直下からカメラ位置を切り替えられます（対応するカメラデータが必要です）．パススルーはメインパネルの最上部です．背景の変更でObjectは消えません．`No Scene` で背景だけを取り除けます．

`+ Add Object`から同梱サンプルを直接選択できます．

従来の平坦なmodels直下のファイルは通常メニューに表示されません．対応する分類フォルダへ再転送してください．既存データを自動削除する機能はありません．[詳細なQuest操作方法](QUEST.md)・[train／roomの取得](docs/SAMPLE_MODELS.md)．

## Linuxで使う

```sh
make build
./run.sh /path/to/model.spz --dynamic --max 50000 --radius 2
./run.sh --server-viewer
./run.sh samples/GLB/magic-circle.glb --controls
./run.sh samples/GLB/magic-circle-namuamidabutsu.glb --controls
```

通常のLinux起動は従来どおりです．`./run.sh --server-viewer --models /path/to/models` ではQuestと共通の統合Viewerを利用できます．

## 品質設定

QualityからFast（30,000個・60％），Balanced（50,000個・75％），High（100,000個・75％，標準）の3種類を選択できます．選択時に保存され，再起動後にモデル予算と描画解像度がまとめて反映されます．現在のモデルは変更されません．Linuxの非XR表示では解像度は100％です．Objectはロード時にFast／Balanced／High／Ultraを個別選択します．Quest 2は3万／5万／7.5万／10万個，Quest 3／3Sはその2倍です（暫定）．元Gaussian数と残り予算に応じて選択肢を絞り，小規模モデルはFull（全件）を自動選択します．GLBは全件が予算に収まる場合のみロードできます．詳細は[Object品質設定](docs/V021-OBJECT-QUALITY.md)を参照してください．

いずれもRadius 2σ，Interval 0.20秒，Directional先読み，Jacobian，Fixed Heapを使用します．旧版のFastと完全一致する保存設定は新Fast，旧Balanced／Highと完全一致する設定は新Highとして起動します．独自設定と起動引数は引き続き有効で，一致しない設定はCustomと表示します．設定ファイルを自動で上書きすることはありません．Customから標準に戻すにはQualityのHighを保存して再起動します．内部アルゴリズムの切替は通常UIから除き，ライブラリAPIや設定JSONは維持します．
先読みは頭部回転に伴う描画欠落を減らすためのもので，FPS向上を保証するものではありません．実測結果と制約は[選別技術資料](docs/V017-SELECTION.md)に記載しています．

## 開発と制約

`make release-check` で回帰検査を実行できます．[ライブラリ利用方法](docs/LIBRARY.md)・[GLBサンプル](samples/GLB/README.md)・[リリースノート](RELEASE_NOTES.md)・[内部構成](docs/V018-REFACTORING.md)．モデル間の透明合成は厳密な全体ソートではありません．パススルーに実物による遮蔽はありません．GLBのDynamic選択は未実装です．生成機能は別サービスで開発します．旧C#生成コードは[v0.2.1](https://github.com/takago/GaussianSplat-DotNet/tree/v0.2.1/samples/GaussianArt)に保存されています．外部データは同梱しません．

## SPZ v4

```sh
make spz-test
make build
./run.sh test-logs/spz-fixtures/demo.spz --dynamic --max 50000
make quest-apk
make quest-install
make quest-push-object MODEL=test-logs/spz-fixtures/demo.spz
make quest-start
```

拡張なしのSPZ v4を通常のローダーとViewerに統合しました．既定の出力はRDF座標系です．カメラJSONは変換後のモデルと同じ世界座標系のものを使用してください．SH1～4は検証・読み捨てし，描画はSH0です．旧形式・拡張付きSPZは明示的に拒否します．公式実装との比較，読み込みベンチマーク，実機確認は[技術資料](docs/V019-DEV2-SPZ.md)を参照してください．Linuxでのtrain（1,026,508件）の3回測定中央値は，SPLATが31.33 MiB・137.01 ms・ピークRSS 167.3 MiB，SPZが15.92 MiB・143.66 ms・135.3 MiBでした．Quest 2でtrain.spzの読み込み・表示を確認しました．新たなXRのFPSや読み込み時間の定量値は未取得です．[測定結果](docs/V019-RESULTS.md)・[公開前チェック](docs/V023-RELEASE-CHECK.md)．

## サーバ連携

[サーバ連携手順](docs/V020-DEV1-SERVER.md)を参照してください．Linux／Quest共通のServer models，署名検証，キャッシュ，証明書検証の接続先別設定を追加しました．`make remote-test`で専用試験を実行できます．Sceneの描画方式と既存ローカルモデルの形式は維持しています．[GaussianSplat-Server](https://github.com/takago/GaussianSplat-Server) v0.1.0と連携します．Questでサーバからのダウンロードと表示を確認済みです．高密度の静的Objectはローカルと同じAdaptive固定選別を行います．予算によって細部が失われる場合があります．

過去の開発版 v0.2.1-dev2 のObject選別比較については，[SurfaceArea実験手順](docs/V021-DEV2-OBJECT.md)を参照してください．

## GaussianArtの同梱サンプル

統合Viewer（PC・Quest）の **+ Add Object** から **Sample: Astral** または
**Sample: Nembutsu** を選択できます．2つのアニメーション付きGLBを同梱しており，
サーバや生成エンジンは不要です．

### Sceneの適応型選択

AdaptiveRoundedRectは中央被覆の推定値が十分ならWeight2の選択を維持し，不足が大きい場合に限り丸角四角へ予算を集中します．画素単位の被覆を保証する方式ではありません．Sceneは対応する同名の `*.cameras.json` を併置してください．特に生成Sceneでは初期視点が重要です．通常起動は `bash tools/quest.sh start`，比較用は `bash tools/quest.sh scene-start AdaptiveRoundedRect 100000 2 0.75` です．従来の `baseline-start`／`candidate-start` は比較実験の意味を維持します．[設計・検証と公開前チェック](docs/V023-RELEASE-CHECK.md)．
