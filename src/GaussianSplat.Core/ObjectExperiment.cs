using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Diagnostics;

namespace GaussianSplat.Core;

public enum ObjectSelectionMode { Uniform, Importance, FixedScreenArea, Dynamic, Full, ImportanceArea, SurfaceArea }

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
    // Canonical, reproducible normalized-space view; independent of load latency, head pose and saved Home.
    public static ReferenceCamera Camera(DynamicGaussianSource source,float yaw=0,int width=1280,int height=800) {
        if(!float.IsFinite(yaw)||width<1||height<1)throw new ArgumentException("Invalid object experiment camera.");
        var center=(source.Minimum+source.Maximum)*.5f;var extent=source.Maximum-source.Minimum;
        float distance=Math.Max(.5f,1.5f*Math.Max(extent.X,Math.Max(extent.Y,extent.Z)));
        var rotation=Matrix4x4.CreateRotationY(yaw*MathF.PI/180);
        var right=Vector3.TransformNormal(Vector3.UnitX,rotation);
        var forward=Vector3.TransformNormal(-Vector3.UnitZ,rotation);
        float focal=height*.5f/MathF.Tan(MathF.PI/6);
        return new(FormattableString.Invariant($"object-yaw-{yaw:G}"),width,height,focal,focal,center-forward*distance,right,-Vector3.UnitY,forward);
    }
    public static SelectionCamera SelectionViewFor(DynamicGaussianSource source,ReferenceCamera camera) {
        if(!Matrix4x4.Invert(camera.CameraToWorld,out var view))throw new ArgumentException("Invalid camera.");
        return source.CameraFor(Matrix4x4.Identity,new SelectionView(view,60,camera.Width,camera.Height,.2f,200));
    }
    public static ObjectSelectionResult Select(DynamicGaussianSource source,ObjectSelectionMode mode,DynamicQuality quality,
        float yaw=0,CancellationToken token=default) {
        quality.Validate();token.ThrowIfCancellationRequested();
        if(!Enum.IsDefined(mode))throw new ArgumentException("Invalid selection mode.");
        var watch=Stopwatch.StartNew();int[] ids;int eligible=source.Count;
        if(mode==ObjectSelectionMode.Full&&source.Count>quality.Budget)
            throw new InvalidOperationException($"Full requires {source.Count:N0} valid Gaussians; budget is {quality.Budget:N0}.");
        if((source.Count<=quality.Budget&&mode!=ObjectSelectionMode.Dynamic)||mode==ObjectSelectionMode.Uniform)ids=ViewerRenderPolicy.FixedIds(source.Count,quality.Budget);
        else if(mode is ObjectSelectionMode.Importance or ObjectSelectionMode.ImportanceArea or ObjectSelectionMode.SurfaceArea)
            ids=source.RankedFixedIds(quality.Budget,mode,quality.DedicatedSelectionHeap,token);
        else {
            var result=source.Select(SelectionViewFor(source,Camera(source,mode==ObjectSelectionMode.FixedScreenArea?0:yaw)),quality,token:token);
            ids=result.SourceIds;eligible=result.EligibleCount;
            if(ids.Length==0)throw new InvalidOperationException("No eligible Gaussian in canonical experiment view.");
        }
        token.ThrowIfCancellationRequested();return new(ids,eligible,watch.Elapsed.TotalMilliseconds);
    }
}
public sealed record ObjectSelectionResult(int[] Ids,int Eligible,double Milliseconds);
