# GaussianSplat-DotNet dev3 テスト手順（Linux）

> Historical development notes below. For current release commands and hardware evidence, see [current release notes](RELEASE_NOTES.md) and [README](README.md).

test3では描画シェーダとビューワに品質調整機能を追加した．ローダとソートは変更していない．MotionAI への依存や統合はない．.NET 10 SDK，StereoKit 0.3.11，make，Python 3，bash を使用する．

```bash
./test.sh prepare
./test.sh static
./test.sh animated
./test.sh robot
./test.sh robot-static
./test.sh bench
./test.sh stress 50000
./test.sh stress 100000
./test.sh stress 300000
```

各ビューワは手動で終了する．`prepare` が失敗した場合はそれ以降を実施せず，ログを確認する．NuGet パッケージ復元にネットワークが必要な場合がある．`test-logs/` に標準出力・標準エラーと終了コードを保存する．モデルを動かしたり視点を変えながら10秒以上確認するとFPS等の行が複数得られる．`--xr` はPC OpenXR用であり，Android APKは含まない．

| 試験 | 目視での合格条件 |
|---|---|
| static | 5,000 Gaussians，カラフルな輪が欠けずに回転する |
| animated | 輪が回転しながら上下移動・拡縮する．約4秒で繰り返す |
| robot | 6,000 Gaussians，頭・肩・肘が階層的に動く．約2秒で繰り返す |
| robot-static | 初期姿勢のまま動かない |
| stress | 指定のGaussian数を表示．破綻，フリーズ，FPSの変動を確認 |

`bench` はCPUソートとindex fillのみ．実際のGPU描画性能はstressのFPS等のログで確認する．stressは単純なトーラスであり，複雑な実物の3DGSとは負荷が異なる．100万個はメモリ負荷が大きいので小規模試験が安定した後に限る．非同期と同期を比較するには `./test.sh stress 100000 --sync-sort` を使う．

今回の配布側の検証：シェル構文，サンプルGLBの独自構造検査，合成SPLAT生成のレコード検査，.NET SDK不在時のエラー停止，ZIPの整合性．C#・HLSLのビルド，GPU描画，FPSは未確認．正式なglTFバリデータによる適合性の保証ではない．

## test2 自動視点ベンチマーク

新しいディレクトリで `./test.sh prepare` を実行後，`./test.sh sweep 50000`．11条件（正面・斜め・水平・横方向，近距離3条件，遠距離，通常/近距離の連続回転，初回条件の再測定）を自動で評価し終了する．各条件は既定で2秒のウォームアップと4秒の計測．`--warmup 3 --measure 8` で変更可能．シーンは静止させ，視点とモデルの相対位置・姿勢を変える（物理カメラ自体は移動しない）．ウィンドウを前面に保持し，操作・リサイズしないこと．

```
./test.sh sweep 50000
./test.sh sweep 50000 --width 640 --height 400
./test.sh sweep 50000 --sync-sort
./test.sh sweep 100000
./test.sh sweep-model /path/to/model.glb --max 100000
```

ログと条件別CSV，フレーム別CSVを `test-logs/` に保存する．途中で閉じると終了コード3，完了した条件のCSVを保持する．フレーム時間は連続するSK.Stepコールバックの間隔（CPU/GPU/待ち時間を含む），submitはDrawのCPU呼び出し時間でありGPU時間ではない．ソート/転送時間はイベント発生時だけ記録し，発生なしは空欄（非同期ソートは完了を回収したフレームに計上）．設定解像度は要求値で実際のフレームバッファ解像度ではない．VSync/コンポジタによるFPS上限あり．GPUタイムスタンプ未計測．GLBアニメーションはこのテストでは停止する．従来の手動試験はそのまま．test2時点では描画アルゴリズムは変更していない．


## test3 品質・性能比較

```
./test.sh prepare
./test.sh matrix
# 大規模モデルは基本比較が安定してから
./test.sh matrix --full
```
既定では9条件×11視点．各視点2秒ウォームアップ・4秒測定（描画測定だけで約10分，起動・生成時間は別）．`--warmup 1 --measure 2` は短い予備試験用．`--list` で実行せず条件を確認できる．各条件のCSV，フレーム別CSV，ログ，`combined.csv` と `comparison.csv` は `test-logs/*-matrix-*/` に逐次保存する．実際のターゲット解像度とMSAAをログから確認し，想定外の値や不完全な測定で停止する．比較のFPS比は同一視点の50k基準に対する比で，FPS上限の影響を受ける．

| 条件 | 内容 |
|---|---|
| baseline / baseline_repeat | 3σ，1/255，1280×800，前後で再現性確認 |
| empty | 描画呼び出しを省略（モデル・シェーダ・GPUデータ初期化は行う） |
| radius25 / radius20 | 2.5σ / 2σ，描画品質との交換条件 |
| alpha128 / alpha64 | 1/128 / 1/64，低不透明度の裾を切り捨て |
| tight64 | alpha64と同じ閾値で四角形の範囲も縮小 |
| lowres | 640×400，その他はbaselineと同一 |

`--full` で100k/300k/1Mの基準・2.5σと1920×1080の基準・2.5σを追加．100万はメモリ負荷が大きく，終了コード・ログを確認する．

```
./test.sh sweep 50000 --radius 2.5
./test.sh sweep 50000 --alpha-cutoff 0.015625 --tight-bounds
./test.sh sweep 50000 --no-draw
./test.sh model samples/ViewCheck/torus-face-on.glb --radius 2.5
```

`--tight-bounds` は不透明度が閾値未満となる範囲を四角形の段階から省略する．同じ閾値の通常版との画質は理論上ほぼ同じ（境界の丸め，MSAA等で差が出うる）．追加の頂点演算が必要なため高速化は保証されない．半径の縮小と閾値の引き上げ自体は近似であり，実際のモデルで画質を目視確認する．

### MSAAについて

StereoKit v0.3.11の `StereoKitC/xr_backends/window.cpp` の `window_surface_resize` は8xを固定指定する．https://github.com/StereoKit/StereoKit/blob/v0.3.11/StereoKitC/xr_backends/window.cpp
デスクトップでは `--msaa` を拒否し，変更できたように見せない．XRの手動起動では `--xr --msaa 1` 等を初期化時に要求可能（実際に適用されるかはランタイム依存）．今回の自動sweepはデスクトップ専用で，MSAA比較は未実施．StereoKit本体は改造しない．

今回追加したC#・HLSLは配布側で未コンパイル．prepare後，まず通常の静止・アニメーション表示も再確認する．GPU時間の直接計測・画質の自動評価は未対応．

## v0.1.3 release regression

Run `./test.sh prepare`, `python3 tools/check-projection-math.py`, `python3 tools/check-view-selection.py` and `make quest-apk`. Check normal Linux static/animated GLB, normal Quest model and panel interaction, Exit/relaunch and system-menu resume, and fixed-view Quest preview at 50k/2σ. A build or static check does not replace these hardware checks. See README.md for generating preview subsets. The view-selection experiment supports verified reference reuse and resume; generic reference-matrix captures do not automatically ignore process failures.

## v0.1.4 release regression

See [v0.1.4 release checklist](docs/V014-RELEASE-CHECK.md). `make release-check` runs non-device regressions; `make quest-apk` builds the release candidate. Manual device verification is separate.

## v0.1.5 general dynamic viewer

`make dynamic-test` checks dynamic launch flags, supported camera-sidecar transfer via mock ADB, and independent scale/intrinsics/level-placement math (Python only). `make test` adds Screen Area, transform, empty-selection, settings, cancellation, camera importer, Home and local-model discovery CoreSmoke cases. `make release-check` also builds LibraryHost. See [release checks](docs/V015-RELEASE-CHECK.md) for final Linux and Quest testing; no new on-device numbers are claimed by these checks.

## v0.1.7 release regression

`make release-check` includes the dev6/7/8 independent math and mock launch tests, CoreSmoke preset/backward compatibility and selection parity, library build, scene and GaussianArt checks. See [v0.1.7 checklist](docs/V017-RELEASE-CHECK.md) and [observational Quest results](docs/V017-SELECTION.md). The release preparation environment does not have .NET/Android SDK or a Quest headset; local compilation, C# tests and the exact final APK device checks are mandatory before publication.

## v0.1.8 preset and refactoring regression

`make viewer-scene-test` checks the actual preset definitions, settings roundtrip, custom detection and total-cap headroom, in addition to the existing scene tests. CoreSmoke runs the separated prediction, prefetch, fast kernel, fixed heap and Jacobian groups in the original order, including optional model benchmarks. `make release-check` is required before publishing. See [release checklist](docs/V018-RELEASE-CHECK.md) and [refactoring notes](docs/V018-REFACTORING.md).

## v0.1.9 SPZ regression

Run `make spz-test`, `make release-check`, and the official-reference / fresh-process load benchmarks in [V019-DEV2-SPZ](docs/V019-DEV2-SPZ.md). Linux/Quest GPU and repeated-load checks remain manual.

See [release checklist](docs/V019-RELEASE-CHECK.md) and [measured results](docs/V019-RESULTS.md). The release preparation also runs the synthetic SH0–4 official reference parity check.

## v0.2.0 remote regression

`make remote-test` (also in `make release-check`) validates the server-produced JWS fixture, trust policies, tamper rejection, cache and transport checks. See [release checklist](docs/V021-RELEASE-CHECK.md) for Linux and Quest final-build checks. Developer v0.2.0 remote display passed. v0.2.1 uses SurfaceArea fixed selection; reduced budgets still lose detail.

## Object quality (v0.2.1)

`make viewer-scene-test`, `make test`, and `make object-experiment-settings-test` cover choice boundaries, source metadata and ranking, and mock ADB settings. See [Object quality](docs/V021-OBJECT-QUALITY.md) and the final-build checklist.
