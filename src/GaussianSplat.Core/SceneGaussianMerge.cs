using System.Numerics;
using System.Diagnostics;

namespace GaussianSplat.Core;

public enum SceneMergePolicy { Legacy, Overlap, Wide }
public enum SceneMergeRejection { Used, Color, Alpha, Shape, Orientation, Depth, Distance, Covariance, Growth, Invalid }
public readonly record struct SceneMergeStats(int Input, int Output, int Target, int Passes, int AlphaClamped, double Milliseconds, string Sha256)
{
    public SceneMergePolicy Policy { get; init; }
    public long[]? Rejections { get; init; }
    public long Probes { get; init; }
    public long ProbeLimited { get; init; }
    public bool EarlyStopped { get; init; }
}

/// <summary>Offline diagnostic only. Bounded greedy spatial pairing; never mutates the input.
/// Target is a lower bound on output count, not a guarantee of compression.</summary>
public static class SceneGaussianMerge
{
    private static (float Short, float Mid, float Long, Vector3 Normal) Shape(Gaussian g) {
        var a=g.AxisX;var b=g.AxisY;var c=g.AxisZ;
        if(a.LengthSquared()>b.LengthSquared())(a,b)=(b,a);
        if(b.LengthSquared()>c.LengthSquared())(b,c)=(c,b);
        if(a.LengthSquared()>b.LengthSquared())(a,b)=(b,a);
        float s=a.Length();return(s,b.Length(),c.Length(),s>0?a/s:Vector3.Zero);
    }
    private static double Area(Gaussian g) => (double)Vector3.Cross(g.AxisX,g.AxisY).Length()+Vector3.Cross(g.AxisY,g.AxisZ).Length()+Vector3.Cross(g.AxisZ,g.AxisX).Length();
    private static SceneMergeRejection? Rejection(Gaussian a,Gaussian b) {
        var ca=a.Rgba;var cb=b.Rgba;
        if(MathF.Max(MathF.Abs(ca.X-cb.X),MathF.Max(MathF.Abs(ca.Y-cb.Y),MathF.Abs(ca.Z-cb.Z)))>.075f)return SceneMergeRejection.Color;
        if(MathF.Abs(ca.W-cb.W)>.25f||ca.W<=0||cb.W<=0)return SceneMergeRejection.Alpha;
        var p=Shape(a);var q=Shape(b);var d=b.Center-a.Center;
        if(!(p.Short>0&&q.Short>0)||Math.Max(p.Long,q.Long)>2.5f*Math.Min(p.Long,q.Long))return SceneMergeRejection.Shape;
        if(d.LengthSquared()<=.1225f*MathF.Pow(Math.Min(p.Short,q.Short),2))return null;
        if(!(p.Short<=.65f*p.Mid&&q.Short<=.65f*q.Mid))return SceneMergeRejection.Shape;
        if(!(MathF.Abs(Vector3.Dot(p.Normal,q.Normal))>=.96f))return SceneMergeRejection.Orientation;
        if(!(MathF.Abs(Vector3.Dot(d,p.Normal))<=1.25f*Math.Min(p.Short,q.Short)&&MathF.Abs(Vector3.Dot(d,q.Normal))<=1.25f*Math.Min(p.Short,q.Short)))return SceneMergeRejection.Depth;
        if(!(d.LengthSquared()<=4*MathF.Pow(Math.Min(p.Mid,q.Mid),2)))return SceneMergeRejection.Distance;
        return null;
    }
    // Orthographic projected covariance in the representative tangent plane.
    private readonly record struct Cov2(double Xx,double Xy,double Yy) {
        public double Det=>Xx*Yy-Xy*Xy;
        public static Cov2 operator +(Cov2 a,Cov2 b)=>new(a.Xx+b.Xx,a.Xy+b.Xy,a.Yy+b.Yy);
    }
    private static Cov2 Project(Gaussian g,Vector3 u,Vector3 v) {
        double ax=Vector3.Dot(g.AxisX,u),ay=Vector3.Dot(g.AxisX,v),bx=Vector3.Dot(g.AxisY,u),by=Vector3.Dot(g.AxisY,v),cx=Vector3.Dot(g.AxisZ,u),cy=Vector3.Dot(g.AxisZ,v);
        return new(ax*ax+bx*bx+cx*cx,ax*ay+bx*by+cx*cy,ay*ay+by*by+cy*cy);
    }
    // Integral of alphaA + alphaB - alphaA*alphaB over an infinite plane,
    // divided by the representative Gaussian's unit-alpha integral. Not exact
    // for finite shader radius, perspective, other directions or RGB compositing.
    internal static double OverlapAlpha(Gaussian a,Gaussian b,Gaussian g) {
        var n=Shape(g).Normal;
        var u=Vector3.Normalize(Vector3.Cross(n,MathF.Abs(n.X)<.8f?Vector3.UnitX:Vector3.UnitY));
        var v=Vector3.Cross(n,u);
        var p=Project(a,u,v);var q=Project(b,u,v);var r=Project(g,u,v);var sum=p+q;
        double dp=p.Det,dq=q.Det,dr=r.Det,ds=sum.Det;
        if(!(dp>0&&dq>0&&dr>0&&ds>0))return double.NaN;
        var d=b.Center-a.Center;double x=Vector3.Dot(d,u),y=Vector3.Dot(d,v);
        double exponent=Math.Max(0,(sum.Yy*x*x-2*sum.Xy*x*y+sum.Xx*y*y)/ds);
        double aa=a.Rgba.W,ab=b.Rgba.W;
        double product=Math.Sqrt(dp/ds)*Math.Sqrt(dq)*Math.Exp(-.5*exponent);
        return (aa*Math.Sqrt(dp)+ab*Math.Sqrt(dq)-aa*ab*product)/Math.Sqrt(dr);
    }
    // Moment matching, symmetric Jacobi eigenvectors. Returns orthogonal covariance axes.
    private static SceneMergeRejection? Combine(Gaussian a,Gaussian b,SceneMergePolicy policy,out Gaussian result,out bool clamped) {
        result=default;clamped=false;
        double ma=Area(a)*a.Rgba.W,mb=Area(b)*b.Rgba.W,total=ma+mb;
        if(!(total>0)||!double.IsFinite(total))return SceneMergeRejection.Invalid;
        double w=ma/total,v=mb/total;
        Vector3 d=b.Center-a.Center,center=a.Center+d*(float)v;
        Span<double> m=stackalloc double[9];m.Clear();
        AddOuter(m,a.AxisX,w);AddOuter(m,a.AxisY,w);AddOuter(m,a.AxisZ,w);
        AddOuter(m,b.AxisX,v);AddOuter(m,b.AxisY,v);AddOuter(m,b.AxisZ,v);AddOuter(m,d,w*v);
        Span<double> e=stackalloc double[9];e.Clear();e[0]=e[4]=e[8]=1;
        for(int step=0;step<24;step++) {
            int p=0,q=1;if(Math.Abs(m[2])>Math.Abs(m[1]))q=2;
            if(Math.Abs(m[5])>Math.Abs(m[p*3+q])){p=1;q=2;}
            double off=m[p*3+q],pp=m[p*3+p],qq=m[q*3+q];
            if(Math.Abs(off)<=1e-13*Math.Max(m[0]+m[4]+m[8],1e-30))break;
            double theta=.5*Math.Atan2(2*off,qq-pp),c=Math.Cos(theta),s=Math.Sin(theta);
            for(int k=0;k<3;k++)if(k!=p&&k!=q){double x=m[k*3+p],y=m[k*3+q];m[k*3+p]=m[p*3+k]=c*x-s*y;m[k*3+q]=m[q*3+k]=s*x+c*y;}
            m[p*3+p]=c*c*pp-2*c*s*off+s*s*qq;m[q*3+q]=s*s*pp+2*c*s*off+c*c*qq;m[p*3+q]=m[q*3+p]=0;
            for(int k=0;k<3;k++){double x=e[k*3+p],y=e[k*3+q];e[k*3+p]=c*x-s*y;e[k*3+q]=s*x+c*y;}
        }
        if(!(m[0]>0&&m[4]>0&&m[8]>0))return SceneMergeRejection.Covariance;
        var axisX=Axis(e,0,m[0]);var axisY=Axis(e,1,m[4]);var axisZ=Axis(e,2,m[8]);
        var rgba=a.Rgba*(float)w+b.Rgba*(float)v;
        var g=new Gaussian(center,axisX,axisY,axisZ,rgba);var shape=Shape(g);
        var sa=Shape(a);var sb=Shape(b);
        // Bound thickness and spatial growth, including repeated merges.
        if(!float.IsFinite(shape.Long)||shape.Short>1.35f*Math.Max(sa.Short,sb.Short)||shape.Long>1.8f*Math.Max(sa.Long,sb.Long))return SceneMergeRejection.Growth;
        double area=Area(g),alpha=policy==SceneMergePolicy.Legacy?total/area:OverlapAlpha(a,b,g);
        if(!(area>0)||!double.IsFinite(alpha)||alpha<=0)return SceneMergeRejection.Invalid;
        // Approximate integrated alpha-area preservation, not exact compositing.
        clamped=alpha>1;rgba.W=(float)Math.Min(1,alpha);result=g with {Rgba=Vector4.Clamp(rgba,Vector4.Zero,Vector4.One)};return null;
    }
    private static Vector3 Axis(ReadOnlySpan<double> e,int i,double lambda) {
        double s=Math.Sqrt(lambda);return new((float)(e[i]*s),(float)(e[3+i]*s),(float)(e[6+i]*s));
    }
    private static void AddOuter(Span<double> m,Vector3 v,double w) {
        double x=v.X,y=v.Y,z=v.Z;m[0]+=w*x*x;m[1]+=w*x*y;m[2]+=w*x*z;m[4]+=w*y*y;m[5]+=w*y*z;m[8]+=w*z*z;m[3]=m[1];m[6]=m[2];m[7]=m[5];
    }
    public static GaussianModel Reduce(GaussianModel input,int target,out SceneMergeStats stats,CancellationToken token=default)
        =>Reduce(input,target,SceneMergePolicy.Legacy,out stats,token);
    public static GaussianModel Reduce(GaussianModel input,int target,SceneMergePolicy policy,out SceneMergeStats stats,CancellationToken token=default) {
        token.ThrowIfCancellationRequested();var timer=Stopwatch.StartNew();int original=input.Splats.Length;
        if(target<1||target>original||original>DynamicGaussianSource.MaxRecords)throw new ArgumentOutOfRangeException(nameof(target));
        if(!Enum.IsDefined(policy))throw new ArgumentOutOfRangeException(nameof(policy));
        var current=(Gaussian[])input.Splats.Clone();int passes=0,clamped=0,n=original,low=0;
        bool early=false,legacy=policy==SceneMergePolicy.Legacy;
        long probesTotal=0,probeLimited=0;var rejections=new long[Enum.GetValues<SceneMergeRejection>().Length];
        Vector3 lo=current[0].Center,hi=lo;foreach(var g in current){lo=Vector3.Min(lo,g.Center);hi=Vector3.Max(hi,g.Center);}
        double span=Math.Max((double)hi.X-lo.X,Math.Max((double)hi.Y-lo.Y,(double)hi.Z-lo.Z));
        if(!double.IsFinite(span))throw new InvalidDataException("Invalid merge bounds");
        span=Math.Max(span,1e-8);
        int[] grids=policy==SceneMergePolicy.Wide?new[]{512,512,256,256,128,128,64,64}:new[]{512,512,256,256,128,128};
        int limit=policy==SceneMergePolicy.Wide?64:32;
        // Reuse index storage and compact in place on the new paths. Keep the legacy
        // allocation path as the measured control; input is never mutated.
        Dictionary<long,int>? sharedHeads=legacy?null:new(Math.Min(n,262144));
        int[]? sharedNext=legacy?null:new int[n];byte[]? sharedState=legacy?null:new byte[n];
        for(int pass=0;pass<grids.Length&&n>target;pass++) {
            token.ThrowIfCancellationRequested();passes++;int remain=n;int grid=grids[pass];double offset=(pass%2)*.5;
            var heads=sharedHeads??new Dictionary<long,int>(Math.Min(n,262144));heads.Clear();
            var next=sharedNext??new int[n];var state=sharedState??new byte[n];Array.Clear(state,0,n);
            for(int i=0;i<n&&remain>target;i++) {
                if((i&4095)==0)token.ThrowIfCancellationRequested();var g=current[i];
                long X(float x,float lowBound)=>(long)Math.Clamp(Math.Floor(((double)x-lowBound)/span*grid+offset),0,grid);
                long key=(X(g.Center.X,lo.X)<<20)|(X(g.Center.Y,lo.Y)<<10)|X(g.Center.Z,lo.Z);
                int head=heads.TryGetValue(key,out int h)?h:-1;int j=head,probes=0;bool merged=false;
                while(j>=0&&probes<limit) {
                    probes++;probesTotal++;
                    var reason=state[j]!=0?SceneMergeRejection.Used:Rejection(current[j],g);
                    if(reason==null) {
                        reason=Combine(current[j],g,policy,out var representative,out bool saturated);
                        if(reason==null){current[j]=representative;state[j]=1;state[i]=2;remain--;if(saturated)clamped++;merged=true;break;}
                    }
                    rejections[(int)reason.GetValueOrDefault()]++;j=next[j];
                }
                if(!merged){if(j>=0)probeLimited++;next[i]=head;heads[key]=i;}
            }
            low=(n-remain)*1000L<2L*n?low+1:0;
            if(remain!=n) {
                var compact=legacy?new Gaussian[remain]:current;int dst=0;
                for(int i=0;i<n;i++)if(state[i]!=2)compact[dst++]=current[i];
                current=compact;n=remain;
            }
            // Wide only: after at least four passes, two low-yield passes allow
            // stopping. This heuristic is not a proof that no merges remain.
            if(policy==SceneMergePolicy.Wide&&pass>=3&&low>=2&&n>target&&pass+1<grids.Length){early=true;break;}
        }
        token.ThrowIfCancellationRequested();if(current.Length!=n)Array.Resize(ref current,n);
        double elapsed=timer.Elapsed.TotalMilliseconds;
        string hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(current.AsSpan()))).ToLowerInvariant();
        stats=new(original,current.Length,target,passes,clamped,elapsed,hash){Policy=policy,Rejections=rejections,Probes=probesTotal,ProbeLimited=probeLimited,EarlyStopped=early};
        return new(current,input.SourceCount);
    }
}
