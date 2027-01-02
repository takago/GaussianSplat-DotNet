# GaussianSplat-DotNet v0.3.5

**GSdnt** はv0.3.4からのUnityメニューおよびC# API名です．旧シーン・APIとの互換性は設けません．新規Unityプロジェクトで利用してください．リポジトリ名とUPM IDは変更しません．

StereoKit（Linux・Meta Quest）とUnity 6 URP（PC）に対応する3D Gaussian Splatting描画ライブラリです．Pure C#のモデル処理・CPUソート・Object選別・GLBアニメーション・Hub通信を共有し，描画バックエンドは独立しています．

[English](README.md) | [従来版Quest APK](https://github.com/takago/GaussianSplat-DotNet/releases/download/v0.2.13/GaussianSplat-Viewer-v0.2.13-arm64.apk) | [リリース情報](https://github.com/takago/GaussianSplat-DotNet/releases/tag/v0.3.5) | [ライブラリ利用方法](docs/LIBRARY.md)


## v0.3.5の新機能

v0.3.5では，ContentManagerとContent／InstanceのAPIに統一し，8種類のLLMツール名を整理しました．UnityメニューのSamplesとDemosを分離します．従来のPlay前の接続設定，テキスト・音声デモシーンの自動構築も維持します．v0.3.2のSony SDKなしでのSRDサンプルインポートも維持します．v0.3.1で導入したContent APIとUnity音声連携の共通UPMを維持します．LLM，Function Calling，音声，GUI，魔法陣演出は任意です．Hub v0.7.10以降のREST APIを利用します．

| サンプル | 対象 | リリース準備前の確認状況 |
|---|---|---|
| [StereoKit.AIWorld](samples/StereoKit.AIWorld/README.md) | Linux PC | 基本動作・音声対話をVoiceEngine 0.4.0で確認済み．0.4.1での回帰試験は公開条件 |
| [Unity.AIWorld](samples/Unity.AIWorld/API.ja.md) | Unity 6 URP PC | 音声以外のソース導入版を確認 |
| [Unity.SRD](samples/Unity.SRD/README.md) | Sony SRD・Windows | 実験用・実機未検証 |

Unity音声は今回のUPMで受入試験が必要で，SRDの立体描画は実機未検証です．ContentデモのQuest APK化は未完了であり，既存Quest Viewerとは区別します．UPMはContent APIと音声連携，SRDサンプルを収録します．SRDサンプルはSDKなしでもインポート可能で，Sony SDK導入後にのみ `GAUSSIANSPLAT_SRD` を有効にします．VoiceEngine 0.4.1を先に導入してください．Unity音声の動作確認はv0.3.5の公開条件とし，SRD実機は別途検証します．[導入手順](samples/Unity.AIWorld/DEV16.ja.md)と[公開チェックリスト](docs/V035-RELEASE-CHECK.md)を参照してください．

**旧版から更新する場合：** インポート済みの旧SRDサンプルを削除するかAssets外へ退避し，v0.3.5から再Importしてください．その他のサンプルも旧版との重複を避けてください．UPM更新だけではコピー済みサンプルは更新されません．


## 開発者向けC#サンプル

Viewerはライブラリの総合応用例です．[C#サンプル集](samples/README.md)にはローカルモデル，アニメーション，Hub取得，TextTo3D，ImageTo3Dを用意しています．.NET版は `make samples-build` でビルドできます．Unity向けには.NET Standard 2.1の互換アセンブリを構築します．

| 機能 | StereoKit | Unity 6 URP |
|---|---|---|
| PLY／SPLAT／SPZ v4 Object | 対応 | 対応 |
| GLBノードアニメーション | 対応 | 対応 |
| Adaptive Object選択 | 対応 | 対応 |
| Scene動的選択・予測先読み | 対応 | 将来対応 |
| Hub取得・生成 | PCサンプル・Viewer取得 | PCのObjectサンプル |
| Quest | 既存Viewer APK | 未検証 |

## Unityで使う

Unity 6のUniversal 3D（URP）プロジェクトを作成します．Package Managerの「＋」から「Install package from git URL」を選び，次のURLを順に1件ずつ入力します．

```text
https://github.com/takago/VoiceEngine-DotNet.git#upm-v0.4.1
https://github.com/takago/GaussianSplat-DotNet.git#upm-v0.3.5
```

Content操作では **GSdnt > Connection Settings** からPlay前にHub・LLMまたはRealtimeの設定を保存し，**GSdnt > Demos > Text Interaction** または **Voice Interaction** を選択します．この2つのデモはExamplesのImport不要です．Play後にStart voiceを押すと音声を開始します．その他のデモにはExamplesをImportします．音声を使わない場合もVoiceEngineのUPMは必要ですが，接続やマイク起動は行いません．Hubを使う場合は **GSdnt > Hub Settings** からHTTPS URL・APIキーを登録し，接続テストと保存を行います．環境変数は不要です．tgzやローカルビルドも利用できます（[Unity導入ガイド](docs/UNITY.md)）．`GSdnt > Samples > Robot animation` を選択してPlayします．同じメニューにContent Retrieval，Text to 3D，Image to 3Dもあります．名称変更後は新規プロジェクトで試験し，ソース導入版とUPMを混在させないでください．

```csharp
using GSdnt;
// Unityのメインスレッド上のasyncメソッド内で実行
var model = await Player.CreateAsync(path, gaussianShader);
await model.LoadAsync(otherPath);
```

SPZ／PLY／SPLATや対応GLBを読み込み，通常のGameObjectとして操作できます．`Destroy(model.gameObject)` で削除します．[Unity組み込みガイド](docs/UNITY.md)に完全なC#例・設定・制約を記載しています．生成は[GaussianSplat-Hub](https://github.com/takago/GaussianSplat-Hub) v0.7.10以降を経由し，マニフェスト・ハッシュ・モデル形式検査後に描画します．Unity版はPCが対象で，Quest・IL2CPP・多視点型ディスプレイは未検証です．

## 既存Unityアプリケーションへの組み込み

新規URPプロジェクトにUPMを導入し，GameObjectに `ContentManager` を追加してGaussian Shaderを設定します．Hub設定にはPlay前のContent接続設定画面，またはAwakeでの `ContentSettings` を利用します．`GameObject > GSdnt > Content Manager` から既存シーンに追加することもできます．`IsReady` を確認し，メインスレッドのasyncメソッドから呼び出します．

```csharp
var cat = await world.GenerateAndPlaceAsync("Cat", "かわいい白猫",
    new Vector3(0, 0, 2), generator: "idol");
world.ScaleInstance(cat.InstanceId, 0.5f);
await world.RemoveInstanceAsync(cat.InstanceId);
```

[APIガイド](samples/Unity.AIWorld/API.ja.md)に初期化・名前空間・例外処理・外部ツール登録方法を記載しています．すぐにテキスト対話を試すには `ContentDemo` を追加します．UPMとソース導入版は混在させないでください．ソース導入を選ぶ場合は同じv0.3.5のレンダラとWorldを別プロジェクトに導入してください．

## StereoKit版の特徴

- Scene（背景）とObject（物体）を分けて管理し，同時描画できます（合計最大4個）．
- QuestではObjectを直接つまんで移動・回転・拡縮できます．パススルーにも対応します．
- PLY／SPLAT／SPZのSceneは視点依存選択（Dynamic），Objectは統合ViewerでLocalCoverageFineAdaptiveが標準です．SceneはAdaptiveRoundedRectで中央の被覆不足に応じて選択領域を調整します．予算内に収まるObjectは全数保持し，サイズ補正しません．GLBのアニメーションは自動判定します．ローカルとサーバのモデル一覧ではロード前の元Gaussian数を表示します（実描画件数とは異なります）．
- Dynamic Sceneでは視点移動の予測とDirectional先読みを利用できます．Jacobian投影とFixed HeapでCPU選別を効率化します．
- 2種類の動く魔法陣GLBを標準同梱します．生成機能やサーバ接続は不要です．

## Questで使う

Questの開発者モードを有効にし，PCにADBを用意します．USBで接続し，[安定版v0.2.13 APK](https://github.com/takago/GaussianSplat-DotNet/releases/download/v0.2.13/GaussianSplat-Viewer-v0.2.13-arm64.apk)をダウンロードしてインストールします．

```sh
adb devices
adb install -r GaussianSplat-Viewer-v0.2.13-arm64.apk
```

既存アプリの更新には同じ署名鍵が必要です．ソースからAPKを作る場合は.NET 10 SDKのAndroid workload，Android SDK／JDKを用意します．ビルド・モデル転送スクリプトを使うため，リポジトリを取得します．

```sh
git clone --branch v0.3.5 https://github.com/takago/GaussianSplat-DotNet.git
cd GaussianSplat-DotNet
```

必要に応じてビルド・インストールし，モデルを転送します（公開APKでも同じ転送スクリプトを使用できます）．

```sh
make quest-apk
make quest-install
make quest-push-scene MODEL=/path/to/train.spz
make quest-push-scene MODEL=/path/to/train.cameras.json
make quest-push-object MODEL=/path/to/object.spz
make quest-start
```

Questのアプリアイコンからも同じ統合Viewerが起動します．`Select Scene` で背景を選び，`Add Object` で物体を追加します．Scene名の直下からカメラ位置を切り替えられます（対応するカメラデータが必要です）．パススルーはメインパネルの最上部です．背景の変更でObjectは消えません．`No Scene` で背景だけを取り除けます．

`+ Add Object`から同梱サンプルを直接選択できます．

従来の平坦なmodels直下のファイルは通常メニューに表示されません．対応する分類フォルダへ再転送してください．既存データを自動削除する機能はありません．[詳細なQuest操作方法](QUEST.md)・[train／roomの取得](docs/SAMPLE_MODELS.md)．

## Linuxで使う

.NET 10 SDK，make，bash，Python 3，NumPy，グラフィックスドライバを用意します．

```sh
git clone --branch v0.3.5 https://github.com/takago/GaussianSplat-DotNet.git
cd GaussianSplat-DotNet
make build
./run.sh /path/to/model.spz --dynamic --max 100000 --radius 2
./run.sh --server-viewer
./run.sh samples/GLB/magic-circle.glb --controls
./run.sh samples/GLB/magic-circle-namuamidabutsu.glb --controls
```

通常のLinux起動は従来どおりです．`./run.sh --server-viewer --models /path/to/models` ではQuestと共通の統合Viewerを利用できます．

## Sceneを利用する際の注意事項

### カメラ位置・方向の設定が重要です

**Sceneにはモデルと同名のカメラJSONを併置することを強く推奨します．**

```text
room.spz
room.cameras.json
```

PLY／SPLATでも同様です．位置・方向はデコード後のモデルと同じ世界座標系で記述してください（SPZの既定はRDF）．生成Sceneでは生成時の参照カメラ情報があれば使用してください．原点が常に適切な視点とは限りません．

適切なカメラ情報がない場合，空間の外部や床の下などから描画されたり，不適切な方向を向いたりして，正常なモデルでも空間として認識しにくくなる場合があります．描画品質を評価する前にカメラを確認してください．Questには両ファイルを転送し，Sceneパネルで対応するカメラを選択します．[カメラ形式と座標系](docs/CAMERA_FORMATS.md)．

### 平坦な面では虫食い状の欠落が生じることがあります

**壁・床・天井などの広く平坦な面では，描画するガウシアン数が少ないと虫食い状の欠落が目立つ場合があります．** 元モデルのガウシアンの分布，大きさ，不透明度，視点，描画予算に依存し，特定の生成方式だけに限定される問題ではありません．模様の少ない面では欠落が特に目立ちます．

AdaptiveRoundedRectは中央の推定被覆が十分なら広い範囲を描画するWeight2を維持し，不足が大きい場合に丸角四角の領域へ予算を集中します．CPUによる近似評価であり，欠落の完全な解消を保証せず，周辺の描画範囲が狭くなる場合もあります．

dev14のQuest 2実機観察では，UniSHARPで生成した室内Sceneは5万件より10万件・解像度75%で中央の連続性が改善し，trainも広い視野を維持できました．高い解像度倍率では性能が低下しました．開発中の定性的な観察であり，正式版の統制された性能測定や他のモデル・機種での保証ではありません．

欠落が目立つ場合は，まずカメラ情報と元モデルの品質を確認し，Highプリセットや機種の許容範囲内での描画予算増加を検討してください．FPSが不足する場合はガウシアン数をすぐ減らさず，描画解像度を下げる方法もあります．解像度だけを上げても欠落したガウシアンは補えません．

## 品質設定

### Scene／全体の品質プリセット

| プリセット | Scene描画予算 | XR描画解像度 |
| --- | ---: | ---: |
| Fast | 30,000 | 60% |
| Balanced | 50,000 | 75% |
| **High（標準）** | **100,000** | **75%** |

Qualityで選択して保存し，再起動すると描画予算と描画解像度がまとめて反映されます．現在のモデルの割り当ては再起動まで変更されません．Linuxの非XR表示は100%です．

### Objectの品質設定

| プリセット | Quest 2 | Quest 3／3S（暫定） |
| --- | ---: | ---: |
| Fast | 30,000 | 60,000 |
| Balanced | 50,000 | 100,000 |
| High | 75,000 | 150,000 |
| Ultra | 100,000 | 200,000 |

Objectはロード時に個別選択します．元Gaussian数と残り予算に応じて選択肢を絞り，小規模モデルはFull（全件）を自動選択します．GLBは全件が予算に収まる場合のみロードできます．[Object品質設定](docs/V021-OBJECT-QUALITY.md)．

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

[Hub接続手順](samples/README.md#hub-setup--hubの接続設定)を参照してください．Linux／Quest共通のServer models，ハッシュ検証，キャッシュ，証明書検証の接続先別設定を利用できます．`make remote-test`で専用試験を実行できます．Sceneの描画方式と既存ローカルモデルの形式は維持しています．[GaussianSplat-Hub](https://github.com/takago/GaussianSplat-Hub)（旧GaussianSplat-Server）は3DGSコンテンツの生成・管理・配信を行う関連プロジェクトです．Hub v0.7.10以降を利用してください．通常はTLS証明書検証を有効にしてください．Questでサーバからのダウンロードと表示を確認済みです．高密度の静的Objectはローカルと同じAdaptive固定選別を行います．予算によって細部が失われる場合があります．

過去の開発版 v0.2.1-dev2 のObject選別比較については，[SurfaceArea実験手順](docs/V021-DEV2-OBJECT.md)を参照してください．

## GaussianArtの同梱サンプル

統合Viewer（PC・Quest）の **+ Add Object** から **Sample: Astral** または
**Sample: Nembutsu** を選択できます．2つのアニメーション付きGLBを同梱しており，
サーバや生成エンジンは不要です．

## 開発者向けの比較起動

AdaptiveRoundedRectは中央被覆の推定値が十分ならWeight2の選択を維持し，不足が大きい場合に限り丸角四角へ予算を集中します．画素単位の被覆を保証する方式ではありません．Sceneは対応する同名の `*.cameras.json` を併置してください．特に生成Sceneでは初期視点が重要です．通常起動は `bash tools/quest.sh start`，比較用は `bash tools/quest.sh scene-start AdaptiveRoundedRect 100000 2 0.75` です．従来の `baseline-start`／`candidate-start` は比較実験の意味を維持します．[設計・検証と公開前チェック](docs/V023-RELEASE-CHECK.md)．

### 開発環境のHub接続と再配布通知

Unity／StereoKitのHubサンプルは，ランタイムの信頼済みCAを利用してTLS証明書を既定で検証します．通常は `GS_HUB_URL` と `GS_API_KEY` を設定します．Hub v0.7.10に合わせてコンテンツ署名機能を廃止しました．SHA-256・ファイル形式検査は常に維持します．開発LANに限り `GS_HUB_VERIFY_TLS=0` でTLS検証を接続先単位で無効化できます．`unset GS_HUB_VERIFY_TLS` で戻してください．TLS検証がない場合は配信元の真正性が保証されません．QuestではAndroidのシステムCAとユーザ追加CAの扱いが異なるため，実機の信頼設定を確認してください．[Unityガイド](docs/UNITY.md)，[第三者ライセンス通知](docs/THIRD-PARTY-NOTICES.md)を参照してください．APKを再配布する際には付属のNOTICES ZIPを添付してください．

## Gaussian Summoning

See [summoning sample](docs/SUMMONING.md) for Unity and StereoKit.

### Hubのプロンプトリファイン

Text-to-3DGSの画像生成経路では `refine_prompt` を省略し，Hub側の既定動作に委ねます．Hub v0.7.7以降はHub LLMが割り当てられている場合に自動リファインします．旧Hubの既定動作は変更されません．画像アップロードとGaussianArtは従来どおりです．比較実験はHubのWebUIまたはREST APIで行えます．

### Content プレビュー

[Unity API・音声・UPM](samples/Unity.AIWorld/DEV16.ja.md) と [Unity.SRD](samples/Unity.SRD/README.md)．Unity音声とSRDは実機受入前です．
