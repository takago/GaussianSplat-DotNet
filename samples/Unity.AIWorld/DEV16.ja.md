# Gaussian AI World — v0.3.0-preview1 プレビュー

## 目的

Unity/StereoKit で共通の `WorldOperations` と `WorldRegistry` を再利用する．新しい独立ライブラリは追加しない．既存の `GaussianAIWorld.Shared` と Hub アダプタのアセンブリ名を維持する．`WorldTools` は JSON 引数の検証と共通 API の橋渡しであり，LLM セッションそのものではない．`WorldDialogue` と音声セッションは利用時だけ接続する．既存の `GaussianWorldController` は Unity の描画・ライフサイクルアダプタであり，StereoKit の `WorldBackend` と同一クラスにはしない．

`GaussianWorldController` 単体は通常の C# API だけで利用できる．`enableTextDialogue` と `summoningEffect` は新規コントローラの既定では無効．旧 `GaussianAIWorldExample` はテキスト対話を有効にし，既存のシリアライズ済み演出設定を維持する（新規 Inspector 追加時は Reset で有効）．標準パネルの Objects タブで演出を切り替えられる．StereoKit サンプルは既存の既定を保ち，`--no-effects` で演出を省略できる．Hub／Local は従来通り GUI 設定のみで管理する．200k 初期値・品質切替も維持．

## 既存の dev12 プロジェクトを更新する（まずはこちらで回帰試験）

Unity を終了し，プレビューのソースを準備してから実行．

```bash
bash samples/Unity.AIWorld/install.sh --update "$PROJECT"
dotnet run -c Release --project tests/AIWorldSmoke
dotnet build -c Release samples/GaussianAIWorld.Hub.Unity
```

これは既存 v0.2.13 レンダラと GUID を維持する更新方法．旧 `AIWorldTestSetup.cs` が削除済み Inspector フィールドを参照しないこと．音声と UPM Runtime の試験は次の新規プロジェクトで行う．

## 新規 UPM プロジェクト（通常版）

```bash
make unity-package
```

生成予定：`dist/jp.takago.gaussiansplat-0.3.0-preview1.tgz`．Unity 6 URP の新規プロジェクトで Add package from tarball を使用．公開後は `https://github.com/takago/GaussianSplat-DotNet.git#upm-v0.3.0-preview1` でも導入できる．安定版のタグは維持する．プレビューパッケージでは controller と既存共通 DLL が Runtime に入り，旧ソースインストールのスクリプト/DLL と同時に導入してはいけない．既存シーンの GUID 移行は未検証なので，旧プロジェクトでは上記ソース更新を継続する．Examples を Import し，`GaussianSplat/Samples/Install bundled models` で robot と flat circle を StreamingAssets に配置する．

## 普通のアプリから利用する

GameObject に `GaussianWorldController` を追加．Shader，必要なら World Root と User Anchor を指定．LLM/VoiceEngine/GUI/魔法陣は不要．独自の設定は Awake で `ConfigureBeforeStart(settings, local:false)` を呼ぶ．API キーは環境変数または専用のユーザ設定ファイルから渡し，シーンに保存しない．`SessionReady` または `IsReady` を確認してメインスレッドから呼ぶ．

```csharp
var cat = await world.GenerateAndSummonAsync("Cat", "かわいい白猫",
    new UnityEngine.Vector3(0, 0, 0), generator:"idol", relativeToUser:false);
world.MoveObject(cat.InstanceId, new UnityEngine.Vector3(.3f, 0, 0));
await world.RemoveObjectAsync(cat.InstanceId);
```

既存の [API.ja.md](API.ja.md) の基本操作も利用可能．通常の生成 API は Hub の REST API と検証済みダウンロードを使う．ID はコンテンツとインスタンスを区別する．独自 LLM にツールを登録する場合は `GetToolSchema()`（コピー）と `CreateToolDispatcher()` を使う．dispatcher の作成はメインスレッド，呼び出しはワーカーから可能．フレームキューが主スレッドに実行を委譲する．別の API から同じ WorldOperations に到達するので二重実装しない．イベントは Unity のフレームで通知される．

## 音声対応 UPM（オプション）

VoiceEngine-DotNet v0.4.0 の公式 `jp.takago.voiceengine-0.4.0.tgz` を用意．

```bash
python3 tools/unity-package.py --aiworld-preview \
  --voice-package "$HOME/Downloads/jp.takago.voiceengine-0.4.0.tgz"
```

生成予定：`dist/jp.takago.gaussiansplat-0.3.0-preview1-voice.tgz`．VoiceEngine と既存 GaussianSplat がともに Unsafe DLL を同梱するため，この候補では VoiceEngine に依存し GaussianSplat 側の Unsafe DLL を省く．入力 VoiceEngine の名前/バージョンと対象 DLL の内蔵ハッシュを確認するが，Unity でのアセンブリ互換性は未検証．公式 VoiceEngine UPM を先にローカル tarball から追加し，続いて音声対応 GaussianSplat UPM を追加する．旧 renderer，通常版プレビュー，旧 AI World source install，MotionAI の VoiceEngine 同梱版などを同時にインポートしない．VRM アプリでの VoiceEngine DLL の単一化は別途確認する．

Examples と Voice Dialogue サンプルを Import．既存の GaussianAIWorldExample と同じ GameObject に `GaussianVoiceDialogue` を追加し，専用 AudioSource を指定（未指定時は生成）．既存カメラに AudioListener が一つあることを確認．Play で右側の Voice settings に Realtime WSS URL，Model，API key 等を設定．TLS 検証を既定 ON とする．Start voice を押すまでマイクは開始しない．半二重は StereoKit の既存動作に合わせた初期方式．テキスト対話と音声対話はデモでは同時操作しない．

### dev16-fix1：音声認識モデル設定

Unity と StereoKit の Voice settings では `Transcription model (blank: default)` を任意指定できる．空欄はモデル指定なしとして扱い，settings.json の `voice.transcriptionModel` を省略する．旧設定の `gatewayExtensions` は読み込み時に無視され，再保存時に削除される．既存の `whisper-1` などの明示値は保持するため，既定動作に戻す場合は空欄にして保存する．

VoiceEngine へは空文字列または指定されたモデル名を渡し，Gateway 固有のフラグは渡さない．ただし現時点の固定依存 v0.4.0 には内部の旧仕様が残る（既定の拡張モードではモデル名を送信しない）．実際の API 送信での省略・モデル指定は改修後の VoiceEngine に依存する．依存バージョンとパッケージ生成設定は新リリース確認後に更新する．旧版で保存した拡張フラグが false でも新設定には引き継がれない点に注意．

独自の音声/VRMアプリでは `GaussianVoiceDialogue` は不要．既存 RealtimeEngine に対してメインスレッドで `GaussianVoiceTools.Register(engine, world, permit)` を接続前に呼ぶ．他の VRM 等のツールも同じエンジンに登録可能（ツール名衝突は呼び出し側で避ける）．既存の `VoiceGenerationPermit` を使い，生成は最初の1回と，アイドル時の明示的な再許可1回ずつ．音声のみの無制限生成は実装していない．音声生成ツールの応答は生成完了を待つため，生成中の連続音声対話は保証しない．中断はローカル待機をキャンセルしても Hub ジョブを取り消さない．Hub 履歴を確認してから再生成する．Gateway の障害MCPサーバは無効化した状態で試験する．

## SRD

[samples/Unity.SRD/README.md](../Unity.SRD/README.md) 参照．Sony SDK はパッケージに含めない．SRD Local サンプルは音声なしで import 可能．SRD Voice は音声版でのみ提供．

## 受入条件

- .NET コンパイル・AIWorldSmoke，既存 StereoKit と Unity の回帰試験．
- 新規 Unity 6 URP プロジェクトで UPM を Import し重複 DLL/コンパイルエラーがないこと．
- Unity 上でテキスト・音声（8ツール），キャンセル，生成の再許可，TLS，設定保存，200k/500k の比較．
- SRD の Windows 実機で両眼別ソート，非対称投影，透明合成，SDK callback 順序，表示サイズを確認．
- 生成物に SDK，認証情報，外部モデル，非公開データを含めない．

本版はプレビューであり，Unity音声・SRD実機の受入は未完了．通常版UPMの実環境導入を確認した後に公開する．音声版はローカル実験用で，通常版と同時に導入しない．
