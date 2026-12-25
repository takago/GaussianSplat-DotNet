using System.Numerics;

namespace GaussianSplat.Core;

/// <summary>Optional uniform grid of source centers. Use only with the immutable source it was built from.
/// Culling uses a conservative expanded frustum: accepted projected sigma cannot exceed the guard.
/// Does not approximate individual scores or change source IDs.</summary>
public sealed class ScreenAreaIndex
{
    private sealed record Cell(Vector3 Min, Vector3 Max, int[] Ids);
    private readonly Cell[] cells;
    public int Count { get; }
    public int CellCount => cells.Length;
    public ScreenAreaIndex(ReadOnlySpan<Gaussian> source, int divisions = 16, CancellationToken token = default)
    {
        if (source.IsEmpty || divisions < 2 || divisions > 64) throw new ArgumentException("Invalid grid dimensions.");
        Count = source.Length;
        Vector3 lo = source[0].Center, hi = lo;
        for (int i = 0; i < source.Length; i++)
        {
            if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
            lo = Vector3.Min(lo, source[i].Center); hi = Vector3.Max(hi, source[i].Center);
        }
        int Bin(float v, float a, float b) => b <= a ? 0 : Math.Clamp((int)(((double)v-a)/((double)b-a)*divisions),0,divisions-1);
        var buckets = new Dictionary<int,List<int>>();
        for (int i = 0; i < source.Length; i++)
        {
            if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
            var p = source[i].Center;
            int key = Bin(p.X,lo.X,hi.X) + divisions*(Bin(p.Y,lo.Y,hi.Y)+divisions*Bin(p.Z,lo.Z,hi.Z));
            if (!buckets.TryGetValue(key,out var ids)) buckets.Add(key,ids = new());
            ids.Add(i);
        }
        var result = new List<Cell>(buckets.Count);
        foreach (var ids in buckets.Values)
        {
            token.ThrowIfCancellationRequested();
            Vector3 min = source[ids[0]].Center, max = min;
            foreach (int i in ids) { min = Vector3.Min(min,source[i].Center); max = Vector3.Max(max,source[i].Center); }
            result.Add(new(min,max,ids.ToArray()));
        }
        cells = result.ToArray();
    }
    internal IEnumerable<int[]> VisibleCells(ReferenceCamera c,double padding,double margin)
    {
        double kx = (c.Width*(.5+margin)+padding)/c.Fx;
        double ky = (c.Height*(.5+margin)+padding)/c.Fy;
        foreach (var cell in cells)
        {
            // Maximum of linear plane over an AABB; roundoff tolerance errs toward inclusion.
            bool Outside(double x,double y,double z,double offset)
            {
                double dx=(double)(x>=0?cell.Max.X:cell.Min.X)-c.Position.X;
                double dy=(double)(y>=0?cell.Max.Y:cell.Min.Y)-c.Position.Y;
                double dz=(double)(z>=0?cell.Max.Z:cell.Min.Z)-c.Position.Z;
                double value=x*dx+y*dy+z*dz+offset;
                double eps=1e-10*(Math.Abs(x*dx)+Math.Abs(y*dy)+Math.Abs(z*dz)+Math.Abs(offset)+1);
                return value < -eps;
            }
            var f=c.Forward; var r=c.Right; var d=c.Down;
            if (Outside(f.X,f.Y,f.Z,-.2) || Outside(-f.X,-f.Y,-f.Z,200) ||
                Outside(kx*f.X+r.X,kx*f.Y+r.Y,kx*f.Z+r.Z,0) || Outside(kx*f.X-r.X,kx*f.Y-r.Y,kx*f.Z-r.Z,0) ||
                Outside(ky*f.X+d.X,ky*f.Y+d.Y,ky*f.Z+d.Z,0) || Outside(ky*f.X-d.X,ky*f.Y-d.Y,ky*f.Z-d.Z,0)) continue;
            yield return cell.Ids;
        }
    }
}
