using GaussianSplat.Core;
using StereoKit;
namespace GaussianSplat.Quest;

internal sealed record Loaded(string Path, GaussianModel Model, GltfScene? Scene, GltfPlayer? Player, bool Linearize, Vec3 FitCenter=default, float FitSpan=0);

internal static class QuestModelLoader {
    public static bool Supported(string path)=>Path.GetExtension(path).ToLowerInvariant() is ".splat" or ".ply" or ".glb";
    public static Loaded Read(string path,int max,GaussianSampling sampling) {
        if(Path.GetExtension(path).Equals(".glb",StringComparison.OrdinalIgnoreCase)) {
            var scene=GltfScene.Load(path,max);return new(path,scene.Model,scene,scene.CreatePlayer(.8f),scene.ColorSpace=="srgb_rec709_display");
        }
        var raw=GaussianModel.Load(path,max,sampling);
        var fit=ModelNormalization.Compute(raw,.8f);
        return new(path,fit.Apply(raw),null,null,true,new Vec3(fit.Center.X,fit.Center.Y,fit.Center.Z),fit.Span);
    }
}
