# Unity.SRD — Sony Spatial Reality Display sample (0.3.3 experimental)

This is an optional Unity application example, not a new core library. Sony SDK 2.6.0 source/binaries are NOT redistributed. Obtain the SDK separately and comply with the [Sony Unity plugin EULA](https://xyn.sony.net/ja/developer/spatial-reality-display/downloads/unity-plugin/eula). This repository does not grant rights to redistribute the SDK or a built SRD application; consult Sony for applicable distribution and commercial-use terms. Hardware, Windows Unity compilation, camera event ordering and stereo rendering remain unverified. The example does not modify SRDManager, its cameras, URP or an existing scene's objects.

## SDK がない環境

SRD Local と SRD Voice は Sony SDK がなくても Import できる．既定では SRD 用 C# コードをコンパイルしないため，通常の描画・音声・World API に影響しない．SRD を使用するときだけ，SDK をインポートしてから `GAUSSIANSPLAT_SRD` を有効にする．このシンボルは SDK がないプロジェクトでは設定しない．

旧 v0.3.1から更新するときは，Assets/Samples/GaussianSplat-DotNet/0.3.1 内の旧 SRD Local / SRD Voice サンプルを削除または Assets 外へ退避してから，再 Import する．Package Manager の更新は Assets にコピー済みのサンプルを自動更新しない．

## 準備

1. Windows x64，Unity 6 URP，Sony Spatial Reality Display Settings，公式 Unity plugin v2.6.0.02120 を用意．Sony SDK のライセンスに従ってインポートする．
2. VoiceEngine v0.4.1 を先に，GaussianSplat-DotNet v0.3.3 の共通 UPM を後に追加．導入方法は（`samples/Unity.AIWorld/DEV16.ja.md`）．旧ソースインストールと同時使用しない．
3. Package Manager から Examples と SRD Local を Import．音声サンプルも使う場合は SRD Voice も Import．Sony SDK の導入完了後，Edit > Project Settings > Player > Other Settings > Scripting Define Symbols に `GAUSSIANSPLAT_SRD` を追加し，Apply する（対象のビルドプラットフォームごと）．Examples の `GaussianSplat/Samples/Install bundled models` を実行．
4. 公式 `SRDisplaySimpleSample` シーンを複製して開く．公式カメラ・モデルをそのまま残す．`GameObject > GaussianSplat > World Controller` で既存シーンに追加できる（通常の新規デモシーン生成メニューは使わない）．または空の GameObject に `GaussianWorldController`, `SRDObjectPlacement` を追加．`Gaussian Shader` に `GaussianSplat/Unity/AnisotropicURP` を割り当て，`SRDObjectPlacement.manager` にシーン内の **SRDManager** をドラッグ．`controller` は同じ GameObject なら自動取得．
5. 初回は `SRDLocalProbe` を追加し，`modelPath` にローカルの SPZ（絶対パスまたは StreamingAssets 相対）または既定 robot GLB を指定．Play で `SRD_LOCAL_LOAD_PASS` を確認．これはロード成功のみで，立体表示合格ではない．モデルの位置・スケールを比較し，左右眼の見え方と透過合成を確認する．

## 音声生成デモ

ローカル試験の `SRDLocalProbe` は削除または無効にする．共通 UPM で SRD Voice を追加 Import する．同じ GameObject に `GaussianVoiceDialogue` と `SRDVoiceDemo` を追加．Play前に `GaussianSplat > AI World Connection Settings` からHubとRealtime設定を保存．通常のWorld Controllerと同じ設定を使用する．必要なら `GaussianWorldPanel` を追加する．Hub と Realtime の TLS は原則有効．AudioSource は専用，AudioListener はシーンに一つ．Start voice からマイク開始，白猫を生成して中央に置く，右に移動する，回転，小さくする，削除を指示する．2回目の生成前には Allow next generation を押す．

SRDObjectPlacement は SDK の `SRD.Core.SRDManager.DisplayEdges` の四隅が初期化されてから幅と中心を算出．`logicalWidth=2`, `depthFraction=.18`, `maximumObjectExtent=.65` はサンプル用の暫定値．logicalWidth は仮想座標幅であり，物理的な表示範囲ではない．出現時に rest-pose bounds を縮小して収める．回転・アニメーションの全フレームや後の拡大操作，複数オブジェクトの重なりについて厳密な境界制限は実装していない．装置とコンテンツに合わせて調整する．

音声 GUI は通常の Unity IMGUI．SRD の第2モニターへの配置は公式 2D View UI サンプルを参考に利用アプリで行う（自動配線は未実装）．`showControls=false` で GUI を外し，アプリから `StartVoiceAsync`, `AllowNextGeneration`, `StopVoice` を呼べる．独自の VRM 対話エンジンがある場合は GaussianVoiceTools を登録するだけでよい．魔法陣は強制しない．

## 実機試験チェック

- 公式サンプル単独の立体描画，SDKバージョンと Windows/Unity バージョン．
- 静的 SPZ と animated GLB を一つずつ，左眼/右眼，視線追跡，回転，透過モデルと通常のポリゴンとの混在．
- SRD SDK の beginCameraRendering が pose/projection を更新した後に GaussianSplat のソートが行われること．SDK の再有効化後も確認．50k/200k/500k の負荷．問題時は描画順序を調査して修正する．
- Hub検索/取得/生成，ContentID と InstanceID の区別，SHA-256，音声8ツール，生成再許可，中断，停止，ログにキーが出ないこと．

No actual Sony hardware acceptance is claimed. The source was written against the provided SDK's public C# API; no Sony SDK contents are copied into this repository.
