using System.Numerics;
namespace GaussianSplat.Core;

/// <summary>Uniform fit derived from a Gaussian set; source coordinates remain recoverable.</summary>
public readonly record struct ModelNormalization(Vector3 Center, float Span, float Size, bool FlipY)
{
    public Vector3 Sign => new(1, FlipY ? -1 : 1, 1);
    public float Scale => Size / Span;
    public Vector3 Point(Vector3 source) => (source - Center) * Scale * Sign;
    public Vector3 Axis(Vector3 source) => source * Scale * Sign;
    public GaussianModel Apply(GaussianModel model) {
        var result = new Gaussian[model.Splats.Length];
        for (int i=0; i<result.Length; i++) {
            var g=model.Splats[i];
            result[i]=new(Point(g.Center),Axis(g.AxisX),Axis(g.AxisY),Axis(g.AxisZ),g.Rgba);
        }
        return new(result,model.SourceCount);
    }
    public static ModelNormalization Compute(GaussianModel model,float size,bool flipY=false,float trim=0) {
        var splats=model.Splats;
        if (!float.IsFinite(size) || size <= 0) throw new ArgumentOutOfRangeException(nameof(size));
        if(!float.IsFinite(trim)||trim<0||trim>=.25f)throw new ArgumentOutOfRangeException(nameof(trim));
        Vector3 lo = splats[0].Center, hi = lo;
        foreach (var g in splats) { lo = Vector3.Min(lo,g.Center); hi = Vector3.Max(hi,g.Center); }
        if(trim>0 && splats.Length>2) {
            var coords=new float[splats.Length];
            int q=(int)Math.Floor((coords.Length-1)*trim);
            (float,float) Range(Func<Vector3,float> get) { for(int i=0;i<coords.Length;i++)coords[i]=get(splats[i].Center);Array.Sort(coords);return(coords[q],coords[coords.Length-1-q]); }
            var x=Range(v=>v.X);var y=Range(v=>v.Y);var z=Range(v=>v.Z);
            var a=new Vector3(x.Item1,y.Item1,z.Item1);var b=new Vector3(x.Item2,y.Item2,z.Item2);
            if(Vector3.DistanceSquared(a,b)>1e-14f){lo=a;hi=b;}
        }
        var mid = lo * .5f + hi * .5f;
        var ext = hi - lo;
        float span = Math.Max(ext.X, Math.Max(ext.Y, ext.Z));
        if (!float.IsFinite(span)) throw new InvalidDataException("Model extent overflow.");
        if (span < 1e-7f) span = Math.Max(1e-7f, Math.Max(splats[0].AxisX.Length(), Math.Max(splats[0].AxisY.Length(), splats[0].AxisZ.Length())) * 6);
        return new(mid,span,size,flipY);
    }
}
