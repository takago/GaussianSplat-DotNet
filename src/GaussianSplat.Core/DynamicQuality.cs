using System.Text.Json;

namespace GaussianSplat.Core;

public enum SceneSelectionMode { ScreenArea, CenterTileCoverageFineWeight2, Weight4, Weight8, CenterFirst50, CenterFirst75, CenterFirst90, ProgressiveRoundedRect, AdaptiveRoundedRect }

/// <summary>Explicit developer comparison modes; existing numeric values remain stable.</summary>
public static class SceneSelectionModes
{
    public static SceneSelectionMode Parse(string name)=>name switch {
        "ScreenArea" => SceneSelectionMode.ScreenArea,
        "Weight2" or "CenterTileCoverageFineWeight2" => SceneSelectionMode.CenterTileCoverageFineWeight2,
        "Weight4" => SceneSelectionMode.Weight4, "Weight8" => SceneSelectionMode.Weight8,
        "CenterFirst50" => SceneSelectionMode.CenterFirst50, "CenterFirst75" => SceneSelectionMode.CenterFirst75,
        "CenterFirst90" => SceneSelectionMode.CenterFirst90,
        "RoundedRect" or "ProgressiveRoundedRect" => SceneSelectionMode.ProgressiveRoundedRect,
        "AdaptiveRoundedRect" => SceneSelectionMode.AdaptiveRoundedRect,
        _ => throw new ArgumentException("Unknown Scene selection mode: "+name)
    };
}

public sealed record DynamicQuality(int Budget=50000, float Radius=2, float IntervalSeconds=.2f,
    float Retention=.15f, float Margin=.15f, float CostPenalty=1, float RenderScale=.75f,
    bool TightBounds=true, bool StaticShader=true, bool Enabled=true, int SchemaVersion=1)
{
    // Opt-in to preserve the v0.1.6 library and saved-settings defaults.
    public bool PrefetchEnabled {get;init;}
    // Explicit library/JSON opt-in. Interactive Viewer presets enable the v0.2.3 algorithms.
    public SceneSelectionMode SceneSelection {get;init;}
    public bool AdaptiveObjectSelection {get;init;}
    // Directional is preferred when prefetch is enabled. Library/old JSON default remains OFF.
    public bool DirectionalPrefetch {get;init;}=true;
    public float PrefetchFraction {get;init;}=.10f;
    public float PredictionGain {get;init;}=.75f;
    public bool ProfileSelection {get;init;}
    // Old JSON and library callers retain the legacy kernel.
    public bool FastSelection {get;init;}
    // Jacobian row reuse; takes precedence over FastSelection.
    public bool JacobianSelection {get;init;}
    [System.Text.Json.Serialization.JsonIgnore]
    public string SelectionKernelName=>JacobianSelection?"jacobian":FastSelection?"fast":"legacy";
    // Independent of the projection kernel; old settings retain the standard queue.
    public bool DedicatedSelectionHeap {get;init;}
    /// <summary>Historical tuning factory for hosts and comparisons. Interactive Viewer applies its own policy.</summary>
    public static DynamicQuality ViewerDefaults(int budget=50000,float renderScale=.75f)=>
        new DynamicQuality(Budget:budget,RenderScale:renderScale) {
            PrefetchEnabled=true,DirectionalPrefetch=true,FastSelection=true,JacobianSelection=true,
            DedicatedSelectionHeap=true,ProfileSelection=false
        };
    public const int MaxBudget=300000;
    public void Validate() {
        static bool In(float v,float a,float b)=>float.IsFinite(v)&&v>=a&&v<=b;
        if(!Enum.IsDefined(SceneSelection)||SchemaVersion!=1||Budget<1||Budget>MaxBudget||!In(Radius,1,3)||!In(IntervalSeconds,.2f,3)||
            !In(Retention,0,1)||!In(Margin,0,.5f)||!In(CostPenalty,0,4)||!In(RenderScale,.5f,1)||
            !In(PrefetchFraction,0,.10f)||!In(PredictionGain,0,1))
            throw new ArgumentException("Invalid dynamic quality settings.");
    }
    public static DynamicQuality Load(string path) {
        var q=JsonSerializer.Deserialize<DynamicQuality>(File.ReadAllText(path))??throw new InvalidDataException("Empty settings");q.Validate();return q;
    }
    public void Save(string path) {
        Validate();path=Path.GetFullPath(path);Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try { File.WriteAllText(tmp,JsonSerializer.Serialize(this,new JsonSerializerOptions{WriteIndented=true}));File.Move(tmp,path,true); }
        finally { if(File.Exists(tmp))File.Delete(tmp); }
    }
}
