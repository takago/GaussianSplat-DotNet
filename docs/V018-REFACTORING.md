# v0.1.8 maintenance notes

The base is the published v0.1.7 release, followed by the v0.1.8-dev1 preset changes. No covariance precomputation, SIMD change, spatial acceleration, loader/format change or shader change is included.

| File | Responsibility |
| --- | --- |
| ScreenAreaSelector.cs | Validation, scan, candidate ranking, reserve, export and public entry points |
| ScreenAreaSelector.Legacy.cs | Reference score and directional projection |
| ScreenAreaSelector.Fast.cs | Conservative bounds, covariance guard, shared Jacobian, optimized score paths |
| ViewSelectionResult.cs / SelectionProfile.cs | Result and profiling contracts |
| DynamicSelection.cs | Selection camera and view geometry |
| DynamicQuality.cs / DynamicGaussianSource.cs | Settings and persistence / source loading, normalization and selection |
| DynamicGaussianRenderer.cs | Host lifecycle, settings, GPU draw and disposal |
| DynamicGaussianRenderer.Prediction.cs | Motion estimator, future camera, prediction reporting |
| DynamicGaussianRenderer.Selection.cs | Worker selection, frame preparation, commit and scheduling |
| GaussianRenderStatistics.cs | Public renderer statistics contract |
| tests/CoreSmoke/*Smoke.cs | Independent prediction, prefetch, kernel, heap and Jacobian test groups |

Projection and renderer methods are moved into partial classes, preserving the method bodies and types, not routed through new virtual calls or interface dispatch. DynamicQuality property names, serialization and library defaults are unchanged. Existing benchmark environment variables are retained. The viewer uses the three dev1 presets and leaves stored custom quality valid until the user selects a preset. No performance improvement or regression-free device result is claimed without a device comparison.

See [release checklist](V018-RELEASE-CHECK.md) for the mandatory verification. The preparation environment has no .NET/Android SDK or physical Quest; the local device and C# checks must run before publishing.
