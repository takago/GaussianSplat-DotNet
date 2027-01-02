# Gaussian AI World Unity API — v0.3.3

対象は PC の Unity 6 URP です．Sony 空間再現ディスプレイ SDK には依存しません．
LLM・GUI・演出は任意で，通常のC# APIと独立しています．
Sony 実機や複数視点の描画互換性は別途検証が必要です．

## 導入

新規プロジェクトではVoiceEngine v0.4.1のUPMを先に導入し， `jp.takago.gaussiansplat-0.3.3.tgz` または `#upm-v0.3.3` を使用します．World APIはUPMのRuntimeに含まれます．旧AI Worldソースインストーラは併用しないでください．ExamplesをImportして `GaussianSplat/Samples/Install bundled models` を実行します．

### 既存プロジェクトの互換更新

既存の v0.2.13 レンダラ（UPM またはソース版のいずれか一方）を導入した URP プロジェクトで，Unity を終了して実行します．

```bash
bash samples/Unity.AIWorld/install.sh --update /path/to/UnityProject
```

初回は `--update` を省略します．既存の `GaussianAIWorldExample` の GUID は維持します．
以前の `AIWorldTestSetup.cs` からは fix3 で削除した `localOnly`，`useHub`，`generatorModel`，`generatorService` の代入を取り除いてください．

## コンポーネント構成

- `GaussianWorldController`：機能本体．これだけを GameObject に追加すれば GUI なしで使えます．
- `GaussianWorldPanel`：任意のデスクトップ操作パネル．同じ GameObject または別の GameObject に追加し，Controller を設定します．
- `GaussianAIWorldExample`：従来シーン用の互換コンポーネント（Controller 派生）．既定で Panel を自動追加します．`Show Example Panel` を OFF にすれば自動追加しません．手動で配置した Panel は別途無効化できます．
- `GaussianWorldApiSmoke`：別シーンで使う，ネットワークを利用しない API 試験用コンポーネントです．通常のアプリには追加しません．

同一の空間に Controller を重複配置しないでください．すべての公開 API とイベントは Unity メインスレッド用です．`Task.Wait()` / `.Result` で描画スレッドをブロックせず，`await` を使います．Controller は Play 中の 1 セッションを管理します．無効化すると停止し，再有効化だけでは再接続しません．Play を再起動してください．通常の Domain/Scene Reload を使ってください．

## 独自アプリから呼び出す

空 GameObject に Controller と自作の MonoBehaviour を追加します．Controller に Gaussian URP Shader を指定し，必要に応じて Reference Camera / User Anchor / World Root を割り当てます．Hub / LLM の既定設定は従来の保存設定と環境変数を利用します．独自アプリで設定を供給する場合は Awake で `ConfigureBeforeStart` を呼びます．API キーはソース・Inspector に書かず，安全に取得した値を `WorldSettings` に渡します．この経路では設定をディスクや PlayerPrefs に自動保存しません．明示的な Hub 設定が不正ならセッションを開始しません．

```csharp
using System;
using System.Threading.Tasks;
using UnityEngine;
using GaussianAIWorld;

public class MyGaussianApp : MonoBehaviour
{
    public GaussianWorldController world;

    // UI ボタンのハンドラ等から，world.IsReady を確認して呼ぶ．
    public async Task<Guid> SummonRobotAsync()
    {
        var matches = await world.SearchAsync("robot");
        if (matches.Length == 0) throw new InvalidOperationException("Robot not found");
        var item = await world.SummonAsync(matches[0].Id, matches[0].Name,
            new Vector3(0, .7f, 2)); // 利用者相対座標
        return item.InstanceId;
    }

    public async Task<Guid> CreateCatAsync()
    {
        var item = await world.GenerateAndSummonAsync("White Cat", "かわいい白猫",
            new Vector3(0, .7f, 2), generator: "idol");
        return item.InstanceId;
    }

    public Task<string> TalkAsync(string message) => world.SendMessageAsync(message);

    public void Move(Guid instanceId) => world.MoveObject(instanceId,
        new Vector3(1, .7f, 2), relativeToUser: true);
}
```

`WorldObject.ContentId` は Hub / Local のコンテンツ UUID，`InstanceId` は召喚したインスタンス UUID です．検索結果の先頭を使うコードは最小例で，実アプリでは利用者に選択させてください．生成は Hub の設定・利用可能なサービスに依存し，費用が発生する場合があります．LLM は直接生成・召喚するための必須条件ではありません．

| API | 内容 |
|---|---|
| `SearchAsync(query, offset, ct)` | コンテンツ検索 |
| `SummonAsync(contentId, name, position, ...)` | 既存コンテンツを召喚 |
| `GenerateAndSummonAsync(name, prompt, position, ..., generator)` | Hub で生成して召喚 |
| `ListObjects()` | 現在の不変スナップショット |
| `MoveObject` / `RotateObject` / `ScaleObject` | インスタンス操作 |
| `RemoveObjectAsync(instanceId)` | 空間から削除（Hub のコンテンツや既に開始済みのジョブは削除しない） |
| `SendMessageAsync(message, ct)` / `CancelDialogue()` | LLM と Function Calling |
| `ApplyDialogueSettings(settings)` | LLM 接続を変更し，新しい会話を開始 |
| `SetGaussianBudget` / `ApplyQualityAsync` | 新規 Object の上限 / 既存静的モデルの品質変更 |
| `TryGetGaussianCounts` / `TryGetObjectTransform` | 描画数・元データ数 / 描画アンカー |
| `TestHubAsync` / `TestHubSettingsAsync` / `TestDialogueAsync` | 接続確認 |

`TryGetObjectTransform` で得た Transform は Controller が所有します．子を付加できますが，座標の変更は操作 API で行い，アンカーを直接破棄しないでください．削除・停止時にアンカーとその子も破棄されます．

### イベント

`SessionReady(bool)` は初期化結果であり，Hub の通信成功を意味しません．`IsHubMode`，`CanGenerate`，`HasDialogue` も設定上の状態です．接続は別途 Test API で検査してください．
`ObjectChanged(WorldObject)` と `ObjectRemoved(Guid)` はフレーム単位の状態変化通知で，中間状態はまとめられる場合があります．`GenerationStarted(Guid)` は Hub が受理したジョブ UUID の通知です（次の Update で配信）．`DialogueMessage(role, message)` は会話通知です．イベントを Awake/OnEnable で購読し，OnDestroy/OnDisable で解除してください．外部ハンドラの例外は型名のみをログに記録します．同期的な再入によるセッション変更は避けてください．

`await` の完了はレジストリ登録・レンダラロードの完了を意味します．召喚演出の終了とは異なります．キャンセルはローカルの待機・ロードを取り消しますが，Hub の既に受理したジョブを取り消すものではありません．重複生成を避けるため Hub 履歴を確認してください．

## 座標・Sony SRD 向け統合

- `worldRoot` を設定すると，位置・回転・スケールはそのローカル座標系で扱います．未指定なら通常の Unity ワールド座標系です．単位はアプリ側でメートル相当に設定してください．Root のスケールは正の均一値を推奨します．セッション中の Root の参照変更はサポートしません．
- `userAnchor` は足元など利用者基準の位置・水平前方です．指定すれば Camera.main は相対座標計算に不要です．未指定なら `referenceCamera`，さらに未指定なら Camera.main を利用し，開始時のカメラ高さから `cameraEyeHeight` を引いて床面を推定します．
- 召喚・生成は既定で利用者相対位置，Move は既定でレジストリ絶対位置です．`relativeToUser` で明示できます．`UserRelativeOffset` は相対方向をレジストリ方向へ変換します．回転はレジストリ座標系で度数，拡大率は絶対倍率です．
- Controller の GameObject の Layer を召喚プレイヤーに引き継ぎます．SRD のカメラの Culling Mask を合わせてください．Controller は SDK のカメラ，投影行列，ディスプレイ設定を変更しません．既存レンダラの URP カメラ別ソートを利用するため，SRD の左右眼描画方式での正常性・性能は Windows / 実機で検証してください．
- 演出不要なら Inspector の Summoning Effect を無効にできます．20 万ガウシアン / 4 インスタンスが既定です．増やす場合は GPU メモリとフレームレートを実測してください．

## 実機試験

1. 既存シーンの互換コンポーネントで Play．Chat / Objects / Library / Settings の各タブを確認し，パネルを Hide / Show できることを確認します．Hub が既定，明示的に保存済みの Local は維持します．設定変更は従来どおり次の Play で反映します．
2. 別のシーンに `GaussianWorldController` と `GaussianWorldApiSmoke` を同一 GameObject に追加します（Panel と互換 Example は追加しない）．通常のカメラと Shader を割り当てて Play．Console の `AIWORLD_API_PASS` を確認します．この試験は専用の Local 設定を使うので通常の Hub 選択を上書きしません．検索，召喚，座標操作，描画数，削除，メインスレッドイベントを検証します．
3. Root を移動・回転・均一拡大し，User Anchor を別オブジェクトに指定して相対位置・魔法陣の向きを確認します．Camera.main のタグを外しても明示的な Anchor があれば操作できることを確認します．
4. 既存 Hub と LLM で生成・召喚・8 ツールの回帰試験を行います．品質変更は静的モデルのみ，GLB は従来の全読み込み方針です．
5. Unity を停止しない限り Task を同期的に待たないこと．Play 停止中のロード・生成待機のキャンセルを確認します．

本開発版の配布は既存ソースインストーラ方式です．UPM Runtime 化，Prefab の正式提供，VoiceEngine 音声統合は別の開発段階です．UI は依存を増やさないタブ式 IMGUI の暫定標準パネルで，任意の uGUI / UI Toolkit に交換できます．
