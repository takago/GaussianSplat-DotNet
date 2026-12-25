using System.Numerics;
using System.Text.Json;

namespace GaussianSplat.Core;

/// <summary>Perspective eye in world coordinates; tangents use +X right, +Y up, -Z forward.
/// Supports asymmetric frusta, including OpenXR. Width/height are per-eye render pixels.</summary>
public readonly record struct PerspectiveView(Matrix4x4 View, float Left, float Right, float Down, float Up,
    int Width, int Height, float Near = .05f, float Far = 200f)
{
    public Matrix4x4 Projection => Matrix4x4.CreatePerspectiveOffCenter(Left*Near,Right*Near,Down*Near,Up*Near,Near,Far);
    public static PerspectiveView Symmetric(Matrix4x4 view, float verticalDegrees, int width, int height, float near=.05f,float far=200f)
    {
        float y=MathF.Tan(verticalDegrees*MathF.PI/360),x=y*width/height;
        return new(view,-x,x,-y,y,width,height,near,far);
    }
    internal static bool Finite(Matrix4x4 m)=>float.IsFinite(m.M11)&&float.IsFinite(m.M12)&&float.IsFinite(m.M13)&&float.IsFinite(m.M14)&&
        float.IsFinite(m.M21)&&float.IsFinite(m.M22)&&float.IsFinite(m.M23)&&float.IsFinite(m.M24)&&
        float.IsFinite(m.M31)&&float.IsFinite(m.M32)&&float.IsFinite(m.M33)&&float.IsFinite(m.M34)&&
        float.IsFinite(m.M41)&&float.IsFinite(m.M42)&&float.IsFinite(m.M43)&&float.IsFinite(m.M44);
    public void Validate() {
        if(Width<=0||Height<=0||!float.IsFinite(Left)||!float.IsFinite(Right)||!float.IsFinite(Down)||!float.IsFinite(Up)||
            !(Right>Left)||!(Up>Down)||!float.IsFinite(Near)||!float.IsFinite(Far)||Near<=0||Far<=Near||
            !Finite(View)||!Matrix4x4.Invert(View,out _))throw new ArgumentException("Invalid perspective view.");
    }
}

/// <summary>Motion measured relative to the model, in degrees and approximate world metres
/// (the viewer uses a rigid, uniformly scaled model transform).</summary>
public readonly record struct SelectionMotion(float AngleDegrees,float DistanceMetres)
{
    public bool IsLarge=>AngleDegrees>=12f||DistanceMetres>=.20f;
    public static SelectionMotion Between(Matrix4x4 oldModel,PerspectiveView[] oldViews,Matrix4x4 model,PerspectiveView[] views) {
        if(oldViews.Length!=views.Length||views.Length==0)return new(180,float.PositiveInfinity);
        float angle=0,distance=0;
        float scale=new Vector3(model.M11,model.M12,model.M13).Length();
        if(!(scale>0)||!float.IsFinite(scale))return new(180,float.PositiveInfinity);
        static float Angle(Vector3 a,Vector3 b)=>MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a),Vector3.Normalize(b)),-1f,1f))*180f/MathF.PI;
        for(int i=0;i<views.Length;i++) {
            if(!Matrix4x4.Invert(oldModel*oldViews[i].View,out var a)||!Matrix4x4.Invert(model*views[i].View,out var b))return new(180,float.PositiveInfinity);
            angle=Math.Max(angle,Math.Max(Angle(new(a.M31,a.M32,a.M33),new(b.M31,b.M32,b.M33)),Angle(new(a.M11,a.M12,a.M13),new(b.M11,b.M12,b.M13))));
            distance=Math.Max(distance,Vector3.Distance(a.Translation,b.Translation)*scale);
        }
        return new(angle,distance);
    }
    // Respect the regular interval for small movements; do not add a full interval
    // after large movements or explicit requests. Only one worker is allowed by the caller.
    public static bool Ready(double elapsed,float interval,bool force,bool live,bool large)=>
        force||elapsed>=interval||(live&&large&&elapsed>=.2);
    public static bool RetainOnEmpty(int previousCount,int budget)=>previousCount>0&&previousCount<=budget;
}

public sealed record DynamicQuality(int Budget=50000, float Radius=2, float IntervalSeconds=.5f,
    float Retention=.15f, float Margin=.15f, float CostPenalty=1, float RenderScale=.75f,
    bool TightBounds=true, bool StaticShader=true, bool Enabled=true, int SchemaVersion=1)
{
    public const int MaxBudget=300000;
    public void Validate() {
        static bool In(float v,float a,float b)=>float.IsFinite(v)&&v>=a&&v<=b;
        if(SchemaVersion!=1||Budget<1||Budget>MaxBudget||!In(Radius,1,3)||!In(IntervalSeconds,.2f,3)||
            !In(Retention,0,1)||!In(Margin,0,.5f)||!In(CostPenalty,0,4)||!In(RenderScale,.5f,1))
            throw new ArgumentException("Invalid dynamic quality settings.");
    }
    public static DynamicQuality Load(string path) {
        var q=JsonSerializer.Deserialize<DynamicQuality>(File.ReadAllText(path))??throw new InvalidDataException("Empty settings");q.Validate();return q;
    }
    public void Save(string path) {
        Validate();path=Path.GetFullPath(path);Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try { File.WriteAllText(tmp,JsonSerializer.Serialize(this,new JsonSerializerOptions{WriteIndented=true}));File.Move(tmp,path,true); }
        finally { if(File.Exists(tmp))File.Delete(tmp); }
    }
}

/// <summary>Full eligible source in original coordinates; normalization is fixed at load. IDs index the retained CPU array.
/// Legacy offline SPLAT original-record IDs and selection are deliberately unchanged.</summary>
public sealed class DynamicGaussianSource
{
    public const int MaxRecords=2_097_152;
    private readonly GaussianModel model;
    public int Count=>model.Splats.Length;
    public int SourceCount=>model.SourceCount;
    public Vector3 Minimum { get; }
    public Vector3 Maximum { get; }
    public ModelNormalization Normalization { get; }
    public Matrix4x4 SourceToNormalized => Matrix4x4.CreateTranslation(-Normalization.Center) *
        Matrix4x4.CreateScale(Normalization.Sign * Normalization.Scale);
    private DynamicGaussianSource(GaussianModel model,float size,bool flip,float trim,CancellationToken token) {
        this.model=model;Normalization=ModelNormalization.Compute(model,size,flip,trim);
        Vector3 lo=new(float.PositiveInfinity),hi=new(float.NegativeInfinity);
        for(int i=0;i<Count;i++) {
            if((i&4095)==0)token.ThrowIfCancellationRequested();
            var center=Normalization.Point(model.Splats[i].Center);lo=Vector3.Min(lo,center);hi=Vector3.Max(hi,center);
        }
        Minimum=lo;Maximum=hi;
    }
    public static DynamicGaussianSource Load(string path,float size=.8f,bool flip=false,float trim=0,CancellationToken token=default) {
        using var s=File.OpenRead(path);
        var m=Path.GetExtension(path).ToLowerInvariant() switch {
            ".splat"=>GaussianLoader.ReadSplat(s,MaxRecords,GaussianSampling.Uniform,token,true),
            ".ply"=>GaussianLoader.ReadPly(s,MaxRecords,GaussianSampling.Uniform,token,true),
            _=>throw new NotSupportedException("Dynamic selection supports SPLAT and original 3DGS PLY.")};
        return new(m,size,flip,trim,token);
    }
    public static DynamicGaussianSource FromModel(GaussianModel model,float size=.8f,bool flip=false,float trim=0,CancellationToken token=default) {
        if(model.Splats.Length>MaxRecords)throw new ArgumentException("Source exceeds record limit");
        return new(new GaussianModel((Gaussian[])model.Splats.Clone(),model.SourceCount),size,flip,trim,token);
    }
    public ViewSelectionResult Select(Matrix4x4 modelToWorld,PerspectiveView[] views,DynamicQuality quality,int[]? previous=null,CancellationToken token=default)
        =>ProjectedAreaSelector.Select(model.Splats,SourceToNormalized * modelToWorld,views,quality,previous,token);
    /// <summary>v0.1.4 selector in original source units and reference intrinsics.
    /// The view pose follows the current head/model placement, not the recorded camera pose.</summary>
    public ReferenceCamera ReferenceView(ReferenceCamera intrinsics, Matrix4x4 modelToWorld, PerspectiveView head) {
        if(!Matrix4x4.Invert(SourceToNormalized * modelToWorld * head.View,out var eyeToSource))
            throw new ArgumentException("Invalid reference view transform.");
        Vector3 Axis(Vector3 v)=>Vector3.Normalize(Vector3.TransformNormal(v,eyeToSource));
        return intrinsics with { Position=eyeToSource.Translation, Right=Axis(Vector3.UnitX),
            Down=Axis(-Vector3.UnitY), Forward=Axis(-Vector3.UnitZ) };
    }
    public ViewSelectionResult SelectReference(ReferenceCamera view,DynamicQuality quality,int[]? previous=null,CancellationToken token=default) {
        quality.Validate();bool stable=previous is {Length:>0};
        return ScreenAreaSelector.Select(model.Splats,view,quality.Budget,quality.Radius,.2,token,null,previous,
            stable?quality.Retention:0,stable?quality.Margin:0,quality.CostPenalty);
    }
    public GaussianModel CreateModel(int[] ids) {
        var selected=new Gaussian[ids.Length];int last=-1;
        for(int i=0;i<ids.Length;i++) { int id=ids[i];if(id<=last||id>=Count)throw new ArgumentException("Invalid source IDs");var g=model.Splats[id];selected[i]=new(Normalization.Point(g.Center),Normalization.Axis(g.AxisX),Normalization.Axis(g.AxisY),Normalization.Axis(g.AxisZ),g.Rgba);last=id; }
        return new(selected,SourceCount);
    }
}

public static class ProjectedAreaSelector
{
    private readonly record struct Eye(Matrix4x4 Clip, PerspectiveView View, double Cap, double Extent);
    public static ViewSelectionResult Select(ReadOnlySpan<Gaussian> splats, Matrix4x4 modelToWorld,
        PerspectiveView[] views, DynamicQuality quality,int[]? previous=null,CancellationToken token=default)
    {
        quality.Validate();if(!PerspectiveView.Finite(modelToWorld))throw new ArgumentException("Invalid model matrix");if(views.Length is <1 or >2)throw new ArgumentException("Expected one or two eyes");
        var eyes=new Eye[views.Length];
        for(int j=0;j<eyes.Length;j++) { var v=views[j];v.Validate();double cap=.2*Math.Min(v.Width,v.Height);eyes[j]=new(modelToWorld*v.View*v.Projection,v,cap*cap,quality.Radius*cap+1e-6); }
        var heap=new PriorityQueue<int,(double Score,int Tie)>(Math.Min(quality.Budget,splats.Length));
        var retained=new uint[(splats.Length+31)/32];if(previous!=null)foreach(int id in previous)if((uint)id<(uint)splats.Length)retained[id>>5]|=1u<<(id&31);
        int eligible=0;
        for(int i=0;i<splats.Length;i++) {
            if((i&4095)==0)token.ThrowIfCancellationRequested();
            var g=splats[i];if(g.Rgba.W<1f/255)continue;
            double best=0,cost=0;
            foreach(var e in eyes) { double s=Score(g,e,quality,out double area);best=Math.Max(best,s);cost+=area/((double)e.View.Width*e.View.Height); }
            if(!(best>0)||!double.IsFinite(best))continue;eligible++;
            best/=1+quality.CostPenalty*cost/(.0005*eyes.Length);
            if((retained[i>>5]&(1u<<(i&31)))!=0)best*=1+quality.Retention;
            var priority=(best,-i);
            if(heap.Count<quality.Budget)heap.Enqueue(i,priority);
            else if(heap.TryPeek(out _,out var worst)&&priority.CompareTo(worst)>0)heap.DequeueEnqueue(i,priority);
        }
        token.ThrowIfCancellationRequested();var ids=heap.UnorderedItems.Select(x=>x.Element).ToArray();Array.Sort(ids);return new(ids,eligible);
    }
    private static double Score(Gaussian g,Eye e,DynamicQuality q,out double footprint) {
        footprint=0;var c=Vector4.Transform(new Vector4(g.Center,1),e.Clip);var v=e.View;
        if(!(c.W>=v.Near&&c.W<=v.Far))return 0;
        double iw=1.0/c.W,nx=c.X*iw,ny=c.Y*iw;
        double cx=(nx+1)*v.Width*.5,cy=(ny+1)*v.Height*.5,mx=v.Width*q.Margin,my=v.Height*q.Margin;
        if(cx+e.Extent< -mx||cx-e.Extent>v.Width+mx||cy+e.Extent< -my||cy-e.Extent>v.Height+my)return 0;
        double xx=0,yy=0,xy=0;
        void Axis(Vector3 a) { var d=Vector4.Transform(new Vector4(a,0),e.Clip);double x=(d.X-nx*d.W)*iw*v.Width*.5,y=(d.Y-ny*d.W)*iw*v.Height*.5;xx+=x*x;yy+=y*y;xy+=x*y; }
        Axis(g.AxisX);Axis(g.AxisY);Axis(g.AxisZ);
        double diff=xx-yy,largest=.5*(xx+yy+Math.Sqrt(diff*diff+4*xy*xy));
        if(!double.IsFinite(largest)||largest>e.Cap)return 0;
        double ex=q.Radius*Math.Sqrt(xx),ey=q.Radius*Math.Sqrt(yy);
        double ix=Math.Max(0,Math.Min(v.Width+mx,cx+ex)-Math.Max(-mx,cx-ex)),iy=Math.Max(0,Math.Min(v.Height+my,cy+ey)-Math.Max(-my,cy-ey));
        double det=Math.Sqrt(Math.Max(0,xx*yy-xy*xy));
        if(ix<=0||iy<=0||!(det>0))return 0;
        footprint=4*q.Radius*q.Radius*det;
        return g.Rgba.W*det*ix/Math.Max(2*ex,1e-20)*iy/Math.Max(2*ey,1e-20);
    }
}
