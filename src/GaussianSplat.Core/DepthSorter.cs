using System.Numerics;
namespace GaussianSplat.Core;

// Stable four-pass radix sort of IEEE float depth keys. Reusable scratch; not thread-safe.
public sealed class DepthSorter
{
    private readonly uint[] keys;
    private readonly int[] order, scratch;
    private readonly float[] xs,ys,zs,depth;
    private readonly int[] buckets=new int[256];
    private int count;
    public DepthSorter(Gaussian[] data, int capacity=0) {
        capacity=Math.Max(capacity,data.Length);
        keys=new uint[capacity]; order=new int[capacity]; scratch=new int[capacity];
        xs=new float[capacity]; ys=new float[capacity]; zs=new float[capacity]; depth=new float[capacity];
        SetData(data);
    }
    public void SetData(ReadOnlySpan<Gaussian> data) {
        if(data.Length>keys.Length) throw new ArgumentException("Sorter capacity exceeded.");
        count=data.Length;
        for(int i=0;i<count;i++) { var p=data[i].Center; xs[i]=p.X; ys[i]=p.Y; zs[i]=p.Z; }
    }
    public void SetTransformedCenters(ReadOnlySpan<Gaussian> data,ReadOnlySpan<int> ids,ReadOnlySpan<Matrix4x4> palette) {
        if(data.Length>keys.Length||data.Length!=ids.Length)throw new ArgumentException("Invalid scene centers.");count=data.Length;
        for(int i=0;i<count;i++){var p=Vector3.Transform(data[i].Center,palette[ids[i]]);xs[i]=p.X;ys[i]=p.Y;zs[i]=p.Z;}
    }
    private static uint Key(float f) {
        if(float.IsNaN(f)) f=float.PositiveInfinity;
        if(f==0) f=0f; // equal +/- zero
        uint u=unchecked((uint)BitConverter.SingleToInt32Bits(f));
        return (u&0x80000000u)!=0 ? ~u : u^0x80000000u;
    }
    public ReadOnlySpan<int> Sort(Vector3 direction) {
        int i=0;
        if(Vector.IsHardwareAccelerated) {
            var x=new Vector<float>(-direction.X); var y=new Vector<float>(-direction.Y); var z=new Vector<float>(-direction.Z);
            for(;i<=count-Vector<float>.Count;i+=Vector<float>.Count)
                (new Vector<float>(xs,i)*x+new Vector<float>(ys,i)*y+new Vector<float>(zs,i)*z).CopyTo(depth,i);
        }
        for(;i<count;i++) depth[i]=-(xs[i]*direction.X+ys[i]*direction.Y+zs[i]*direction.Z);
        return SortKeys();
    }
    public ReadOnlySpan<int> SortDistance(Vector3 camera) {
        int i=0; if(Vector.IsHardwareAccelerated){var cx=new Vector<float>(camera.X);var cy=new Vector<float>(camera.Y);var cz=new Vector<float>(camera.Z);
            for(;i<=count-Vector<float>.Count;i+=Vector<float>.Count){var x=new Vector<float>(xs,i)-cx;var y=new Vector<float>(ys,i)-cy;var z=new Vector<float>(zs,i)-cz; (-(x*x+y*y+z*z)).CopyTo(depth,i);}}
        for(;i<count;i++){float x=xs[i]-camera.X,y=ys[i]-camera.Y,z=zs[i]-camera.Z;depth[i]=-(x*x+y*y+z*z);}
        return SortKeys();
    }
    private ReadOnlySpan<int> SortKeys(){
        int i;for(i=0;i<count;i++) { keys[i]=Key(depth[i]); order[i]=i; }
        return SortPrepared(count);
    }
    // Only selected indices are sorted. Caller supplies unique indices in source order
    // for the same stable tie ordering as a full sort.
    public ReadOnlySpan<int> SortSubset(Vector3 direction,ReadOnlySpan<int> selected) {
        if(selected.Length>count)throw new ArgumentException("Subset exceeds sorter count.");
        int prev=-1;
        for(int i=0;i<selected.Length;i++) {
            int index=selected[i];
            if(index<=prev||index>=count)throw new ArgumentException("Subset must contain increasing source indices.");
            prev=index;order[i]=index;
            keys[index]=Key(-(xs[index]*direction.X+ys[index]*direction.Y+zs[index]*direction.Z));
        }
        return SortPrepared(selected.Length);
    }
    private ReadOnlySpan<int> SortPrepared(int length) {
        int i;
        int[] src=order,dst=scratch;
        for(int shift=0;shift<32;shift+=8) {
            Array.Clear(buckets,0,buckets.Length);
            for(i=0;i<length;i++) buckets[(int)((keys[src[i]]>>shift)&255)]++;
            int sum=0;
            for(i=0;i<256;i++) { int n=buckets[i]; buckets[i]=sum; sum+=n; }
            for(i=0;i<length;i++) { int index=src[i]; dst[buckets[(int)((keys[index]>>shift)&255)]++]=index; }
            (src,dst)=(dst,src);
        }
        return order.AsSpan(0,length);
    }
    public static void FillIndices(ReadOnlySpan<int> order,Span<uint> indices) {
        if(indices.Length!=order.Length*6) throw new ArgumentException("Invalid index buffer length.");
        for(int i=0;i<order.Length;i++) {
            uint b=checked((uint)order[i]*4); int j=i*6;
            indices[j]=b; indices[j+1]=b+1; indices[j+2]=b+2;
            indices[j+3]=b; indices[j+4]=b+2; indices[j+5]=b+3;
        }
    }
}
