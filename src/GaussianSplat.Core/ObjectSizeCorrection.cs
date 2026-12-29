using System.Numerics;

namespace GaussianSplat.Core;

/// <summary>Fixed Object dilation (dev11 opt-in production candidate). Source positions, rotation, color and opacity stay unchanged.
/// Local alpha-area deficit is a proxy, not a visibility or surface-normal estimate.</summary>
internal static class ObjectSizeCorrection
{
    public static bool Enabled(ObjectSelectionMode mode)=>mode is ObjectSelectionMode.LocalCoverageFineScale125
        or ObjectSelectionMode.LocalCoverageFineScale150 or ObjectSelectionMode.LocalCoverageFineScale200
        or ObjectSelectionMode.LocalCoverageFineAdaptive or ObjectSelectionMode.LocalCoverageFineTangential;

    public static void Apply(Gaussian[] source,int[] ids,Gaussian[] output,ObjectSelectionMode mode,CancellationToken token)
    {
        float fixedScale=mode switch {
            ObjectSelectionMode.LocalCoverageFineScale125=>1.25f,
            ObjectSelectionMode.LocalCoverageFineScale150=>1.5f,
            ObjectSelectionMode.LocalCoverageFineScale200=>2f,
            _=>1f
        };
        if(fixedScale>1) {
            for(int i=0;i<output.Length;i++) {
                if((i&4095)==0)token.ThrowIfCancellationRequested();
                output[i]=Scale(output[i],fixedScale,false);
            }
            return;
        }
        const int grid=64;
        Vector3 lo=source[0].Center,hi=lo;
        for(int i=0;i<source.Length;i++) {
            if((i&4095)==0)token.ThrowIfCancellationRequested();
            lo=Vector3.Min(lo,source[i].Center);hi=Vector3.Max(hi,source[i].Center);
        }
        double span=Math.Max((double)hi.X-lo.X,Math.Max((double)hi.Y-lo.Y,(double)hi.Z-lo.Z));
        double inv=span>0?grid/span:0;
        int Axis(float x,float min)=>Math.Clamp((int)(((double)x-min)*inv),0,grid-1);
        int Cell(Vector3 c)=>(Axis(c.X,lo.X)*grid+Axis(c.Y,lo.Y))*grid+Axis(c.Z,lo.Z);
        // Dense arrays are bounded: 2 * 64^3 doubles = 4 MiB.
        var total=new double[grid*grid*grid];var retained=new double[total.Length];
        for(int i=0;i<source.Length;i++) {
            if((i&4095)==0)token.ThrowIfCancellationRequested();
            total[Cell(source[i].Center)]+=GaussianSelection.SurfaceArea(source[i]);
        }
        for(int i=0;i<ids.Length;i++) {
            if((i&4095)==0)token.ThrowIfCancellationRequested();
            ref readonly var g=ref source[ids[i]];retained[Cell(g.Center)]+=GaussianSelection.SurfaceArea(g);
        }
        bool tangential=mode==ObjectSelectionMode.LocalCoverageFineTangential;
        for(int i=0;i<ids.Length;i++) {
            if((i&4095)==0)token.ThrowIfCancellationRequested();
            int c=Cell(source[ids[i]].Center);
            int x=c/(grid*grid),y=c/grid%grid,z=c%grid;
            // Neighborhood reduces hard cell boundaries. Include only actual neighboring cells.
            double a=0,b=0;
            for(int u=Math.Max(0,x-1);u<=Math.Min(grid-1,x+1);u++)
            for(int v=Math.Max(0,y-1);v<=Math.Min(grid-1,y+1);v++)
            for(int w=Math.Max(0,z-1);w<=Math.Min(grid-1,z+1);w++) {
                int j=(u*grid+v)*grid+w;a+=total[j];b+=retained[j];
            }
            // Square root converts area deficit to length; clamp to avoid excessive fill cost.
            float factor=b>0?(float)Math.Clamp(Math.Sqrt(a/b),1,2):1;
            output[i]=Scale(output[i],factor,tangential);
        }
        token.ThrowIfCancellationRequested();
    }

    private static Gaussian Scale(Gaussian g,float factor,bool tangential) {
        var x=g.AxisX;var y=g.AxisY;var z=g.AxisZ;
        // The shortest principal axis is only a proxy for thickness, not a measured normal.
        // For nearly isotropic splats no unique normal exists; use isotropic scaling instead.
        int shortest=0;float a=x.LengthSquared(),b=y.LengthSquared(),c=z.LengthSquared();
        if(b<a)shortest=1;if(c<Math.Min(a,b))shortest=2;
        bool preserve=tangential&&Math.Min(a,Math.Min(b,c))*2.25f<Math.Max(a,Math.Max(b,c));
        var xx=x*(preserve&&shortest==0?1:factor);
        var yy=y*(preserve&&shortest==1?1:factor);
        var zz=z*(preserve&&shortest==2?1:factor);
        if(!float.IsFinite(xx.LengthSquared())||!float.IsFinite(yy.LengthSquared())||!float.IsFinite(zz.LengthSquared()))return g;
        return new(g.Center,xx,yy,zz,g.Rgba);
    }
}
