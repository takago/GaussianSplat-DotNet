using System.Numerics;
namespace GaussianSplat.Core;

// Axis vectors are the columns of R * diag(sigma). Covariance = A*A^T.
public readonly record struct Gaussian(Vector3 Center, Vector3 AxisX, Vector3 AxisY, Vector3 AxisZ, Vector4 Rgba)
{
    public static Gaussian Create(Vector3 center, Vector3 sigma, Quaternion rotation, Vector4 rgba)
    {
        if (!Finite(center) || !Finite(sigma) || sigma.X <= 0 || sigma.Y <= 0 || sigma.Z <= 0 ||
            !float.IsFinite(rotation.LengthSquared()) || !float.IsFinite(rgba.X) || !float.IsFinite(rgba.Y) || !float.IsFinite(rgba.Z) || !float.IsFinite(rgba.W))
            throw new InvalidDataException("Non-finite or invalid Gaussian parameters.");
        rotation = rotation.LengthSquared() > 1e-12f ? Quaternion.Normalize(rotation) : Quaternion.Identity;
        return new(center, Vector3.Transform(Vector3.UnitX * sigma.X, rotation),
            Vector3.Transform(Vector3.UnitY * sigma.Y, rotation), Vector3.Transform(Vector3.UnitZ * sigma.Z, rotation),
            Vector4.Clamp(rgba, Vector4.Zero, Vector4.One));
    }
    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}

public sealed class GaussianModel
{
    public Gaussian[] Splats { get; }
    public int SourceCount { get; }
    public GaussianModel(Gaussian[] splats, int sourceCount = -1)
    {
        if (splats.Length == 0) throw new InvalidDataException("No valid Gaussians.");
        Splats = splats; SourceCount = sourceCount < 0 ? splats.Length : sourceCount;
    }
    public static GaussianModel Load(string path, int maxSplats = 100_000, GaussianSampling sampling=GaussianSampling.Uniform)
    {
        if (Path.GetExtension(path).ToLowerInvariant() is ".glb" or ".gltf") return GltfScene.Load(path,maxSplats).CreatePlayer().Snapshot();
        using var stream = File.OpenRead(path);
        return Path.GetExtension(path).ToLowerInvariant() switch {
            ".ply" => GaussianLoader.ReadPly(stream, maxSplats,sampling),
            ".splat" => GaussianLoader.ReadSplat(stream, maxSplats,sampling),
            _ => throw new NotSupportedException("Supported: original 3DGS .ply, 32-byte .splat, .glb, .gltf.") };
    }
    // Uniform model-space normalization; preserve Gaussian shape and orientation.
    public GaussianModel Fit(float size, bool flipY = false,float trim=0)
    {
        if (!float.IsFinite(size) || size <= 0) throw new ArgumentOutOfRangeException(nameof(size));
        if(!float.IsFinite(trim)||trim<0||trim>=.25f)throw new ArgumentOutOfRangeException(nameof(trim));
        Vector3 lo = Splats[0].Center, hi = lo;
        foreach (var g in Splats) { lo = Vector3.Min(lo,g.Center); hi = Vector3.Max(hi,g.Center); }
        if(trim>0 && Splats.Length>2) {
            var coords=new float[Splats.Length];
            int q=(int)Math.Floor((coords.Length-1)*trim);
            (float,float) Range(Func<Vector3,float> get) { for(int i=0;i<coords.Length;i++)coords[i]=get(Splats[i].Center);Array.Sort(coords);return(coords[q],coords[coords.Length-1-q]); }
            var x=Range(v=>v.X);var y=Range(v=>v.Y);var z=Range(v=>v.Z);
            var a=new Vector3(x.Item1,y.Item1,z.Item1);var b=new Vector3(x.Item2,y.Item2,z.Item2);
            if(Vector3.DistanceSquared(a,b)>1e-14f){lo=a;hi=b;}
        }
        var mid = lo * .5f + hi * .5f;
        var ext = hi - lo;
        float span = Math.Max(ext.X, Math.Max(ext.Y, ext.Z));
        if (!float.IsFinite(span)) throw new InvalidDataException("Model extent overflow.");
        if (span < 1e-7f) span = Math.Max(1e-7f, Math.Max(Splats[0].AxisX.Length(), Math.Max(Splats[0].AxisY.Length(), Splats[0].AxisZ.Length())) * 6);
        float k = size / span;
        var sign = new Vector3(1, flipY ? -1 : 1, 1);
        var result = new Gaussian[Splats.Length];
        for (int i=0;i<result.Length;i++) {
            var g=Splats[i];
            result[i]=new((g.Center-mid)*k*sign,g.AxisX*k*sign,g.AxisY*k*sign,g.AxisZ*k*sign,g.Rgba);
        }
        return new(result,SourceCount);
    }
    public static GaussianModel Demo(int count = 5000)
    {
        var rng = new Random(42); var result = new Gaussian[count];
        for(int i=0;i<count;i++) {
            float u=(float)(rng.NextDouble()*2*Math.PI), v=(float)(rng.NextDouble()*2*Math.PI);
            float r=.15f + .025f*(float)rng.NextDouble();
            var p=new Vector3((.40f+r*MathF.Cos(v))*MathF.Cos(u),r*MathF.Sin(v),(.40f+r*MathF.Cos(v))*MathF.Sin(u));
            var q=Quaternion.CreateFromYawPitchRoll(-u, v, 0);
            var c=new Vector4(.52f+.45f*MathF.Cos(u),.52f+.45f*MathF.Cos(u-2.094f),.52f+.45f*MathF.Cos(u+2.094f),.65f);
            result[i]=Gaussian.Create(p,new(.012f,.022f,.009f),q,c);
        }
        return new(result);
    }
}
