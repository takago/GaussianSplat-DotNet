namespace GaussianSplat.Core;

public enum GaussianSampling { Uniform, Opacity, Prefix }

// Weighted sampling without replacement; bounded memory. No geometry-based preference
// for giant splats. Deterministic per source index, output in source order.
internal sealed class GaussianSelection
{
    private readonly int limit;
    private readonly List<Gaussian> values;
    private readonly PriorityQueue<(int Index, Gaussian Value),double>? heap;
    public GaussianSelection(int limit,GaussianSampling mode,bool limited) {
        this.limit=limit;
        values=new List<Gaussian>(mode==GaussianSampling.Opacity&&limited?0:limit);
        if(mode==GaussianSampling.Opacity&&limited)heap=new();
    }
    public void Add(int index,Gaussian g) {
        if(heap==null){values.Add(g);return;}
        // Efraimidis-Spirakis: exponential race, smaller key wins. Hash is independent of source order.
        uint h=unchecked((uint)index+0x9e3779b9u);
        unchecked {h=(h^(h>>16))*0x85ebca6bu;h=(h^(h>>13))*0xc2b2ae35u;h^=h>>16;}
        double u=(h+.5)/4294967296.0;
        double priority=Math.Log(u)/Math.Max(g.Rgba.W,.01f); // negative, closer to zero wins
        if(heap.Count<limit)heap.Enqueue((index,g),priority);
        else if(heap.TryPeek(out _,out double worst)&&priority>worst){heap.Dequeue();heap.Enqueue((index,g),priority);}
    }
    public Gaussian[] Finish()=>heap==null?values.ToArray():heap.UnorderedItems.Select(x=>x.Element).OrderBy(x=>x.Index).Select(x=>x.Value).ToArray();
}
