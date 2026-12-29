using GaussianSplat.Core;

namespace GaussianSplat.StereoKit;

// Viewer policy only: the public renderer API and DynamicQuality JSON schema remain unchanged.
internal enum ViewerQualityPreset { Fast, Balanced, High }

/// <summary>Host startup policy for the v0.2.3 interactive Viewer, not library defaults.</summary>
public static class ViewerStartupQuality
{
    public static DynamicQuality Default(bool xr)=>ViewerQualityPresets.Create(ViewerQualityPreset.High,xr);

    /// <summary>Upgrade only exact old viewer presets. Custom settings are not rewritten.</summary>
    public static DynamicQuality Upgrade(DynamicQuality saved,bool xr) {
        var oldFast=DynamicQuality.ViewerDefaults(30_000,xr ? .60f:1f);
        var oldBalanced=DynamicQuality.ViewerDefaults(50_000,xr ? .70f:1f);
        var oldHigh=DynamicQuality.ViewerDefaults(75_000,1f);
        if(saved==oldFast)return ViewerQualityPresets.Create(ViewerQualityPreset.Fast,xr);
        if(saved==oldBalanced||saved==oldHigh)return Default(xr);
        return saved;
    }

    public static DynamicQuality Load(string path,bool xr)=>
        File.Exists(path)?Upgrade(DynamicQuality.Load(path),xr):Default(xr);
}

internal static class ViewerQualityPresets
{
    public static DynamicQuality Create(ViewerQualityPreset preset,bool xr) {
        var (budget,scale)=preset switch {
            ViewerQualityPreset.Fast => (30_000,.60f),
            ViewerQualityPreset.Balanced => (50_000,.75f),
            ViewerQualityPreset.High => (100_000,.75f),
            _ => throw new ArgumentOutOfRangeException(nameof(preset))
        };
        return DynamicQuality.ViewerDefaults(budget,xr?scale:1f) with {
            SceneSelection=SceneSelectionMode.AdaptiveRoundedRect,AdaptiveObjectSelection=true
        };
    }

    // Match the entire record, not just budget/scale: old JSON or explicit CLI
    // overrides can use different selection settings and must not be mislabelled.
    public static string Name(DynamicQuality quality,bool xr) {
        foreach(var preset in Enum.GetValues<ViewerQualityPreset>())
            if(quality==Create(preset,xr))return preset.ToString();
        return "Custom";
    }

    public static int SceneCap(DynamicQuality quality,bool xr) =>
        quality==Create(ViewerQualityPreset.High,xr)?125_000:ViewerSceneBudget.Total(quality.Budget);
}
