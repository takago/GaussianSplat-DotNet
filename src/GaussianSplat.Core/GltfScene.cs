using System.Numerics;
namespace GaussianSplat.Core;

public sealed record GltfNode(string Name, int Parent, Vector3 Translation, Quaternion Rotation, Vector3 Scale, Matrix4x4? Matrix);
public sealed record GltfTrack(int Node, string Path, string Interpolation, float[] Times, Vector4[] Values) {
    public Vector4 Sample(float time) {
        int last=Times.Length-1, stride=Interpolation=="CUBICSPLINE"?3:1, offset=stride==3?1:0;
        if(time<=Times[0]) return Values[offset];
        if(time>=Times[last]) return Values[last*stride+offset];
        int j=Array.BinarySearch(Times,time); if(j>=0) return Values[j*stride+offset];
        j=~j; int i=j-1; float dt=Times[j]-Times[i], u=(time-Times[i])/dt;
        var a=Values[i*stride+offset]; var b=Values[j*stride+offset];
        if(Interpolation=="STEP") return a;
        if(stride==3) {
            float u2=u*u,u3=u2*u;
            var v=(2*u3-3*u2+1)*a+(u3-2*u2+u)*dt*Values[i*3+2]+(-2*u3+3*u2)*b+(u3-u2)*dt*Values[j*3];
            return Path=="rotation"?Vector4.Normalize(v):v;
        }
        if(Path=="rotation") { var q=Quaternion.Slerp(new(a.X,a.Y,a.Z,a.W),new(b.X,b.Y,b.Z,b.W),u); return new(q.X,q.Y,q.Z,q.W); }
        return Vector4.Lerp(a,b,u);
    }
}
public sealed record GltfClip(string Name, GltfTrack[] Tracks) {
    public float Duration => Tracks.Length==0?0:Tracks.Max(t=>t.Times[^1]);
}
/// <summary>Immutable local Gaussian data plus standard glTF node transforms. A scene player owns mutable pose state.</summary>
public sealed class GltfScene {
    public GaussianModel Model { get; }
    public int[] NodeIds { get; }
    public GltfNode[] Nodes { get; }
    public GltfClip[] Clips { get; }
    public string ColorSpace { get; }
    public int MaxShDegree { get; }
    public GltfScene(GaussianModel model,int[] ids,GltfNode[] nodes,GltfClip[] clips,string colorSpace,int maxShDegree) {
        Model=model; NodeIds=ids; Nodes=nodes; Clips=clips; ColorSpace=colorSpace; MaxShDegree=maxShDegree;
    }
    public static GltfScene Load(string path,int maxSplats=100_000)=>GltfLoader.Load(path,maxSplats);
    public GltfPlayer CreatePlayer(float size=0,bool flipY=false)=>new(this,size,flipY);
}
public sealed class GltfPlayer {
    public GltfScene Scene { get; }
    private readonly GltfScene scene;
    private readonly Vector3[] t,s;
    private readonly Quaternion[] q;
    private readonly Matrix4x4[] world;
    private readonly int[] order;
    private readonly Matrix4x4 normalize;
    private readonly Vector3[] lo,hi;
    public Matrix4x4[] Palette { get; }
    public GltfPlayer(GltfScene scene,float size=0,bool flipY=false) {
        if(!float.IsFinite(size)||size<0) throw new ArgumentOutOfRangeException(nameof(size));
        this.scene=scene;Scene=scene; int n=scene.Nodes.Length; t=new Vector3[n];s=new Vector3[n];q=new Quaternion[n];world=new Matrix4x4[n];Palette=new Matrix4x4[n];
        var list=new List<int>(); var state=new byte[n];
        void Visit(int i,int depth) {
            if(depth>256||state[i]==1) throw new InvalidDataException("Invalid node hierarchy (cycle or excessive depth).");
            if(state[i]==2)return;state[i]=1;int p=scene.Nodes[i].Parent;if(p>=0)Visit(p,depth+1);state[i]=2;list.Add(i);
        }
        for(int i=0;i<n;i++)Visit(i,0);order=list.ToArray();
        lo=Enumerable.Repeat(new Vector3(float.PositiveInfinity),n).ToArray();hi=Enumerable.Repeat(new Vector3(float.NegativeInfinity),n).ToArray();
        for(int i=0;i<scene.Model.Splats.Length;i++) { var g=scene.Model.Splats[i];int id=scene.NodeIds[i];
            var r=3*new Vector3(MathF.Sqrt(g.AxisX.X*g.AxisX.X+g.AxisY.X*g.AxisY.X+g.AxisZ.X*g.AxisZ.X),MathF.Sqrt(g.AxisX.Y*g.AxisX.Y+g.AxisY.Y*g.AxisY.Y+g.AxisZ.Y*g.AxisZ.Y),MathF.Sqrt(g.AxisX.Z*g.AxisX.Z+g.AxisY.Z*g.AxisY.Z+g.AxisZ.Z*g.AxisZ.Z));
            lo[id]=Vector3.Min(lo[id],g.Center-r);hi[id]=Vector3.Max(hi[id],g.Center+r);
        }
        normalize=Matrix4x4.Identity; Evaluate(-1,0); var (a,b)=Bounds();var extent=b-a;float span=Math.Max(extent.X,Math.Max(extent.Y,extent.Z));
        if(size>0) normalize=Matrix4x4.CreateTranslation(-(a*.5f+b*.5f))*Matrix4x4.CreateScale(size/Math.Max(span,1e-7f));
        if(flipY) normalize*=Matrix4x4.CreateScale(1,-1,1);
        Evaluate(-1,0);
    }
    public void Evaluate(int clip,double seconds,bool loop=true) {
        if(!double.IsFinite(seconds)||clip< -1||clip>=scene.Clips.Length)throw new ArgumentOutOfRangeException();
        for(int i=0;i<t.Length;i++){var n=scene.Nodes[i];t[i]=n.Translation;s[i]=n.Scale;q[i]=n.Rotation;}
        if(clip>=0) {
            var c=scene.Clips[clip];double d=c.Duration;float time=(float)(d<=0?0:loop?((seconds%d)+d)%d:Math.Clamp(seconds,0,d));
            foreach(var tr in c.Tracks){var v=tr.Sample(time);var xyz=new Vector3(v.X,v.Y,v.Z);switch(tr.Path){case "translation":t[tr.Node]=xyz;break;case "scale":s[tr.Node]=xyz;break;case "rotation":q[tr.Node]=Quaternion.Normalize(new(v.X,v.Y,v.Z,v.W));break;}}
        }
        foreach(int i in order){var n=scene.Nodes[i];var m=n.Matrix??(Matrix4x4.CreateScale(s[i])*Matrix4x4.CreateFromQuaternion(q[i])*Matrix4x4.CreateTranslation(t[i]));world[i]=n.Parent<0?m:m*world[n.Parent];Palette[i]=world[i]*normalize;}
    }
    public (Vector3 Min,Vector3 Max) Bounds() {
        Vector3 a=new(float.PositiveInfinity),b=new(float.NegativeInfinity);
        for(int i=0;i<lo.Length;i++)if(float.IsFinite(lo[i].X))for(int k=0;k<8;k++) {var p=Vector3.Transform(new((k&1)==0?lo[i].X:hi[i].X,(k&2)==0?lo[i].Y:hi[i].Y,(k&4)==0?lo[i].Z:hi[i].Z),Palette[i]);a=Vector3.Min(a,p);b=Vector3.Max(b,p);}
        return(a,b);
    }
    public GaussianModel Snapshot() {
        var a=new Gaussian[scene.Model.Splats.Length];for(int i=0;i<a.Length;i++){var g=scene.Model.Splats[i];var m=Palette[scene.NodeIds[i]];a[i]=new(Vector3.Transform(g.Center,m),Vector3.TransformNormal(g.AxisX,m),Vector3.TransformNormal(g.AxisY,m),Vector3.TransformNormal(g.AxisZ,m),g.Rgba);}return new(a,scene.Model.SourceCount);
    }
}
