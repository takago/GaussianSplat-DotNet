namespace GaussianSplat.StereoKit;

public enum ViewerDeviceProfile { Baseline, Quest2, Quest3, Quest3S }
public enum ObjectQualityPreset { Fast, Balanced, High, Ultra }

public readonly record struct ObjectQualityChoice(string Label,int Budget);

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
    // Counts are source metadata, not a substitute for loader validation. The
    // largest offered choice is bounded by the device and the remaining total.
    public static ObjectQualityChoice[] Choices(ViewerDeviceProfile profile,int remaining,int? sourceCount,int? explicitBudget=null,bool glb=false) {
        if(remaining is <0 or >ViewerSceneBudget.MaxTotal||explicitBudget is <1 or >ViewerSceneBudget.MaxTotal)
            throw new ArgumentOutOfRangeException();
        if(sourceCount is <=0)sourceCount=null;
        int cap=Math.Min(remaining,Math.Max(Budget(ObjectQualityPreset.Ultra,profile),explicitBudget??0));
        if(cap==0)return [];
        int upper=Math.Min(cap,sourceCount??cap);
        bool full=sourceCount.HasValue&&sourceCount.Value<=cap;
        // GLB is all-or-error, never offer misleading decimation presets.
        if(glb)return sourceCount.HasValue&&!full?[]:[new("Full",upper)];
        var options=new List<ObjectQualityChoice>();
        foreach(var preset in Enum.GetValues<ObjectQualityPreset>()) {
            int n=Budget(preset,profile);
            if(n<upper||n==upper&&!full)options.Add(new(preset.ToString(),n));
        }
        if(explicitBudget is int custom&&custom<=upper&&!(full&&custom==upper)&&!options.Any(o=>o.Budget==custom))
            options.Add(new("Custom",custom));
        if(full)options.Add(new("Full",upper));
        else if(!options.Any(o=>o.Budget==upper))options.Add(new("Available",upper));
        return options.OrderBy(o=>o.Budget).ToArray();
    }
    public static ObjectQualityChoice? ResolveChoice(ObjectQualityChoice[] choices,ViewerDeviceProfile profile,string preference,int? explicitBudget=null) {
        if(choices.Length==0)return null;
        foreach(var choice in choices)if(choice.Label==preference)return choice;
        int desired=preference switch {
            "Custom"=>explicitBudget??Budget(ObjectQualityPreset.Balanced,profile),
            "Full" or "Available"=>int.MaxValue,
            "Fast"=>Budget(ObjectQualityPreset.Fast,profile),
            "High"=>Budget(ObjectQualityPreset.High,profile),
            "Ultra"=>Budget(ObjectQualityPreset.Ultra,profile),
            _=>Budget(ObjectQualityPreset.Balanced,profile)
        };
        // When the preferred budget no longer fits, choose the largest offered
        // budget at or below it, or the smallest available option.
        var selected=choices[0];
        foreach(var choice in choices)if(choice.Budget<=desired)selected=choice;
        return selected;
    }
}
