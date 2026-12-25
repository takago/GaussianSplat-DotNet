# GaussianSplat Viewer / Quest 1 (experimental)

MotionAI-DotNet / VoiceEngine-DotNet には依存しない．StereoKit 0.3.11 の Android ARM64 / OpenXR アプリ．既存の test4 の Gaussian renderer を共有し，StereoKit 本体は変更しない．

## Linux でのビルドとインストール

.NET 10 Android workload，Android SDK，JDK，adb，NuGet アクセスが必要．既存の MotionAI Android 開発環境を利用可能．既定は `~/Android/Sdk` と `~/Android/jdk`（環境変数で変更可）．

```sh
make quest-apk
make quest-install
make quest-start
```

`dist/GaussianSplat-Viewer-quest1-arm64.apk` が生成される．開発署名 APK．同じアプリ ID の将来の更新は同じ署名が必要．既存アプリをアンインストールしない．ビルドログは `test-logs/*-quest-build.log`．Android workload がない場合は `~/.dotnet/dotnet workload install android` を行う．SDK/JDK の不足は既存の Android 開発手順に従って解決する．

シェーダは Linux 上の既存 StereoKit MSBuild によって生成し，AndroidAsset として APK に格納する．APK 内部のアセット，ARM64 StereoKit/OpenXR ライブラリを検査する．APK 検査は実際の GLES multiview 動作や署名・実機対応を保証しない．

## 初回確認

1. ヘッドセットを装着し，Unknown Sources（提供元不明のアプリ）から GaussianSplat Viewer を起動（ADB 起動でも可）．
2. 正面のトーラスが両眼で見えるか確認．右の UI は Models / Transform / Quality の3ページ切替．必要なら Recenter model + panel．
3. Models から `torus-pitch.glb`，`robot-animated.glb` を選択．モデル上方の小さなハンドルをつまんで移動・回転．Transform の Pitch/Yaw/Roll と Model scale で調整．Distance は Recenter で適用．Roll 180 ボタンあり．
4. Quality で 3σ / 2.5σ / 2σ の設定を比較．Pixel variance と Max sigma のピクセル換算は SK.System の単眼寸法を使用する実験機能で，XR 実寸確認は未実施．既定は variance=0，Max sigma=0．
5. 手元で UI の FPS を確認し，頭を左右に動かした場合の立体感と近距離性能を調べる．`make quest-log` で FPS，ソート時間，読み込み数，エラーを取得する．

## 外部モデル

まず初回起動でアプリ専用ディレクトリを作る．

```sh
make quest-push MODEL="$HOME/Downloads/plush.splat"
```

モデルは `/sdcard/Android/data/jp.takago.gaussiansplat.viewer/files/models/` に保存される．Models ページの Refresh model list で再検索して選択．アプリ内でのネットワークダウンロードはなし．対応は .splat / .ply / 自己完結 .glb（既存ローダ対応範囲）．glTF 外部バッファは Android UI では対象外．

初期上限 50,000（25,000 / 50,000 / 100,000 / 300,000 を切替し，再読み込み）．MSAA は 1x を要求，renderScaling=1．実機性能未確認なので高密度モデルは少数から試す．高次 SH，スキニング，MR passthrough，GPU ソート，シーンウォークモードは未実装．モデル切り替え時には静的ソートの完了を待つ．既存 SK アセットラッパーの GC による解放を利用するため，繰り返し切替のメモリ使用も要確認．

`make quest-stop` で強制終了できる．デスクトップ版 `./test.sh prepare` / `./test.sh matrix` も維持．
