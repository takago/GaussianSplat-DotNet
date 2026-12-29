using System.Numerics;

namespace GaussianSplat.Core;

/// <summary>Developer-only post-selection correction. No source mutation or live renderer changes.</summary>
public readonly record struct SceneScaleStats(int Expanded,int GuardLimited,double MeanScale,double MaxScale,double AreaRatio,double AnalysisMilliseconds,double ApplyMilliseconds);

internal static class SceneSizeCorrection
{
    public static SceneCoverageMode BaseMode(SceneCoverageMode mode)=>mode switch {
        SceneCoverageMode.DynamicAdaptive=>SceneCoverageMode.Dynamic,
        SceneCoverageMode.TileWeight2Adaptive or SceneCoverageMode.TileWeight2Tangential or SceneCoverageMode.TileWeight2Structure=>SceneCoverageMode.CenterTileCoverageFineWeight2,
        SceneCoverageMode.TileFineAdaptive=>SceneCoverageMode.CenterTileCoverageFineFast,
        _=>mode
    };
    public static bool Enabled(SceneCoverageMode mode)=>BaseMode(mode)!=mode;
    private const int Grid=64;
    private struct Cell {
        public double Area,Selected;
        public int Count;
        public double X,Y,Z,XX,XY,XZ,YY,YZ,ZZ,R,G,B,Color2;
        public void Add(Vector3 p,Vector4 c,double area,bool structure) {
            Area+=area;Count++;
            if(!structure)return;
            double x=p.X,y=p.Y,z=p.Z;
            X+=x;Y+=y;Z+=z;XX+=x*x;XY+=x*y;XZ+=x*z;YY+=y*y;YZ+=y*z;ZZ+=z*z;
            R+=c.X;G+=c.Y;B+=c.Z;Color2+=(double)c.X*c.X+(double)c.Y*c.Y+(double)c.Z*c.Z;
        }
        public void Accumulate(in Cell c) {
            Area+=c.Area;Selected+=c.Selected;Count+=c.Count;
            X+=c.X;Y+=c.Y;Z+=c.Z;XX+=c.XX;XY+=c.XY;XZ+=c.XZ;YY+=c.YY;YZ+=c.YZ;ZZ+=c.ZZ;
            R+=c.R;G+=c.G;B+=c.B;Color2+=c.Color2;
        }
        public double ColorVariance()=>Math.Max(0,Color2/Count-(R*R+G*G+B*B)/((double)Count*Count));
        public double NormalVarianceRatio(Vector3 normal) {
            double x=X/Count,y=Y/Count,z=Z/Count;
            double xx=Math.Max(0,XX/Count-x*x),yy=Math.Max(0,YY/Count-y*y),zz=Math.Max(0,ZZ/Count-z*z);
            double trace=xx+yy+zz;
            if(trace<1e-12)return 1;
            double a=normal.X,b=normal.Y,c=normal.Z;
            return Math.Max(0,(a*a*xx+b*b*yy+c*c*zz+2*(a*b*(XY/Count-x*y)+a*c*(XZ/Count-x*z)+b*c*(YZ/Count-y*z)))/trace);
        }
    }
    public static SceneScaleStats Apply(Gaussian[] source,int[] ids,Gaussian[] output,int eligible,SceneCoverageMode mode,ReferenceCamera camera,bool guard,CancellationToken token) {
        token.ThrowIfCancellationRequested();
        if(!Enabled(mode)||ids.Length>=eligible)return new(0,0,1,1,1,0,0);
        bool structure=mode==SceneCoverageMode.TileWeight2Structure;
        bool tangent=structure||mode==SceneCoverageMode.TileWeight2Tangential;
        double cap=structure?1.5:2;
        var watch=System.Diagnostics.Stopwatch.StartNew();
        Vector3 lo=source[0].Center,hi=lo;
        for(int i=0;i<source.Length;i++) {if((i&4095)==0)token.ThrowIfCancellationRequested();lo=Vector3.Min(lo,source[i].Center);hi=Vector3.Max(hi,source[i].Center);}
        double span=Math.Max((double)hi.X-lo.X,Math.Max((double)hi.Y-lo.Y,(double)hi.Z-lo.Z));
        if(!(span>0)||!double.IsFinite(span))return new(0,0,1,1,1,watch.Elapsed.TotalMilliseconds,0);
        Vector3 Point(Vector3 p)=>new((float)(((double)p.X-lo.X)/span),(float)(((double)p.Y-lo.Y)/span),(float)(((double)p.Z-lo.Z)/span));
        int Axis(float x)=>Math.Clamp((int)(x*Grid),0,Grid-1);
        int Index(Vector3 p)=>(Axis(p.X)*Grid+Axis(p.Y))*Grid+Axis(p.Z);
        // Sparse source cells. Only this static experiment allocates these data.
        var cells=new Dictionary<int,Cell>();
        for(int i=0;i<source.Length;i++) {
            if((i&4095)==0)token.ThrowIfCancellationRequested();
            ref readonly var g=ref source[i];var p=Point(g.Center);int k=Index(p);
            cells.TryGetValue(k,out var cell);cell.Add(p,g.Rgba,GaussianSelection.SurfaceArea(g),structure);cells[k]=cell;
        }
        foreach(int id in ids) {token.ThrowIfCancellationRequested();int k=Index(Point(source[id].Center));var cell=cells[k];cell.Selected+=GaussianSelection.SurfaceArea(source[id]);cells[k]=cell;}
        double analysis=watch.Elapsed.TotalMilliseconds;watch.Restart();
        // Reuse neighborhood moments across selected Gaussians in the same cell.
        var local=new Dictionary<int,Cell>();int expanded=0,limited=0;double sum=0,max=1,areaBefore=0,areaAfter=0;
        for(int i=0;i<ids.Length;i++) {
            if((i&4095)==0)token.ThrowIfCancellationRequested();
            ref readonly var g=ref source[ids[i]];int k=Index(Point(g.Center));
            if(!local.TryGetValue(k,out var c)) {
                int x=k/(Grid*Grid),y=k/Grid%Grid,z=k%Grid;
                for(int a=Math.Max(0,x-1);a<=Math.Min(Grid-1,x+1);a++)
                for(int b=Math.Max(0,y-1);b<=Math.Min(Grid-1,y+1);b++)
                for(int d=Math.Max(0,z-1);d<=Math.Min(Grid-1,z+1);d++)
                    if(cells.TryGetValue((a*Grid+b)*Grid+d,out var n))c.Accumulate(n);
                local.Add(k,c);
            }
            double scale=c.Selected>0?Math.Clamp(Math.Sqrt(c.Area/c.Selected),1,cap):1;
            float a2=g.AxisX.LengthSquared(),b2=g.AxisY.LengthSquared(),c2=g.AxisZ.LengthSquared();
            int shortest=b2<a2?1:0;if(c2<Math.Min(a2,b2))shortest=2;
            float smallest=Math.Min(a2,Math.Min(b2,c2)),largest=Math.Max(a2,Math.Max(b2,c2));
            bool flat=smallest>0&&smallest*2.25f<largest;
            if(structure) {
                // Conservative proxy: local center covariance along the shortest axis,
                // plus color variance. No claim of true normals or occlusion awareness.
                var n=shortest==0?g.AxisX:shortest==1?g.AxisY:g.AxisZ;
                if(!flat||c.Count<8||c.ColorVariance()>.015||c.NormalVarianceRatio(Vector3.Normalize(n))>.08)scale=1;
            }
            double before=scale;
            if(guard&&scale>1)scale=Math.Min(scale,GuardScale(g,camera));
            if(scale+1e-6<before)limited++;
            float f=(float)scale;var o=output[i];bool preserve=tangent&&flat;
            var xAxis=o.AxisX*(preserve&&shortest==0?1:f);
            var yAxis=o.AxisY*(preserve&&shortest==1?1:f);
            var zAxis=o.AxisZ*(preserve&&shortest==2?1:f);
            areaBefore+=GaussianSelection.SurfaceArea(o);
            if(f>1&&float.IsFinite(xAxis.LengthSquared())&&float.IsFinite(yAxis.LengthSquared())&&float.IsFinite(zAxis.LengthSquared())) {
                output[i]=new(o.Center,xAxis,yAxis,zAxis,o.Rgba);expanded++;sum+=f;max=Math.Max(max,f);
            } else sum+=1;
            areaAfter+=GaussianSelection.SurfaceArea(output[i]);
        }
        token.ThrowIfCancellationRequested();return new(expanded,limited,sum/ids.Length,max,areaBefore>0?areaAfter/areaBefore:1,analysis,watch.Elapsed.TotalMilliseconds);
    }
    // Largest projected covariance eigenvalue in pixel units. Uniform scale
    // bounds tangential dilation as well (PSD ordering). Leave a 1% margin.
    internal static double GuardScale(Gaussian g,ReferenceCamera c) {
        var p=g.Center-c.Position;
        double z=Vector3.Dot(p,c.Forward),x=Vector3.Dot(p,c.Right),y=Vector3.Dot(p,c.Down);
        if(!(z>0)||!double.IsFinite(z))return 1;
        double xx=0,xy=0,yy=0;
        void Add(Vector3 axis) {
            double dz=Vector3.Dot(axis,c.Forward);
            double u=c.Fx*(Vector3.Dot(axis,c.Right)-x/z*dz)/z;
            double v=c.Fy*(Vector3.Dot(axis,c.Down)-y/z*dz)/z;
            xx+=u*u;xy+=u*v;yy+=v*v;
        }
        Add(g.AxisX);Add(g.AxisY);Add(g.AxisZ);
        double lambda=.5*(xx+yy+Math.Sqrt((xx-yy)*(xx-yy)+4*xy*xy));
        return lambda>0&&double.IsFinite(lambda)?Math.Max(1,.198*Math.Min(c.Width,c.Height)/Math.Sqrt(lambda)):1;
    }
}
