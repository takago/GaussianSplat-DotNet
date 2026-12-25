using System.Numerics;
using GaussianSplat.Core;

namespace GaussianArt.Core;

// Keep the original orthogonal axes as sigma + quaternion for lossless GLB export.
public readonly record struct ArtGaussian(Vector3 Center, Vector3 Sigma, Quaternion Rotation, Vector4 Color)
{
    public Gaussian ToGaussian() => Gaussian.Create(Center, Sigma, Rotation, Color);
}

public sealed record ArtNode(string Name, int Parent, Vector3 Translation, Quaternion Rotation,
    Vector3 Scale, ArtGaussian[] Gaussians);

public sealed record ArtScene(ArtNode[] Nodes, GltfClip Clip)
{
    public int GaussianCount => Nodes.Sum(n => n.Gaussians.Length);

    // Optional in-memory preview path for a later host; no GPU or networking here.
    public GltfScene ToGltfScene()
    {
        var splats = new List<Gaussian>(GaussianCount);
        var ids = new List<int>(GaussianCount);
        var nodes = new GltfNode[Nodes.Length];
        for (int i = 0; i < Nodes.Length; i++)
        {
            var n = Nodes[i];
            nodes[i] = new(n.Name, n.Parent, n.Translation, n.Rotation, n.Scale, null);
            foreach (var g in n.Gaussians) { splats.Add(g.ToGaussian()); ids.Add(i); }
        }
        return new(new GaussianModel(splats.ToArray()), ids.ToArray(), nodes, [Clip], "lin_rec709_display", 0);
    }
}
