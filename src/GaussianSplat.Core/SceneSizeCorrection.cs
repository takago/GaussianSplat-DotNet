using System.Numerics;

namespace GaussianSplat.Core;

/// <summary>Developer-only post-selection correction. No source mutation or live renderer changes.</summary>
public readonly record struct SceneScaleStats(int Expanded,int GuardLimited,double MeanScale,double MaxScale,double AreaRatio,double AnalysisMilliseconds,double ApplyMilliseconds,bool CacheHit=false,double ProjectedAreaRatio=1);

internal static class SceneSizeCorrection
{
    public static SceneCoverageMode BaseMode(SceneCoverageMode mode)=>mode switch {
        SceneCoverageMode.DynamicAdaptive=>SceneCoverageMode.Dynamic,
        SceneCoverageMode.TileWeight2Adaptive or SceneCoverageMode.TileWeight2Tangential or SceneCoverageMode.TileWeight2Structure or SceneCoverageMode.TileWeight2Soft125 or SceneCoverageMode.TileWeight2Soft150 or SceneCoverageMode.TileWeight2Soft175 or SceneCoverageMode.TileWeight2Relaxed150=>SceneCoverageMode.CenterTileCoverageFineWeight2,
        SceneCoverageMode.TileFineAdaptive=>SceneCoverageMode.CenterTileCoverageFineFast,
        _=>mode
    };
    public static bool Enabled(SceneCoverageMode mode)=>BaseMode(mode)!=mode;
    private const int Grid=64;
    internal struct Cell {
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
    // Immutable after construction; selection-specific area is kept in a separate map.
    internal sealed class Analysis {
        internal readonly Vector3 Lo;
        internal readonly double Span;
        internal readonly Dictionary<int,Cell> Cells;
        internal Analysis(Vector3 lo,double span,Dictionary<int,Cell> cells) {Lo=lo;Span=span;Cells=cells;}
        internal Vector3 Point(Vector3 p)=>new((float)(((double)p.X-Lo.X)/Span),(float)(((double)p.Y-Lo.Y)/Span),(float)(((double)p.Z-Lo.Z)/Span));
        internal int Index(Vector3 p)=>IndexPoint(Point(p));
        internal static int IndexPoint(Vector3 q) {
            static int Axis(float x)=>Math.Clamp((int)(x*Grid),0,Grid-1);
            return (Axis(q.X)*Grid+Axis(q.Y))*Grid+Axis(q.Z);
        }
    }
    private static Analysis Build(Gaussian[] source,bool structure,CancellationToken token) {
        Vector3 lo=source[0].Center,hi=lo;
        for(int i=0;i<source.Length;i++) {if((i&4095)==0)token.ThrowIfCancellationRequested();lo=Vector3.Min(lo,source[i].Center);hi=Vector3.Max(hi,source[i].Center);}
        double span=Math.Max((double)hi.X-lo.X,Math.Max((double)hi.Y-lo.Y,(double)hi.Z-lo.Z));
        var result=new Analysis(lo,span,new Dictionary<int,Cell>());
        if(!(span>0)||!double.IsFinite(span))return result;
        for(int i=0;i<source.Length;i++) {
            if((i&4095)==0)token.ThrowIfCancellationRequested();
            ref readonly var g=ref source[i];var point=result.Point(g.Center);int k=Analysis.IndexPoint(point);
            result.Cells.TryGetValue(k,out var cell);cell.Add(point,g.Rgba,GaussianSelection.SurfaceArea(g),structure);result.Cells[k]=cell;
        }
        token.ThrowIfCancellationRequested();return result;
    }
    private static bool Soft(SceneCoverageMode m)=>m is SceneCoverageMode.TileWeight2Soft125 or SceneCoverageMode.TileWeight2Soft150 or SceneCoverageMode.TileWeight2Soft175 or SceneCoverageMode.TileWeight2Relaxed150;
    // Smoothly reduce confidence as a proxy crosses its permitted interval.
    private static double Fade(double value,double low,double high) {
        if(!double.IsFinite(value))return 0;
        double t=Math.Clamp((high-value)/(high-low),0,1);return t*t*(3-2*t);
    }
    private static double Confidence(Cell c,Vector3 normal,double thicknessRatio,bool relaxed) {
        if(c.Count<8||!double.IsFinite(thicknessRatio))return 0;
        double color=Fade(c.ColorVariance(),.005,relaxed ? .065 : .035);
        double plane=Fade(c.NormalVarianceRatio(Vector3.Normalize(normal)),.025,relaxed ? .20 : .12);
        // Compare shortest with middle axis, not largest: avoid line-like splats.
        double shape=Fade(thicknessRatio,.10,relaxed ? .55 : .40);
        double support=Math.Clamp((c.Count-7)/9.0,0,1);
        return color*plane*shape*support;
    }
    public static SceneScaleStats Apply(Gaussian[] source,int[] ids,Gaussian[] output,int eligible,SceneCoverageMode mode,ReferenceCamera camera,bool guard,ref Analysis? cache,CancellationToken token) {
        token.ThrowIfCancellationRequested();
        if(!Enabled(mode)||ids.Length==0||ids.Length>=eligible)return new(0,0,1,1,1,0,0);
        bool soft=Soft(mode),structure=mode==SceneCoverageMode.TileWeight2Structure;
        bool tangent=soft||structure||mode==SceneCoverageMode.TileWeight2Tangential;
        double cap=mode switch {SceneCoverageMode.TileWeight2Soft125=>1.25,SceneCoverageMode.TileWeight2Soft175=>1.75,SceneCoverageMode.TileWeight2Soft150 or SceneCoverageMode.TileWeight2Relaxed150 or SceneCoverageMode.TileWeight2Structure=>1.5,_=>2};
        var watch=System.Diagnostics.Stopwatch.StartNew();
        // Preserve dev7's cold control; only the new variants retain source moments.
        var cached=soft?Volatile.Read(ref cache):null;bool hit=cached!=null;
        var data=cached??Build(source,structure||soft,token);
        if(soft&&!hit) {token.ThrowIfCancellationRequested();data=Interlocked.CompareExchange(ref cache,data,null)??data;}
        if(data.Cells.Count==0)return new(0,0,1,1,1,watch.Elapsed.TotalMilliseconds,0,hit);
        var cells=data.Cells;int Index(Vector3 p)=>data.Index(p);
        var selected=soft?new Dictionary<int,double>():null;
        foreach(int id in ids) {
            token.ThrowIfCancellationRequested();int k=Index(source[id].Center);double score=GaussianSelection.SurfaceArea(source[id]);
            if(selected!=null) {selected.TryGetValue(k,out double area);selected[k]=area+score;}
            else {var cell=cells[k];cell.Selected+=score;cells[k]=cell;}
        }
        double analysis=watch.Elapsed.TotalMilliseconds;watch.Restart();
        // Reuse neighborhood moments across selected Gaussians in the same cell.
        var local=new Dictionary<int,Cell>();int expanded=0,limited=0;double sum=0,max=1,areaBefore=0,areaAfter=0,projectedBefore=0,projectedAfter=0;
        for(int i=0;i<ids.Length;i++) {
            if((i&4095)==0)token.ThrowIfCancellationRequested();
            ref readonly var g=ref source[ids[i]];int k=Index(g.Center);
            if(!local.TryGetValue(k,out var c)) {
                int x=k/(Grid*Grid),y=k/Grid%Grid,z=k%Grid;
                for(int a=Math.Max(0,x-1);a<=Math.Min(Grid-1,x+1);a++)
                for(int b=Math.Max(0,y-1);b<=Math.Min(Grid-1,y+1);b++)
                for(int d=Math.Max(0,z-1);d<=Math.Min(Grid-1,z+1);d++)
                    {
                    int neighbor=(a*Grid+b)*Grid+d;
                    if(cells.TryGetValue(neighbor,out var n))c.Accumulate(n);
                    if(selected!=null&&selected.TryGetValue(neighbor,out double area))c.Selected+=area;
                }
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
            if(soft) {
                var n=shortest==0?g.AxisX:shortest==1?g.AxisY:g.AxisZ;
                double middle=(double)a2+b2+c2-smallest-largest;
                double confidence=smallest>0&&middle>0?Confidence(c,n,smallest/middle,mode==SceneCoverageMode.TileWeight2Relaxed150):0;
                scale=1+confidence*(scale-1);
            }
            double before=scale;
            if(guard&&scale>1)scale=Math.Min(scale,GuardScale(g,camera));
            if(scale+1e-6<before)limited++;
            float f=(float)scale;var o=output[i];bool preserve=soft||(tangent&&flat);
            var xAxis=o.AxisX*(preserve&&shortest==0?1:f);
            var yAxis=o.AxisY*(preserve&&shortest==1?1:f);
            var zAxis=o.AxisZ*(preserve&&shortest==2?1:f);
            areaBefore+=GaussianSelection.SurfaceArea(o);
            bool applied=f>1&&float.IsFinite(xAxis.LengthSquared())&&float.IsFinite(yAxis.LengthSquared())&&float.IsFinite(zAxis.LengthSquared());
            if(applied) {
                output[i]=new(o.Center,xAxis,yAxis,zAxis,o.Rgba);expanded++;sum+=f;max=Math.Max(max,f);
            } else sum+=1;
            areaAfter+=GaussianSelection.SurfaceArea(output[i]);
            // Sum of un-clipped projected ellipse areas (constant factors cancel).
            // Includes overlap, not true pixel coverage or measured GPU work.
            Footprints(g,camera,applied?f:1,preserve?shortest:-1,out double pa,out double pb);
            projectedBefore+=pa;projectedAfter+=pb;
        }
        token.ThrowIfCancellationRequested();return new(expanded,limited,sum/ids.Length,max,areaBefore>0?areaAfter/areaBefore:1,analysis,watch.Elapsed.TotalMilliseconds,hit,projectedBefore>0?projectedAfter/projectedBefore:1);
    }
    private static void Footprints(Gaussian g,ReferenceCamera c,double scale,int preserve,out double before,out double after) {
        before=after=0;
        var p=g.Center-c.Position;
        double z=Vector3.Dot(p,c.Forward),x=Vector3.Dot(p,c.Right),y=Vector3.Dot(p,c.Down);
        if(!(z>0)||!double.IsFinite(z))return;
        (double U,double V) Project(Vector3 axis) {
            double dz=Vector3.Dot(axis,c.Forward);
            return (c.Fx*(Vector3.Dot(axis,c.Right)-x/z*dz)/z,c.Fy*(Vector3.Dot(axis,c.Down)-y/z*dz)/z);
        }
        var a=Project(g.AxisX);var b=Project(g.AxisY);var d=Project(g.AxisZ);
        double ab=a.U*b.V-a.V*b.U,ad=a.U*d.V-a.V*d.U,bd=b.U*d.V-b.V*d.U;
        double s0=preserve==0?1:scale,s1=preserve==1?1:scale,s2=preserve==2?1:scale;
        double old=Math.Sqrt(ab*ab+ad*ad+bd*bd);ab*=s0*s1;ad*=s0*s2;bd*=s1*s2;
        double next=Math.Sqrt(ab*ab+ad*ad+bd*bd);
        if(double.IsFinite(old)&&double.IsFinite(next)) {before=old;after=next;}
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
