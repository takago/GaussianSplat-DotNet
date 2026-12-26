namespace GaussianSplat.Core;

public enum GaussianSampling { Uniform, Opacity, Prefix, Importance }

// Bounded selection: weighted random opacity or highest alpha * volume.
// Output in source order; neither mode is a view-dependent LOD.
internal sealed class GaussianSelection
{
    private readonly int limit;
    private readonly GaussianSampling mode;
    private readonly List<Gaussian> values;
    private readonly PriorityQueue<(int Index, Gaussian Value),(double Score,int Tie)>? heap;
    public GaussianSelection(int limit,GaussianSampling mode,bool limited) {
        this.limit=limit; this.mode=mode;
        bool ranked=limited && (mode is GaussianSampling.Opacity or GaussianSampling.Importance);
        values=new List<Gaussian>(ranked?0:limit);
        if(ranked)heap=new();
    }
    public void Add(int index,Gaussian g) {
        if(heap==null){values.Add(g);return;}
        // Efraimidis-Spirakis: exponential race, smaller key wins. Hash is independent of source order.
        uint h=unchecked((uint)index+0x9e3779b9u);
        unchecked {h=(h^(h>>16))*0x85ebca6bu;h=(h^(h>>13))*0xc2b2ae35u;h^=h>>16;}
        double u=(h+.5)/4294967296.0;
        double score=mode==GaussianSampling.Importance
            ? Importance(g) : Math.Log(u)/Math.Max(g.Rgba.W,.01f);
        var priority=(score,-index); // larger wins; earlier source index breaks ties
        if(heap.Count<limit)heap.Enqueue((index,g),priority);
        else if(heap.TryPeek(out _,out var worst)&&priority.CompareTo(worst)>0){heap.Dequeue();heap.Enqueue((index,g),priority);}
    }
    internal static double Importance(Gaussian g) => g.Rgba.W * Volume(g);
    internal static double ImportanceArea(Gaussian g) => g.Rgba.W * Math.Pow(Volume(g), 2.0/3.0);
    // Sum of three principal-plane projected areas (pi omitted), not exact ellipsoid surface area.
    // Cross products keep the metric rotation-invariant, with double intermediate arithmetic.
    internal static double SurfaceArea(Gaussian g) => g.Rgba.W * (CrossLength(g.AxisX,g.AxisY)
        + CrossLength(g.AxisY,g.AxisZ) + CrossLength(g.AxisZ,g.AxisX));
    private static double CrossLength(System.Numerics.Vector3 a,System.Numerics.Vector3 b) {
        double x=(double)a.Y*b.Z-(double)a.Z*b.Y;
        double y=(double)a.Z*b.X-(double)a.X*b.Z;
        double z=(double)a.X*b.Y-(double)a.Y*b.X;
        return Math.Sqrt(x*x+y*y+z*z);
    }
    private static double Volume(Gaussian g) {
        // Absolute determinant of A = R diag(sigma); double avoids float overflow.
        var a=g.AxisX;var b=g.AxisY;var c=g.AxisZ;
        double volume=Math.Abs((double)a.X*((double)b.Y*c.Z-(double)b.Z*c.Y)
            +(double)a.Y*((double)b.Z*c.X-(double)b.X*c.Z)
            +(double)a.Z*((double)b.X*c.Y-(double)b.Y*c.X));
        return volume;
    }
    public Gaussian[] Finish()=>heap==null?values.ToArray():heap.UnorderedItems.Select(x=>x.Element).OrderBy(x=>x.Index).Select(x=>x.Value).ToArray();
}
