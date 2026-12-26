# Sample models / サンプルモデルの表示

Train and Room were successfully viewed on Quest during v0.1.5 development (qualitative developer observations, not a new benchmark). The app does not download or bundle external models. Obtain them on a PC only after confirming that your intended use is permitted. All commands below are examples for users with the necessary rights, not a grant of permission.

train・roomは開発中にQuestで目視確認した外部モデルです．本アプリには同梱せず，アプリ内ダウンロード機能もありません．取得・研究利用・再配布・商用利用の可否はそれぞれ元データとモデルの権利者の条件を確認してください．本リポジトリのMITライセンスが外部モデルに適用されるわけではありません．

## 1. Train — Tanks and Temples

- [Model file (cakewalk/splat-data)](https://huggingface.co/cakewalk/splat-data/blob/main/train.splat) (32.8 MB / 1,026,508 32-byte records).
- [Dataset terms](https://www.tanksandtemples.org/license/) include both CC BY 4.0 wording and restrictive non-commercial research/redistribution language. The [mirror card](https://huggingface.co/cakewalk/splat-data) does not specify a uniform model license. Clarify permissions with the relevant rights holders when needed; do not assume unrestricted commercial use or redistribution.
- The repository contains matching capture-camera metadata adapted from [antimatter15/splat](https://github.com/antimatter15/splat); see [third-party notices](THIRD-PARTY-NOTICES.md). It is intended for the matching train variant only.

Run the following from the GaussianSplat-DotNet repository root. `curl` runs on the PC, not the headset. If you already have the matching files, skip the download.

```sh
mkdir -p "$HOME/Downloads"
curl -fL --retry 3 \
  -o "$HOME/Downloads/train.splat" \
  https://huggingface.co/cakewalk/splat-data/resolve/main/train.splat
# Published model SHA-256 (verify the intended variant):
printf '%s  %s\n' d371f544e9e6a0a10b4a9d75c48d66f3c47f484559c33883c33c97ad7d2aa6af \
  "$HOME/Downloads/train.splat" | sha256sum -c -
cp samples/ViewCheck/train.cameras.json "$HOME/Downloads/train.cameras.json"
```

Linux:

```sh
make build
./run.sh "$HOME/Downloads/train.splat" --dynamic --max 50000 --radius 2 --interval 0.2
```

Quest (build/install once; transfer only when files change):

```sh
make quest-apk
make quest-install
make quest-push-scene MODEL="$HOME/Downloads/train.splat"
make quest-push-scene MODEL="$HOME/Downloads/train.cameras.json"
make quest-start # Select Scene -> train.splat
```

For the independent v0.1.4 performance experiment, transfer both files to the flat root with `make quest-push MODEL=...` and use `make quest-live`. Its preset is 0.5 s and uses the old reference placement; the general dynamic viewer is recommended for normal navigation.

## 2. Room — Mip-NeRF 360

- [Room files](https://huggingface.co/johnowhitaker/gaussian_splatter_models/tree/main/room), a mirror of the trained models from [INRIA/MPII](https://github.com/graphdeco-inria/gaussian-splatting). Use the 7,000-iteration `point_cloud.ply` (about 280 MB) and its `cameras.json` (about 125 kB) from the same directory/revision. The 30,000-iteration version is larger; do not assume it fits the viewer limits.
- [Original Mip-NeRF 360 project](https://jonbarron.info/mipnerf360/), [mirror card](https://huggingface.co/johnowhitaker/gaussian_splatter_models), [INRIA software license](https://github.com/graphdeco-inria/gaussian-splatting/blob/main/LICENSE.md). The latter restricts software use to non-commercial research/evaluation; it does not by itself resolve rights to the dataset or trained model. The mirror does not clearly specify a separate model license. Obtain clarification if required for your use; don't redistribute the files as app assets.

```sh
mkdir -p "$HOME/Downloads"
BASE=https://huggingface.co/johnowhitaker/gaussian_splatter_models/resolve/main/room
curl -fL --retry 3 -o "$HOME/Downloads/room.ply" \
  "$BASE/point_cloud/iteration_7000/point_cloud.ply"
curl -fL --retry 3 -o "$HOME/Downloads/room.cameras.json" \
  "$BASE/cameras.json"
```

These are the paths used in the development test. The camera file listing was rechecked during RC4 preparation; the model binary URL could not be reverified then. If the mirror changes, use its file listing to locate the same version, and keep model and camera data paired. No binary has been downloaded or revalidated in the RC4 preparation environment.

Linux:

```sh
make build
./run.sh "$HOME/Downloads/room.ply" --dynamic --max 50000 --radius 2 --interval 0.2
```

Quest (assuming the APK is installed):

```sh
make quest-push-scene MODEL="$HOME/Downloads/room.ply"
make quest-push-scene MODEL="$HOME/Downloads/room.cameras.json"
make quest-start # Select Scene -> room.ply
```

## 3. In the viewer / ビューワでの操作

1. In the unified Quest viewer, choose **Select Scene**, select the model, confirm its matching `.cameras.json` and load. Camera controls are below the background name. Linux retains the existing load UI.
2. Quality: 50,000 Gaussians, 2.0 sigma, Interval 0.20 s (new default; old saved settings take precedence), Quest 70% fresh render scale. Use Reset quality if necessary; scale changes require restart.
3. Navigation / transform: Previous view / Next view / First view. Use Forward/Back/Left/Right/Up/Down to move, Scene scale to adjust scale and Pitch/Roll for level correction. Return to camera returns to the selected captured viewpoint.
4. Save Home preserves placement per model and mode; Go Home restores it. Overview temporarily shows a miniature view. Models selects another file.
5. For a hand-held model use **Add Object** on Quest and transfer it with `make quest-push-object`. Camera metadata is optional.

カメラ情報がないと空間の内部に適切に配置するのが難しい場合があります．同一座標系のカメラ情報を推奨します．カメラ形式と変換の注意事項は[こちら](CAMERA_FORMATS.md)．Questログは `make quest-log`，終了は `make quest-stop`．

## 4. License and device limits / 注意点

Use only data that you are entitled to obtain and display. Do not republish the third-party model files as part of this project. Cite the original dataset/model authors as required. The local dynamic path currently supports original 3DGS PLY or SPLAT, up to 2,097,152 input records and 300,000 draw budget; actual memory and performance depend on the device. These numbers are limits, not performance guarantees. `room.ply` is not interchangeable with arbitrary files named room.splat; always use matching camera metadata.
