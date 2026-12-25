# GaussianSplat Viewer / Quest (v0.1.3-dev3 experimental)

Android ARM64 / OpenXR，StereoKit 0.3.11．MotionAI-DotNetやVoiceEngine-DotNetへの依存はない．

## ビルド・インストール

.NET 10 Android workload，Android SDK，JDK，adb，NuGetへのアクセスが必要．既定のSDK/JDKは `~/Android/Sdk` と `~/Android/jdk`．必要に応じて ANDROID_HOME / JAVA_HOME / DOTNET を設定する．

```sh
make quest-apk
make quest-install
make quest-start
```

開発署名APK：`dist/GaussianSplat-Viewer-v0.1.3-dev3-arm64.apk`．アプリID：`jp.takago.gaussiansplat.viewer`．更新には同一署名が必要．モデルを残すため通常はアンインストールしない．ビルドログは `test-logs/`．

## モデルの転送

```sh
make quest-push MODEL=/path/to/plush.splat
```

初回起動後，`/sdcard/Android/data/jp.takago.gaussiansplat.viewer/files/models/` に転送する．ModelsのRefresh model listを押して選択．PLY，SPLAT，自己完結GLBの対応範囲に限る．外部モデルは同梱しない．

## 操作

メインパネルからModels，Move，Rotation，Qualityの各パネルを個別に表示する．Recenter panelsでパネルを再配置．Panels in frontとModel visibleでパネルの視認性を調整できる．

- Models：モデル選択，25,000/50,000/100,000/300,000の読み込み上限，Uniform/Opacity選択，Reload．
- Objectモード：片手のピンチで移動・回転，両手で拡大縮小と回転．Bring model within reachは近づける際に縮小する．Distanceはリアルタイム反映．直接操作を無効にして従来のハンドルに戻せる．
- Sceneモード：スケールと位置を調整し，6方向への移動，Overview/Walk inを利用．train.splatには実験的な10参照視点がある．一般的なcameras.jsonの読み込みは未対応．
- Rotation：Pitch/Yaw/Roll，リセット，対応GLBのアニメーション制御．
- Quality：描画半径，alpha cutoff，pixel variance，max sigma，minimum opacity，splat scale．

## 動作確認と制限

初期上限50,000，MSAA 1x要求，renderScaling=1．Quest 2でトーラス・ぬいぐるみの描画を確認し，ぬいぐるみ50,000点で約71 FPSを観測．再起動時の二重表示はXR終了後に自プロセスを破棄する方式で解消した．trainは参照視点で認識可能になったが画質は不十分．最終版のパネル優先設定や全機能の回帰試験は未確認．

近距離や風景で負荷が大きくなる可能性がある．両眼共通の近似ソート，間引き，SH0，メモリ使用量に制限がある．Panel priorityはビューワ用であり，一般の混合3Dシーンで正しい遮蔽を保証しない．

```sh
make quest-log
make quest-stop
```

ログにはFPS，ソート時間，モデル数，XRプロセスのライフサイクル等が記録される．[第三者データの出典](docs/THIRD-PARTY-NOTICES.md)．

## dev3 Projection panel

Scene向けの投影制限を独立パネルで試験できる．従来の設定は初期値として維持．詳細は [PROJECTION-GUARDS.md](docs/PROJECTION-GUARDS.md)．
