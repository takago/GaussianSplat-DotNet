namespace GaussianSplat.StereoKit;

public enum ViewerDeviceProfile { Baseline, Quest2, Quest3, Quest3S }
public enum ObjectQualityPreset { Fast, Balanced, High, Ultra }

// Independent of Android and StereoKit; shared with CPU-only policy tests.
public static class ViewerObjectQuality
{
    private static ViewerDeviceProfile Identify(string? value)=>value?.Trim().ToLowerInvariant() switch {
        "quest 2" or "meta quest 2" or "oculus quest 2" or "hollywood"=>ViewerDeviceProfile.Quest2,
        "quest 3" or "meta quest 3" or "oculus quest 3" or "eureka"=>ViewerDeviceProfile.Quest3,
        "quest 3s" or "quest 3 s" or "meta quest 3s" or "oculus quest 3s" or "panther"=>ViewerDeviceProfile.Quest3S,
        _=>ViewerDeviceProfile.Baseline
    };
    public static ViewerDeviceProfile Detect(string? model,string? device) {
        var m=Identify(model);var d=Identify(device);
        if(m!=ViewerDeviceProfile.Baseline&&d!=ViewerDeviceProfile.Baseline&&m!=d)return ViewerDeviceProfile.Baseline;
        return m!=ViewerDeviceProfile.Baseline?m:d;
    }
    public static int Multiplier(ViewerDeviceProfile profile)=>profile is ViewerDeviceProfile.Quest3 or ViewerDeviceProfile.Quest3S?2:1;
    public static int Budget(ObjectQualityPreset preset,ViewerDeviceProfile profile)=>(preset switch {
        ObjectQualityPreset.Fast=>30_000,ObjectQualityPreset.Balanced=>50_000,
        ObjectQualityPreset.High=>75_000,ObjectQualityPreset.Ultra=>100_000,
        _=>throw new ArgumentOutOfRangeException(nameof(preset))
    })*Multiplier(profile);
    public static int InitialTotal(ViewerDeviceProfile profile,int sceneStartupBudget)=>
        Math.Max(Budget(ObjectQualityPreset.Ultra,profile),ViewerSceneBudget.Total(sceneStartupBudget));
    public static int EffectiveBudget(ObjectQualityPreset preset,ViewerDeviceProfile profile,int remaining,int? explicitBudget=null)=>
        ViewerSceneBudget.LoadBudget(explicitBudget??Budget(preset,profile),remaining);
}
