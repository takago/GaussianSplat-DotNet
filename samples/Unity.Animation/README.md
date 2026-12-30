# Unity.Animation (preview)

Load and play the project's animated Gaussian GLBs in Unity 6 URP, using shared Core code. See [Unity setup and tests](../../docs/UNITY-DEV1.md).

```sh
dotnet run -c Release --project tests/UnityCoreParity -- samples/GLB
bash samples/Unity.Animation/install.sh /path/to/UnityProject
```

Create a Universal 3D project and install `com.unity.nuget.newtonsoft-json` first. After installation use GaussianSplat > Samples > Robot animation, then Play. Desktop first; no verified Quest support yet.

## 日本語

Unity 6000.7でUniversal 3D（URP）プロジェクトを作成し，Package Managerで `com.unity.nuget.newtonsoft-json`（3.2.2推奨）を導入します．Unityを閉じ，上の2つのコマンドをリポジトリ直下で実行してください．Unityを開き直し，`GaussianSplat > Samples > Robot animation` を選んでPlayします．ロボット，トーラス，2種類の魔法陣を再生できます．既存のプロジェクト設定は変更しません．初版はLinux等のPC向けであり，Quest・IL2CPPでの動作は未検証です．

## dev2 — Scene preview and asynchronous load

See [dev2 guide](../../docs/UNITY-DEV2.md). Existing installations: close Unity and run
`bash samples/Unity.Animation/install.sh --update /path/to/UnityProject` (preserves script GUIDs, backs up code and models).
The first pose is now previewed in the Scene view. Use Inspector Browse GLB / Refresh preview,
or GameObject > Gaussian Splat > Gaussian Object. For runtime C# use [Unity.Simple](../Unity.Simple/README.md).
