using GaussianSplat.Core;
using StereoKit;
namespace GaussianSplat.Quest;

internal sealed record Loaded(string Path, GaussianModel Model, GltfScene? Scene, GltfPlayer? Player, bool Linearize, Vec3 FitCenter=default, float FitSpan=0, (Vec3 P,Vec3 F,Vec3 U)[]? Views=null);

internal static class QuestModelLoader {
    public static bool Supported(string path)=>Path.GetExtension(path).ToLowerInvariant() is ".splat" or ".ply" or ".spz" or ".glb";
    public static Loaded Read(string path,int max,GaussianSampling sampling) {
        if(Path.GetExtension(path).Equals(".glb",StringComparison.OrdinalIgnoreCase)) {
            var scene=GltfScene.Load(path,max);return new(path,scene.Model,scene,scene.CreatePlayer(.8f),scene.ColorSpace=="srgb_rec709_display");
        }
        var raw=GaussianModel.Load(path,max,sampling);
        var fit=ModelNormalization.Compute(raw,.8f);
        string sidecar=Path.ChangeExtension(path,".cameras.json");
        static Vec3 V(System.Numerics.Vector3 v)=>new(v.X,v.Y,v.Z);
        (Vec3 P,Vec3 F,Vec3 U)[]? views=File.Exists(sidecar)?ReferenceCamera.Load(sidecar).Select(c=>(V(c.Position),V(c.Forward),V(c.Up))).ToArray():
            Path.GetFileName(path).Equals("train.splat",StringComparison.OrdinalIgnoreCase)?QuestReferenceViews.TrainViews:null;
        return new(path,fit.Apply(raw),null,null,true,new Vec3(fit.Center.X,fit.Center.Y,fit.Center.Z),fit.Span,views);
    }
}
