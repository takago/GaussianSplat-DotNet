using System.Numerics;
using System.Diagnostics;

namespace GaussianSplat.Core;

public readonly record struct SceneMergeStats(int Input, int Output, int Target, int Passes, int AlphaClamped, double Milliseconds, string Sha256);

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
    private static bool Compatible(Gaussian a,Gaussian b) {
        var ca=a.Rgba;var cb=b.Rgba;
        if(MathF.Max(MathF.Abs(ca.X-cb.X),MathF.Max(MathF.Abs(ca.Y-cb.Y),MathF.Abs(ca.Z-cb.Z)))>.075f||MathF.Abs(ca.W-cb.W)>.25f||ca.W<=0||cb.W<=0)return false;
        var p=Shape(a);var q=Shape(b);var d=b.Center-a.Center;
        if(!(p.Short>0&&q.Short>0)||Math.Max(p.Long,q.Long)>2.5f*Math.Min(p.Long,q.Long))return false;
        // Very close non-planar duplicates are allowed; otherwise require thin, aligned surfaces.
        if(d.LengthSquared()<=.1225f*MathF.Pow(Math.Min(p.Short,q.Short),2))return true;
        return p.Short<=.65f*p.Mid&&q.Short<=.65f*q.Mid&&MathF.Abs(Vector3.Dot(p.Normal,q.Normal))>=.96f
            &&MathF.Abs(Vector3.Dot(d,p.Normal))<=1.25f*Math.Min(p.Short,q.Short)
            &&MathF.Abs(Vector3.Dot(d,q.Normal))<=1.25f*Math.Min(p.Short,q.Short)
            &&d.LengthSquared()<=4*MathF.Pow(Math.Min(p.Mid,q.Mid),2);
    }
    // Moment matching, symmetric Jacobi eigenvectors. Returns orthogonal covariance axes.
    private static bool Combine(Gaussian a,Gaussian b,out Gaussian result,out bool clamped) {
        result=default;clamped=false;
        double ma=Area(a)*a.Rgba.W,mb=Area(b)*b.Rgba.W,total=ma+mb;
        if(!(total>0)||!double.IsFinite(total))return false;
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
        if(!(m[0]>0&&m[4]>0&&m[8]>0))return false;
        var axisX=Axis(e,0,m[0]);var axisY=Axis(e,1,m[4]);var axisZ=Axis(e,2,m[8]);
        var rgba=a.Rgba*(float)w+b.Rgba*(float)v;
        var g=new Gaussian(center,axisX,axisY,axisZ,rgba);var shape=Shape(g);
        var sa=Shape(a);var sb=Shape(b);
        // Bound thickness and spatial growth, including repeated merges.
        if(!float.IsFinite(shape.Long)||shape.Short>1.35f*Math.Max(sa.Short,sb.Short)||shape.Long>1.8f*Math.Max(sa.Long,sb.Long))return false;
        double area=Area(g),alpha=total/area;
        if(!(area>0)||!double.IsFinite(alpha)||alpha<=0)return false;
        // Approximate integrated alpha-area preservation, not exact compositing.
        clamped=alpha>1;rgba.W=(float)Math.Min(1,alpha);result=g with {Rgba=Vector4.Clamp(rgba,Vector4.Zero,Vector4.One)};return true;
    }
    private static Vector3 Axis(ReadOnlySpan<double> e,int i,double lambda) {
        double s=Math.Sqrt(lambda);return new((float)(e[i]*s),(float)(e[3+i]*s),(float)(e[6+i]*s));
    }
    private static void AddOuter(Span<double> m,Vector3 v,double w) {
        double x=v.X,y=v.Y,z=v.Z;m[0]+=w*x*x;m[1]+=w*x*y;m[2]+=w*x*z;m[4]+=w*y*y;m[5]+=w*y*z;m[8]+=w*z*z;m[3]=m[1];m[6]=m[2];m[7]=m[5];
    }
    public static GaussianModel Reduce(GaussianModel input,int target,out SceneMergeStats stats,CancellationToken token=default) {
        token.ThrowIfCancellationRequested();var timer=Stopwatch.StartNew();int original=input.Splats.Length;
        if(target<1||target>original||original>DynamicGaussianSource.MaxRecords)throw new ArgumentOutOfRangeException(nameof(target));
        var current=(Gaussian[])input.Splats.Clone();int passes=0,clamped=0;
        Vector3 lo=current[0].Center,hi=lo;foreach(var g in current){lo=Vector3.Min(lo,g.Center);hi=Vector3.Max(hi,g.Center);}
        double span=Math.Max((double)hi.X-lo.X,Math.Max((double)hi.Y-lo.Y,(double)hi.Z-lo.Z));
        if(!double.IsFinite(span))throw new InvalidDataException("Invalid merge bounds");
        span=Math.Max(span,1e-8);
        // Alternate resolution and offset to reduce voxel-boundary artifacts. At most six passes;
        // each record participates in at most one pair per pass, at most 32 probes per record.
        int[] grids={512,512,256,256,128,128};
        for(int pass=0;pass<grids.Length&&current.Length>target;pass++) {
            token.ThrowIfCancellationRequested();passes++;int n=current.Length,remain=n;int grid=grids[pass];double offset=(pass%2)*.5;
            var heads=new Dictionary<long,int>(Math.Min(n,262144));var next=new int[n];var state=new byte[n]; // 1=used representative, 2=removed
            for(int i=0;i<n&&remain>target;i++) {
                if((i&4095)==0)token.ThrowIfCancellationRequested();var g=current[i];
                long X(float x,float low)=>(long)Math.Clamp(Math.Floor(((double)x-low)/span*grid+offset),0,grid);
                long key=(X(g.Center.X,lo.X)<<20)|(X(g.Center.Y,lo.Y)<<10)|X(g.Center.Z,lo.Z);
                int head=heads.TryGetValue(key,out int h)?h:-1;int j=head,probes=0;bool merged=false;
                while(j>=0&&probes++<32) {
                    if(state[j]==0&&Compatible(current[j],g)&&Combine(current[j],g,out var representative,out bool saturated)) {
                        current[j]=representative;state[j]=1;state[i]=2;remain--;if(saturated)clamped++;merged=true;break;
                    }
                    j=next[j];
                }
                if(!merged){next[i]=head;heads[key]=i;}
            }
            if(remain==n)continue;
            var compact=new Gaussian[remain];int dst=0;for(int i=0;i<n;i++)if(state[i]!=2)compact[dst++]=current[i];
            current=compact;
        }
        token.ThrowIfCancellationRequested();double elapsed=timer.Elapsed.TotalMilliseconds;
        string hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(current.AsSpan()))).ToLowerInvariant();
        stats=new(original,current.Length,target,passes,clamped,elapsed,hash);
        return new(current,input.SourceCount);
    }
}
