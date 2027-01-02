# GSdnt Content — v0.3.5 導入ガイド

## 目的

Unity/StereoKit で共通の `ContentOperations` と `InstanceRegistry` を再利用する．新しい独立ライブラリは追加しない．既存の `GaussianAIWorld.Shared` と Hub アダプタのアセンブリ名を維持する．`ContentTools` は JSON 引数の検証と共通 API の橋渡しであり，LLM セッションそのものではない．`ContentDialogue` と音声セッションは利用時だけ接続する．既存の `ContentManager` は Unity の描画・ライフサイクルアダプタであり，StereoKit の `ContentBackend` と同一クラスにはしない．

`ContentManager` 単体は通常の C# API だけで利用できる．`enableTextDialogue` と `summoningEffect` は新規コントローラの既定では無効．`ContentDemo` はテキスト対話を有効にするサンプルである（Inspector 追加時は Reset で演出を有効にする）．標準パネルの Objects タブで演出を切り替えられる．StereoKit サンプルは既存の既定を保ち，`--no-effects` で演出を省略できる．Hub／Local は Editor の接続設定と実行時GUIで共通の設定を使用する．200k 初期値・品質切替も維持．

## 開発版の命名変更

v0.3.5ではUnity公開型を `GSdnt.ContentManager`，`GSdnt.Player`，`GSdnt.ContentPanel`，`GSdnt.VoiceDialogue`，`GSdnt.VoiceTools` に統一した．旧型・旧シーンとの互換レイヤーは設けない．新規Unityプロジェクトで試験する．共有APIは `GSdnt.ContentRuntime`，描画コアは `GSdnt.Core` に属する．

## 新規 UPM プロジェクト（共通版）

Unity 6 URP の新規プロジェクトを作成し，Package Manager の Install package from git URL で公開済みのタグを順に追加する（v0.3.5は公開後）．

```text
https://github.com/takago/VoiceEngine-DotNet.git#upm-v0.4.1
https://github.com/takago/GaussianSplat-DotNet.git#upm-v0.3.5
```

利用者によるパッケージ生成は不要．開発者は `make unity-package` で `dist/jp.takago.gaussiansplat-0.3.5.tgz` を作成できる．VoiceEngine UPM は先に導入する．旧ソースインストールの DLL／スクリプトや旧 Voice Dialogue サンプルと重複させない．Content の2つのメニューからは Examples の Import なしで robot と flat circle を StreamingAssets に配置する（既存ファイルは上書きしない）．他のサンプルは従来通り Examples を Import する．

## Play 前の設定とデモ

`GSdnt > Connection Settings` で Hub，Text LLM，Realtime voice のURL・モデル・APIキーを設定する．Hub URLが空の場合は既存の共有Hubプロファイルを使用する．環境変数によるHub/LLM上書きは従来通り優先される．Test connection は Hub の情報取得，LLMの `/models`，Realtimeのセッション接続のみを確認し，推論・マイク・生成は実行しない．Save settings で既存のユーザローカル設定ファイルに保存する（平文，OS権限による保護，AssetsやPrefabには保存しない）．Local robot only を有効にすればオフラインのロボット試験が可能．

`GSdnt > Demos > Text Interaction` または `GSdnt > Demos > Voice Interaction` を選ぶとカメラ，Content Root，コントローラ，パネルと，音声版では専用AudioSource・Voice Dialogueを持つ新規シーンを作成する．保存されていないシーンについてはUnityの確認画面を表示する．Play後，音声版は Start voice を明示的に押す．既存シーンには `GameObject > GSdnt > Content Manager` を使用できる．Inspectorにも接続設定を開くボタンがある．

## 普通のアプリから利用する

GameObject に `ContentManager` を追加．Shader，必要なら Content Root と User Anchor を指定．LLM接続／音声コンポーネント／GUI／魔法陣は不要．UPMとしてはVoiceEngineを依存先とする．独自の設定は Awake で `ConfigureBeforeStart(settings, local:false)` を呼ぶ．API キーは環境変数または専用のユーザ設定ファイルから渡し，シーンに保存しない．`SessionReady` または `IsReady` を確認してメインスレッドから呼ぶ．

```csharp
var cat = await world.GenerateAndPlaceAsync("Cat", "かわいい白猫",
    new UnityEngine.Vector3(0, 0, 0), generator:"idol", relativeToUser:false);
world.MoveInstance(cat.InstanceId, new UnityEngine.Vector3(.3f, 0, 0));
await world.RemoveInstanceAsync(cat.InstanceId);
```

既存の [API.ja.md](API.ja.md) の基本操作も利用可能．通常の生成 API は Hub の REST API と検証済みダウンロードを使う．ID はコンテンツとインスタンスを区別する．独自 LLM にツールを登録する場合は `GetToolSchema()`（コピー）と `CreateToolDispatcher()` を使う．dispatcher の作成はメインスレッド，呼び出しはワーカーから可能．フレームキューが主スレッドに実行を委譲する．別の API から同じ ContentOperations に到達するので二重実装しない．イベントは Unity のフレームで通知される．

## 音声対話（オプションのコンポーネント）

音声対応版を別に作る必要はない．共通UPMの Runtime/Voice に `VoiceDialogue` と `VoiceTools` を含める．VoiceEngine v0.4.1 の Unsafe 6.1.2 を共用し，GaussianSplat側にはUnsafe DLLを入れない．旧rendererのソース導入版や旧Voice Dialogueサンプルのスクリプト，MotionAIのVoiceEngine同梱版などとの重複を避ける．Unity実環境のアセンブリ解決と動作は公開前に確認する．

音声デモのメニューを使用するか，既存の Content Manager と同じ GameObject に `VoiceDialogue` を追加し，専用 AudioSource を指定（未指定時は生成）．既存カメラに AudioListener が一つあることを確認．Realtime WSS URL，Model，API key 等は Play 前に接続設定画面で設定できる．TLS 検証を既定 ON とする．Start voice を押すまでマイクは開始しない．半二重は StereoKit の既存動作に合わせた初期方式．テキスト対話と音声対話はデモでは同時操作しない．

### dev16-fix1：音声認識モデル設定

Unity と StereoKit の Voice settings では `Transcription model (blank: default)` を任意指定できる．空欄はモデル指定なしとして扱い，settings.json の `voice.transcriptionModel` を省略する．旧設定の `gatewayExtensions` は読み込み時に無視され，再保存時に削除される．既存の `whisper-1` などの明示値は保持するため，既定動作に戻す場合は空欄にして保存する．

VoiceEngine v0.4.1 を固定依存とする．空欄の場合は音声認識モデルの指定を送信せず，明示値は送信する．Gateway 固有の拡張フラグは渡さない．Gateway のプロファイル既定値を使用するには OpenAI-Compat-Gateway v1.6.0 以降を使用する．旧版で保存した拡張フラグは引き継がれない．実際の接続と割り込みは回帰試験で確認する．

独自の音声/VRMアプリでは `VoiceDialogue` は不要．既存 RealtimeEngine に対してメインスレッドで `VoiceTools.Register(engine, world, permit)` を接続前に呼ぶ．他の VRM 等のツールも同じエンジンに登録可能（ツール名衝突は呼び出し側で避ける）．既存の `VoiceGenerationPermit` を使い，生成は最初の1回と，アイドル時の明示的な再許可1回ずつ．音声のみの無制限生成は実装していない．音声生成ツールの応答は生成完了を待つため，生成中の連続音声対話は保証しない．中断はローカル待機をキャンセルしても Hub ジョブを取り消さない．Hub 履歴を確認してから再生成する．Gateway の障害MCPサーバは無効化した状態で試験する．

## SRD

[samples/Unity.SRD/README.md](../Unity.SRD/README.md) 参照．Sony SDK はパッケージに含めない．SRD Local と SRD Voice は SDK なしでも Import 可能で，既定ではコンパイル対象外．SRD を利用する場合のみ Sony SDK を導入し，`GAUSSIANSPLAT_SRD` を Player の Scripting Define Symbols に追加する．

## 受入条件

- .NET コンパイル・AIWorldSmoke，既存 StereoKit と Unity の回帰試験．
- 新規 Unity 6 URP プロジェクトで UPM を Import し重複 DLL/コンパイルエラーがないこと．
- Unity 上でテキスト・音声（8ツール），キャンセル，生成の再許可，TLS，設定保存，200k/500k の比較．
- SRD の Windows 実機で両眼別ソート，非対称投影，透明合成，SDK callback 順序，表示サイズを確認．
- 生成物に SDK，認証情報，外部モデル，非公開データを含めない．

v0.3.5は共通UPMの基本動作，Unity音声とStereoKit音声（VoiceEngine v0.4.1）を確認してから公開する．SRD実機の受入は別途行う．
