# Camera sidecars / カメラ情報

Standard 3DGS PLY and SPLAT files store Gaussian geometry, color and opacity. They do not normally store the captured camera trajectory/intrinsics, gravity, floor plane or physical scale. Keep the matching camera sidecar separately; the viewer never needs to modify the model file.

一般的な3DGS PLY・SPLATには撮影カメラの位置・向き・焦点距離や重力方向，地面，実寸スケールは含まれません．Sceneとして利用する際は対応するカメラ情報を別途用意してください．Objectなら通常はモデル単体で十分です．

## Discovery and supported formats / 自動探索と対応形式

In the model directory the viewer looks for these names in order. Named sidecars take priority. Generic names are shared and must be associated with the correct model explicitly if several models share a directory. Use `Next camera / none` in Load model to select a matching candidate or no camera.

| Files | Convention / 対応条件 |
|---|---|
| `<stem>.cameras.json`, `cameras.json` | INRIA, OpenCV camera-to-world, width/height/fx/fy/position/rotation |
| `<stem>.transforms.json`, `<stem>.transforms_train.json`, `transforms.json`, `transforms_train.json` | Nerfstudio/NeRF-style OpenGL camera-to-world 4x4 matrices; rigid, centered and undistorted; image w/h and focal or FOV required |
| `images.txt` + `cameras.txt` (same directory or `sparse/0`) | COLMAP text; centered undistorted PINHOLE or SIMPLE_PINHOLE; world-to-camera inverted to camera-to-world |

`CameraImporter` converts the supported transforms and COLMAP input into `ReferenceCamera` (INRIA-style OpenCV camera axes). Converted JSON is cached by source hash and importer version under `camera-cache` in the settings directory. `CameraImporter.Save` can write the common format. Originals are not overwritten. Binary COLMAP, fisheye/distortion, off-center principal points and missing image dimensions are not automatically converted. Camera loading errors are reported; the model can still be loaded without cameras.

### File layout / ファイル配置

```text
models/
  train.splat
  train.cameras.json
  room.ply
  room.cameras.json
  object.splat
```

For another format prefer e.g. `room.transforms.json`. On Linux place the files beside the model. For Quest, transfer the model and sidecar separately from the repository root:

```sh
make quest-push MODEL="$HOME/Downloads/room.ply"
make quest-push MODEL="$HOME/Downloads/room.cameras.json"
# Alternative, only if this transforms file belongs to room:
# make quest-push MODEL="$HOME/Downloads/room.transforms.json"
# COLMAP text alternative (use a single matching pair):
# make quest-push MODEL="$HOME/Downloads/colmap/cameras.txt"
# make quest-push MODEL="$HOME/Downloads/colmap/images.txt"
make quest-dynamic MODEL=room.ply
```

The push target is a flat app model directory. Generic names may overwrite existing files of the same name. Prefer named JSON, and don't mix unrelated COLMAP pairs. For a COLMAP pair, the original binary files must first be exported to text using COLMAP if necessary; the current importer does not read binary data.

## Coordinate systems / 座標系・水平

INRIA and COLMAP use camera-local +X right, +Y down, +Z forward. OpenGL transforms use +X right, +Y up, -Z forward. Conversion flips the local Y/Z axes; it does **not** infer a missing transform between the camera world and Gaussian world. A matching filename is not proof of matching coordinates. Supply poses from the same reconstruction/export or apply its documented world transform first. `--flip-y` disables reference-camera placement in the dynamic viewer.

Scene uses the captured camera position and estimated mean camera up; only the horizontal head heading is aligned, not head pitch/roll. The first camera in the selected sidecar supplies intrinsics for Screen Area selection. Camera-derived up is not measured gravity, and source units are not guaranteed metres. Use Pitch/Roll and Scene scale for corrections. `Save Home` records placement relative to the current horizontal head heading, separately for each model path and Object/Scene mode. It is stored in `homes` under the settings directory, not embedded in the model or camera JSON. `Go Home` restores it; turn off Restore Home to use the original capture view. Without cameras, use Overview and navigation to set a useful Home manually.

カメラ座標系の変換と，モデルの世界座標への登録は別問題です．正規化や回転，原点・スケールが異なる別の復元結果を自動的に合わせることはできません．平均カメラ上方向は地面の法線の推定に過ぎません．必要に応じてPitch/Roll・Scene scaleを調整してSave Homeで保存します．

References: [INRIA 3DGS](https://github.com/graphdeco-inria/gaussian-splatting), [Nerfstudio data conventions](https://docs.nerf.studio/quickstart/data_conventions.html), [COLMAP format](https://colmap.github.io/format.html). See [Train/Room walkthrough](SAMPLE_MODELS.md) and [library guide](LIBRARY.md).

## SPZ v4 candidate / SPZの座標系

Extension-free SPZ is encoded in RUB; the path-based decoder emits RDF (x,-y,-z), transforming orientations consistently. A PLY-to-SPZ conversion performed with the official encoder and `from_coord=RDF` can reuse its original matching RDF-world camera sidecar. For any other source world convention, convert camera world positions and world axes together with model data. CameraImporter continues to handle camera-local axes independently; it must not guess or apply a second SPZ world conversion. A same-name sidecar alone is not proof of alignment. No extensions or high-SH rendering are supported by this candidate.
