using System.Text.Json;
using System.Text.Json.Serialization;

namespace GaussianSplat.Core;

public enum ObjectSelectionMode { Uniform, Importance, FixedScreenArea, Dynamic, Full, ImportanceArea, SurfaceArea, SpatialSurfaceArea, LocalCoverage, LocalCoverageFine, LocalCoverageUltraFine, LocalCoverageFineScale125, LocalCoverageFineScale150, LocalCoverageFineScale200, LocalCoverageFineAdaptive, LocalCoverageFineTangential }

/// <summary>Opt-in development settings; separate from persisted quality presets.</summary>
public sealed record ObjectExperiment(ObjectSelectionMode Mode=ObjectSelectionMode.Uniform, bool MatchDynamicGuard=false)
{
    public const string FileName="object-experiment.json";
    public static ObjectExperiment? LoadOptional(string directory) {
        string path=Path.Combine(directory,FileName);
        if(!File.Exists(path))return null;
        if(new FileInfo(path).Length>4096)throw new InvalidDataException("Object experiment settings exceed 4 KiB.");
        var options=new JsonSerializerOptions { UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow };
        options.Converters.Add(new JsonStringEnumConverter<ObjectSelectionMode>(allowIntegerValues:false));
        var result=JsonSerializer.Deserialize<ObjectExperiment>(File.ReadAllText(path),options)??throw new InvalidDataException("Empty object experiment settings.");
        if(!Enum.IsDefined(result.Mode))throw new InvalidDataException("Invalid object experiment mode.");
        return result;
    }
    // Compatibility helpers for existing developer captures and tests.
    public static ReferenceCamera Camera(DynamicGaussianSource source,float yaw=0,int width=1280,int height=800)
        =>ObjectSelectionPolicy.Camera(source,yaw,width,height);
    public static SelectionCamera SelectionViewFor(DynamicGaussianSource source,ReferenceCamera camera)
        =>ObjectSelectionPolicy.SelectionViewFor(source,camera);
    public static ObjectSelectionResult Select(DynamicGaussianSource source,ObjectSelectionMode mode,DynamicQuality quality,
        float yaw=0,CancellationToken token=default)
        =>ObjectSelectionPolicy.Select(source,mode,quality,yaw,token);
}
