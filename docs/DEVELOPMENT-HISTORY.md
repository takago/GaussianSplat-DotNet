> Historical development notes from dev3 through quest1. Earlier sections contain superseded limits and test status. See the root README for current support and QUEST.md for Quest instructions.

# GaussianSplat-DotNet v0.1.0-dev3

StereoKit 向けの C# / HLSL Gaussian Splatting ライブラリの実験版．独自ファイル形式は採用しない．

## Linux / Windows desktop

.NET 10 SDK と StereoKit 0.3.11 (NuGet) を使用．Linux では bash と make が必要．GPU と StereoKit の動作環境が必要．

```bash
make build
./run.sh samples/GLB/torus-static.glb
./run.sh samples/GLB/torus-animated.glb
./run.sh samples/GLB/robot-animated.glb
./run.sh samples/GLB/robot-animated.glb --xr
./run.sh samples/GLB/robot-animated.glb --inspect
./run.sh ~/Downloads/model.ply --max 100000
make bench
```

`--inspect` はビューワ起動後のGPU初期化なしで読み込み情報を表示する（ビルド済みであること）．`--clip N` でアニメーション選択（0始まり），`--static` は初期姿勢，`--once` は一度だけ再生，`--rate 0.5` は半速，`--spin` は全体回転，`--size 0.8` は初期姿勢の範囲を0.8mに正規化，`--flip-y` は上下反転，`--sync-sort` は静止モデルでも同期ソート．`--raw-colors` はsRGBモデルを線形化せずに渡す試験オプション．

## サポート範囲

- Original 3DGS PLY (binary little endian / ASCII), 32-byte SPLAT．
- glTF 2.0 / GLB の非圧縮 KHR_gaussian_splatting ellipse，POSITION，ROTATION，SCALE，OPACITY，SH0．GLB 内部バッファ，glTF の相対パス・base64 バッファ．通常のアクセサオフセット・ストライドと一部整数・正規化型に対応．
- glTF の既定シーン，複数 Gaussian primitive，階層ノード，TRS・matrix．アニメーションは translation/rotation/scale，LINEAR/STEP/CUBICSPLINE，複数クリップ．
- 高次 SH は属性の構造を検査し，存在を通知するがレンダリングは SH0 のみ．仕様は高次 SH の省略を許容する．
- glTF では cameraDistance の距離二乗ソート（左右の目の中間の頭部位置で近似）．従来 PLY/SPLAT では視線深度ソートを維持．
- sRGB 入力は線形に変換して通常の StereoKit ブレンドを行う近似．仕様の sRGB 空間内での合成とは一致しない．線形入力は変換しない．混在色空間は拒否．
- 独自 GSANIM および sequence JSON の読み書きは削除．

## 描画設計

Gaussian の中心・共分散の軸ベクトル・色は従来同様 RGBA32F テクスチャに保存する．各頂点はノード番号を持ち，HLSL が別の RGBA32F テクスチャから 4x4 変換を取得する．アニメーション時に Gaussian テクスチャを再転送せず，ノードパレット（64 bytes/node）だけを更新する．CPU はソート用中心のみ変換し，SIMD + Radix Sort で全ノードを横断して順序を求める．ソート結果の index buffer は 24 bytes/splat．GPU 側の視野外判定を維持する．

静的モデルは非同期ソート可．アニメーションは現在の姿勢に合うソートを保証するため同期ソート．外部ルート変換は剛体/均一スケールを想定する．左右の目ごとの厳密な距離ソート，GPU ソート，FP16 格納，空間 LOD は未実装．`--max` は均等間引きであり LOD ではない．ノードパレットによる追加テクスチャ読出しもあり，速度は実測が必要．

## API

```csharp
var scene = GltfScene.Load("robot-animated.glb", 100_000);
var player = scene.CreatePlayer(.8f);
// SK.Initialize 後，shader は gaussian.hlsl.sks
var renderer = new GaussianRenderer(scene.Model, shader,
    linearizeColors: scene.ColorSpace == "srgb_rec709_display", scene: scene, player: player);
// 毎フレーム，SK のスレッド上で
player.Evaluate(0, elapsedSeconds);
renderer.SetPose(player);
renderer.Draw(transform);
// SK.Shutdown 前
renderer.CompleteSort();
```

`GaussianModel.Load` は静止 GLB snapshot も取得可能．`GltfPlayer.Snapshot` は CPU テスト等で共分散軸を変換したモデルを取得する．描画中の毎フレーム呼び出しは不要．

## 未対応と制限

- GPU 実測，C# / HLSL ビルドは配布時点で未確認．実機で `make build` を実行して検証すること．
- Meta Quest APK，Unity，SPZ/SOG/ASOG，VRMA リターゲット，滑らかな Gaussian スキニング，glTF morph targets，圧縮拡張，sparse/indexed Gaussian accessor は未対応．GaussianSkinning は独立した CPU 基礎処理のみ．通常メッシュは描画しない．
- `KHR_gaussian_splatting` の限定サブセットであり，完全な規格適合レンダラではない．通常の glTF バリデータによる完全な検証も未実施．
- 入力上限: 512 MiB のバッファ，4096 nodes，最大 1,048,576 描画 Gaussians．高次 SH はデコードして保存しない．外部ネットワーク読み込みなし．
- PLY / SPLAT の従来制限は維持．Android は将来の作業．

公式仕様: https://github.com/KhronosGroup/glTF/tree/main/extensions/2.0/Khronos/KHR_gaussian_splatting

## テスト

`make test` は CoreSmoke，`make bench` は従来ソートと Radix Sort の比較．`python3 samples/GLB/validate.py` はサンプルのバイナリ構造を確認する独立スクリプト．

シェーダが生成されない場合，StereoKit の NuGet パッケージと shader compiler の出力を確認し，`tools/build.sh` が示すエラーを調査する．

### test2: 自動視点評価

`./test.sh prepare` の後，`./test.sh sweep 50000` で11条件を順に測定し自動終了する．`./test.sh sweep 50000 --width 640 --height 400` で描画サイズ依存性を比較できる．条件別およびフレーム別CSVを保存する．詳細は TESTING.md．

### test3: 品質パラメータと自動比較

`./test.sh prepare` 後，`./test.sh matrix` で描画半径・透明度閾値・範囲最適化・解像度・描画なしを同じ視点で比較．既定値はtest2と同じ3σ/1÷255（範囲最適化なし）．`--radius 2.5`，`--alpha-cutoff 0.015625`，`--tight-bounds` は任意指定．StereoKit 0.3.11ではデスクトップMSAAは8x固定のため比較対象外．XRのみ `--msaa` を要求できる．詳細は TESTING.md．MotionAI/VoiceEngineへの依存はない．

## dev3-test4: real-world model quality experiments

Independent of MotionAI/VoiceEngine. No native StereoKit modifications. Test3's
benchmark defaults are retained; test4 adds a classic screen-space variance
floor (0.3 px² by default for interactive desktop PLY/SPLAT, zero for GLB, XR
and sweeps). This is low-pass dilation with unchanged alpha, not an energy-
compensated antialiasing implementation. The texture width is 1024 or 2048
according to capacity; the new experimental capacity is 2,097,152 splats.
Large models can require >1 GB transient memory and may be slow. Existing
alpha < 1/255 filtering remains. Full loading means no count-based thinning.

```
./test.sh prepare
./test.sh model samples/External/ChristmasTree.splat --max 300000 --inspect
./test.sh model samples/External/ChristmasTree.splat --max 300000 --controls
./test.sh model samples/External/ChristmasTree.splat --max 300000 --variance 0 --controls
./test.sh model samples/External/ChristmasTree.splat --max 300000 --sampling opacity --fit-trim 0.01 --controls
./test.sh model samples/External/ChristmasTree.splat --max 2097152 --controls
```

`--controls` opens optional StereoKit sliders for radius, pixel variance,
maximum projected major-axis sigma in pixels (0=off; hides whole splats),
minimum source opacity, global splat scale and pixel alpha cutoff. The actual
source model is not altered. For giant mist-like splats try max sigma 64 px,
then 32 or 16 px; this is a diagnostic filter, not a general quality fix.
It changes with distance/view and can pop. `--sampling opacity` is a
reproducible opacity-weighted reservoir, not a learned LOD. `--fit-trim 0.01`
uses 1st/99th percentile center bounds without removing geometry. `--variance 0`
reverts the low-pass filter. `--raw-colors` is retained for color comparison.
Pixel-space options use the requested desktop render size; do not resize the
window during comparisons. XR pixel-space options are disabled pending correct
per-eye dimensions. SH0 only; PLY higher-order SH still unsupported.

The full-model result, renderer accuracy, memory limits and UI still need
real-machine verification. The no-draw matrix case remains excluded by default
because of the earlier native crash. Do not reuse test3 matrices for test4
performance claims.

## dev3-quest1: standalone Android viewer

Experimental Android ARM64 OpenXR viewer added in `samples/StereoKit.Viewer.Android`.
See [QUEST.md](QUEST.md). Use `make quest-apk`, `make quest-install`,
`make quest-start`. MotionAI/VoiceEngine are not dependencies. Desktop renderer
and tests remain available. The earlier desktop panel orientation and matrix
resume/skip-empty fixes are included. APK build and real-device testing remain
pending; Quest pixel-space filters are experimental, and MR is not implemented.

## v0.2.3-dev15

Release candidate: adaptive Scene/Object Viewer defaults, 100k/75% High,
compatibility with existing saved/custom settings, shared quota refactor,
and release gates. See [release checklist](V023-RELEASE-CHECK.md).
