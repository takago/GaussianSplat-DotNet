using GaussianSplat.Core;

namespace GaussianSplat.StereoKit;

// Viewer policy only: the public renderer API and DynamicQuality JSON schema remain unchanged.
internal enum ViewerQualityPreset { Fast, Balanced, High }

internal static class ViewerQualityPresets
{
    public static DynamicQuality Create(ViewerQualityPreset preset,bool xr) {
        var (budget,scale)=preset switch {
            ViewerQualityPreset.Fast => (30_000,.60f),
            ViewerQualityPreset.Balanced => (50_000,.70f),
            ViewerQualityPreset.High => (75_000,1f),
            _ => throw new ArgumentOutOfRangeException(nameof(preset))
        };
        return DynamicQuality.ViewerDefaults(budget,xr?scale:1f);
    }

    // Match the entire record, not just budget/scale: old JSON or explicit CLI
    // overrides can use different selection settings and must not be mislabelled.
    public static string Name(DynamicQuality quality,bool xr) {
        foreach(var preset in Enum.GetValues<ViewerQualityPreset>())
            if(quality==Create(preset,xr))return preset.ToString();
        return "Custom";
    }

    public static int SceneCap(DynamicQuality quality,bool xr) =>
        quality==Create(ViewerQualityPreset.High,xr)?100_000:ViewerSceneBudget.Total(quality.Budget);
}
