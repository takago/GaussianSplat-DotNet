# Unity.Object — static Gaussian models / 静的3DGS

Use the dev3 installer from `samples/Unity.Animation/install.sh` in an existing Unity 6 URP project.
Choose `GaussianSplat > Samples > Open local Gaussian Object` and open an SPZ v4,
original 3DGS PLY or 32-byte SPLAT. No model conversion/import is required. The Scene view
shows a static preview, and Play loads asynchronously. Use the normal Transform component.
Use the Inspector to change the quality and Refresh preview. Change the quality before Play,
or call `LoadAsync` again to apply a new budget at runtime. Existing GLB animations still work.

For a C# example attach `GaussianObjectExample` to an empty GameObject, assign the shader
and model path, and press Play. The same API as `Unity.Simple` works for static and animated files:

```csharp
var model = await GaussianSplatPlayer.CreateAsync(path, gaussianShader,
    quality: GaussianObjectQuality.Balanced);
model.transform.position = new Vector3(0, 0, 1);
await model.LoadAsync(otherPath);
Destroy(model.gameObject);
```

Preset budgets (per instance): Auto desktop 200k / Android 50k (provisional), Full up to
1,048,576 valid records (reject if more), Ultra 200k, High 100k, Balanced 50k, Fast 30k,
Custom 1..1,048,576 (default 50k to preserve dev2 scenes). This is not measured Quest tuning.
For static objects, the full source is decoded up to 2,097,152 records before ranking and
normalization. The 128-grid LocalCoverageFine ranking and LocalCoverageFineAdaptive correction
are shared with the desktop Core. No correction is applied if all valid records fit.
GLB keeps the existing uniform sampling and node animation, not adaptive selection.

SPZ is decoded to RDF; the default static coordinate setting converts RDF to glTF RUB
before the renderer's Unity Z reflection. PLY/SPLAT are assumed RDF; disable Static Source Rdf
for already RUB data. The setting does not affect GLB. Static source colors use the same sRGB
assumption as the desktop renderer; SH0 only. Editor previews are synchronous, so avoid Full
for very large files until memory and responsiveness have been measured. Runtime CPU decoding
is asynchronous; GPU resource creation and upload are still on the main thread. Full can use
hundreds of MiB of memory and is not appropriate for untested mobile devices. Multiple objects
are supported but not globally per-splat sorted. Android file transport, IL2CPP, OpenXR, and
multi-view display performance are not verified. Use local files on desktop for now.

Installer copies the .NET Standard 2.1 ZstdSharp and Unsafe dependencies from NuGet build output.
Do not copy a second Newtonsoft.Json.dll or replace Unity's BCL. If an existing package imports
an incompatible Unsafe version, inspect Unity's compiler/importer logs and reconcile the project
assembly ownership; do not delete other package DLLs blindly. The installer reports possible
PackageCache conflicts and refuses duplicate DLLs in Assets/Packages outside its managed folder.

## Regression commands (repository root)

```bash
python3 tools/spz-fixtures.py generate test-logs/spz-fixtures
dotnet run -c Release --project tests/UnityCoreParity -- samples/GLB test-logs/spz-fixtures
python3 tools/check-unity-install.py
```

Run the normal desktop `make build` and `make spz-test` as well. The parity test
compares the Unity compatibility assembly to desktop Core for both GLB and static models,
including adaptive ranking/size correction. The installer test uses a fake SDK and does not
prove Unity compilation or managed DLL loading.
