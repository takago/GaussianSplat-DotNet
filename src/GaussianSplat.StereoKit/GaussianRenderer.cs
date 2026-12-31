using GaussianSplat.Core;
using StereoKit;
using System.Numerics;
using System.Diagnostics;
namespace GaussianSplat.StereoKit;

/// <summary>All StereoKit calls must be on the frame thread. Static sorts may run on a worker.</summary>
public sealed class GaussianRenderer
{
    public const int MaxGaussians=2_097_152;
    private readonly int Width,PerRow;
    private readonly Mesh mesh;
    private readonly Material material;
    private readonly Tex dataTexture, paletteTexture;
    private GaussianModel model;
    private readonly int[] nodeIds;
    private readonly Color[] palettePixels;
    private readonly bool distanceSort;
    private readonly GltfScene? scene;
    private readonly DepthSorter sorter;
    private Color[]? framePixels;
    private readonly int height,capacity;
    private readonly bool linearize;
    private uint[] indices;
    private Vector3 lastDirection;
    private bool sorted,dirty=true;
    private long lastSortTick;
    private Task<double>? pending;
    public int Count { get; private set; }
    public int LastReferenceDrawCount { get; private set; }
    public double LastCullMilliseconds { get; private set; }
    public double LastSortMilliseconds { get; private set; }
    public double LastUploadMilliseconds { get; private set; }
    public double LastFrameUploadMilliseconds { get; private set; }
    public long CompletedSorts { get; private set; }
    public long IndexUploads { get; private set; }
    public bool AsyncSort { get; set; } = true;
    public bool SortPending => pending!=null;
    public bool CanSetFrameWithoutWaiting => pending==null || pending.IsCompleted;
    public float SortIntervalSeconds { get; set; } = 0.033f;
    public float SortAngleDegrees { get; set; } = 0.5f;
    public Bounds Bounds => mesh.Bounds;
    public void ApplyQuality(RenderQuality quality,int width,int height) {
        SetQuality(quality.Radius,quality.AlphaCutoff,quality.TightBounds);
        SetProjection(width,height,quality.Variance,quality.MaxSigmaPixels,quality.MinOpacity,quality.Scale,quality.Guard);
    }
    /// <summary>Frame-thread only; use the matching rebuilt shader. Does not reselect or upload Gaussians.</summary>
    public void SetAppearance(GaussianAppearance appearance) {
        var p=appearance.Plane;
        material.SetFloat("splat_opacity",appearance.Opacity);
        material.SetFloat("splat_clip_enabled",appearance.ClipEnabled?1:0);
        if(appearance.ClipEnabled) {
            material.SetFloat("splat_clip_x",p.X);material.SetFloat("splat_clip_y",p.Y);
            material.SetFloat("splat_clip_z",p.Z);material.SetFloat("splat_clip_d",p.W);
        }
        if(MathF.Abs(material.GetFloat("splat_opacity")-appearance.Opacity)>1e-6f ||
           MathF.Abs(material.GetFloat("splat_clip_enabled")-(appearance.ClipEnabled?1:0))>1e-6f)
            throw new InvalidOperationException("Appearance shader parameters missing. Run make build.");
    }
    private static Vec3 SKVec(Vector3 v)=>new(v.X,v.Y,v.Z);
    private static Color Axis(Vector3 v,float p)=>new(v.X,v.Y,v.Z,p);
    private static float Linear(float c)=>c<=.04045f?c/12.92f:MathF.Pow((c+.055f)/1.055f,2.4f);

    public GaussianRenderer(GaussianModel model, Shader shader, bool linearizeColors=true,int capacity=0,GltfScene? scene=null,GltfPlayer? player=null)
    {
        if((scene==null)!=(player==null)||scene!=null&&!ReferenceEquals(model,scene.Model))throw new ArgumentException("Scene, model and player must match.");
        this.scene=scene; this.model=model; distanceSort=scene!=null;
        nodeIds=scene?.NodeIds??Array.Empty<int>();
        int paletteHeight=scene?.Nodes.Length??1; palettePixels=new Color[4*paletteHeight];
        this.capacity=Math.Max(capacity,model.Splats.Length);
        if(this.capacity>MaxGaussians) throw new ArgumentException("Maximum 2,097,152 Gaussians per renderer.");
        Width=this.capacity>1_048_576?2048:1024;PerRow=Width/4;
        linearize=linearizeColors;
        sorter=new DepthSorter(model.Splats,this.capacity); indices=new uint[checked(model.Splats.Length*6)];
        height=(this.capacity+PerRow-1)/PerRow;
        var vertices=new Vertex[checked(this.capacity*4)];
        var corners=new[]{new Vec2(-3,-3),new Vec2(3,-3),new Vec2(3,3),new Vec2(-3,3)};
        for(int i=0;i<this.capacity;i++) {
            int x=(i%PerRow)*4,y=i/PerRow;
            var addr=new Vec3((x+.5f)/Width,(y+.5f)/height,((i<nodeIds.Length?nodeIds[i]:0)+.5f)/paletteHeight);
            for(int j=0;j<4;j++) vertices[i*4+j]=new Vertex(new Vec3(0,0,0),addr,corners[j],Color32.White);
        }
        dataTexture=new Tex(TexType.ImageNomips,TexFormat.Rgba128);
        dataTexture.SampleMode=TexSample.Point;
        material=new Material(shader) { Transparency=Transparency.Blend,DepthWrite=false,FaceCull=Cull.None };
        material.SetTexture("splat_data",dataTexture);
        material.SetFloat("splat_texel",1f/Width);
        SetQuality();
        SetProjection();
        paletteTexture=new Tex(TexType.ImageNomips,TexFormat.Rgba128);
        paletteTexture.SampleMode=TexSample.Point; material.SetTexture("node_palette",paletteTexture);
        mesh=new Mesh { KeepData=false };
        mesh.SetVerts(vertices,false);
        UploadFrame(model);
        if(player!=null) SetPose(player); else UploadPalette(new[]{Matrix4x4.Identity});
        SortAndUpload(Vector3.UnitZ); // valid mesh before first Draw
        sorted=false; dirty=true;
    }
    // Optional viewer-only overlay ordering. StereoKit 0.3.11 sorts by
    // alpha_mode*1000 + queue_offset: Blend=3, None=1. Queue 900 is
    // before normal opaque UI (1000) and the later text/UI materials.
    // Retain alpha blending and DepthWrite=false. Do not use this for
    // normal geometry occlusion in a mixed 3D application.
    public void SetPanelPriority(bool enabled) { material.QueueOffset=enabled?-2100:0; }
    // Experimental static-only shader path. Animated glTF always keeps the palette.
    public void SetStaticShaderPath(bool enabled) {
        if(enabled&&distanceSort)throw new InvalidOperationException("Static shader path cannot be used with animated scenes.");
        material.SetFloat("splat_static_path",enabled?1f:0f);
        if(!(MathF.Abs(material.GetFloat("splat_static_path")-(enabled?1f:0f))<=1e-6f))
            throw new InvalidOperationException("Static shader parameter missing. Rebuild the shader and APK.");
    }
    public void SetFastProjection(bool enabled) {
        material.SetFloat("splat_project_fast",enabled?1f:0f);
        if(!(MathF.Abs(material.GetFloat("splat_project_fast")-(enabled?1f:0f))<=1e-6f))
            throw new InvalidOperationException("Projection shader parameter missing. Rebuild the shader and APK.");
    }
    // Frame-thread only. The mesh's fixed +/-3 sigma coordinates are rescaled in HLSL.
    public void SetQuality(float radius=3f,float alphaCutoff=1f/255f,bool tightBounds=false) {
        if(!float.IsFinite(radius)||radius<1||radius>3||!float.IsFinite(alphaCutoff)||alphaCutoff<=0||alphaCutoff>.25f)
            throw new ArgumentOutOfRangeException(nameof(radius),"Radius must be 1..3; alpha cutoff must be >0 and <=0.25.");
        material.SetFloat("splat_radius",radius);
        material.SetFloat("splat_alpha_cutoff",alphaCutoff);
        material.SetFloat("splat_tight_bounds",tightBounds?1f:0f);
        if(MathF.Abs(material.GetFloat("splat_radius")-radius)>1e-6f||MathF.Abs(material.GetFloat("splat_alpha_cutoff")-alphaCutoff)>1e-7f||MathF.Abs(material.GetFloat("splat_tight_bounds")-(tightBounds?1f:0f))>1e-6f)
            throw new InvalidOperationException("Quality shader parameters missing or stale. Rebuild the test3 shader.");
    }
    // Pixel-space low-pass filter for known render target dimensions. Zero disables it.
    // Optional projected sigma limit rejects or clamps in the shader; source data stays intact.
    public void SetProjection(int width=1280,int height=800,float variance=0,float maxSigmaPixels=0,float minAlpha=0,float scale=1,ProjectionGuard guard=default) {
        if(width<=0||height<=0||!float.IsFinite(variance)||variance<0||variance>4||!float.IsFinite(maxSigmaPixels)||maxSigmaPixels<0||!float.IsFinite(minAlpha)||minAlpha<0||minAlpha>1||!float.IsFinite(scale)||scale<=0||scale>4)throw new ArgumentOutOfRangeException(nameof(variance));
        material.SetFloat("splat_pixel_x",2f/width);material.SetFloat("splat_pixel_y",2f/height);
        material.SetFloat("splat_variance",variance);
        float sigma=guard.ResolveSigma(maxSigmaPixels,width,height);
        material.SetFloat("splat_max_sigma_px",sigma);
        material.SetFloat("splat_oversize_mode",(float)guard.Mode);
        material.SetFloat("splat_center_margin",guard.CenterMargin);
        material.SetFloat("splat_near_sigma",guard.NearSigma);
        if(MathF.Abs(material.GetFloat("splat_oversize_mode")-(float)guard.Mode)>1e-6f||
           MathF.Abs(material.GetFloat("splat_center_margin")-guard.CenterMargin)>1e-6f||
           MathF.Abs(material.GetFloat("splat_near_sigma")-guard.NearSigma)>1e-6f)
            throw new InvalidOperationException("Projection guard shader parameters missing or stale. Run make build.");
        material.SetFloat("splat_min_opacity",minAlpha);material.SetFloat("splat_scale",scale);
    }
    private void UploadPalette(Matrix4x4[] matrices) {
        if(matrices.Length*4!=palettePixels.Length)throw new ArgumentException("Palette count mismatch.");
        for(int i=0;i<matrices.Length;i++){var m=matrices[i];int p=i*4;palettePixels[p]=new Color(m.M11,m.M12,m.M13,m.M14);palettePixels[p+1]=new Color(m.M21,m.M22,m.M23,m.M24);palettePixels[p+2]=new Color(m.M31,m.M32,m.M33,m.M34);palettePixels[p+3]=new Color(m.M41,m.M42,m.M43,m.M44);}
        paletteTexture.SetColors(4,matrices.Length,palettePixels);
    }
    // Gaussian data remains resident. Only pose palette and sort indices change.
    public void SetPose(GltfPlayer player){
        if(!distanceSort||!ReferenceEquals(scene,player.Scene))throw new InvalidOperationException("Player does not match glTF scene renderer.");
        FinishPending(false);var start=Stopwatch.GetTimestamp();
        UploadPalette(player.Palette);sorter.SetTransformedCenters(model.Splats,nodeIds,player.Palette);
        var (lo,hi)=player.Bounds();mesh.Bounds=new Bounds(SKVec((lo+hi)*.5f),SKVec(hi-lo));dirty=true;
        LastFrameUploadMilliseconds=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }
    // Vertex buffer is immutable; centers packed into unused axis alpha channels.
    public void SetFrame(GaussianModel model) {
        if(distanceSort)throw new InvalidOperationException("Use SetPose for glTF scenes.");
        UploadFrame(model,true);
    }
    // CPU-only preparation. The caller owns the staging array and must not write it
    // between preparation and the synchronous SetPreparedFrame call returning.
    public sealed record PreparedFrame(GaussianModel Model, Color[] Pixels, Vector3 Lo, Vector3 Hi,
        int Capacity, bool Linearized);
    public static PreparedFrame PrepareFrame(GaussianModel model,int capacity,bool linearizeColors,
        Color[]? reuse=null,CancellationToken cancellationToken=default) {
        if(capacity<model.Splats.Length||capacity>MaxGaussians)throw new ArgumentException("Frame exceeds renderer capacity.");
        int width=capacity>1_048_576?2048:1024, height=(capacity+width/4-1)/(width/4);
        var pixels=reuse??new Color[checked(width*height)];
        if(pixels.Length!=width*height)throw new ArgumentException("Invalid staging size.");
        Vector3 lo=new(float.PositiveInfinity),hi=new(float.NegativeInfinity);
        for(int i=0;i<model.Splats.Length;i++) {
            if((i&4095)==0)cancellationToken.ThrowIfCancellationRequested();
            var g=model.Splats[i]; int p=i*4;
            pixels[p]=Axis(g.AxisX,g.Center.X); pixels[p+1]=Axis(g.AxisY,g.Center.Y); pixels[p+2]=Axis(g.AxisZ,g.Center.Z);
            var c=g.Rgba;
            pixels[p+3]=linearizeColors?new Color(Linear(c.X),Linear(c.Y),Linear(c.Z),c.W):new Color(c.X,c.Y,c.Z,c.W);
            var r=3*new Vector3(
                MathF.Sqrt(g.AxisX.X*g.AxisX.X+g.AxisY.X*g.AxisY.X+g.AxisZ.X*g.AxisZ.X),
                MathF.Sqrt(g.AxisX.Y*g.AxisX.Y+g.AxisY.Y*g.AxisY.Y+g.AxisZ.Y*g.AxisZ.Y),
                MathF.Sqrt(g.AxisX.Z*g.AxisX.Z+g.AxisY.Z*g.AxisY.Z+g.AxisZ.Z*g.AxisZ.Z));
            lo=Vector3.Min(lo,g.Center-r); hi=Vector3.Max(hi,g.Center+r);
        }
        return new(model,pixels,lo,hi,capacity,linearizeColors);
    }
    private void CommitPrepared(PreparedFrame frame) {
        if(frame.Capacity!=capacity||frame.Linearized!=linearize||frame.Pixels.Length!=Width*height||frame.Model.Splats.Length>capacity)
            throw new ArgumentException("Prepared frame does not match renderer.");
        model=frame.Model; Count=model.Splats.Length;
        if(indices.Length!=Count*6) indices=new uint[checked(Count*6)];
        sorter.SetData(model.Splats);
        dataTexture.SetColors(Width,height,frame.Pixels);
        mesh.Bounds=new Bounds(SKVec((frame.Lo+frame.Hi)*.5f),SKVec(frame.Hi-frame.Lo));
        dirty=true;
    }
    public void SetPreparedFrame(PreparedFrame frame) {
        if(distanceSort)throw new InvalidOperationException("Use SetPose for glTF scenes.");
        FinishPending(false);
        var start=Stopwatch.GetTimestamp();
        CommitPrepared(frame);
        LastFrameUploadMilliseconds=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }
    private void UploadFrame(GaussianModel model,bool retainStaging=false) {
        FinishPending(false); // never mutate sorter/indices while worker owns them
        var start=Stopwatch.GetTimestamp();
        var frame=PrepareFrame(model,capacity,linearize,framePixels);
        if(retainStaging)framePixels=frame.Pixels;
        CommitPrepared(frame);
        LastFrameUploadMilliseconds=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }
    private double Sort(Vector3 direction) {
        var start=Stopwatch.GetTimestamp();
        DepthSorter.FillIndices(distanceSort?sorter.SortDistance(direction):sorter.Sort(direction),indices);
        return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }
    private void Upload() {
        var start=Stopwatch.GetTimestamp(); mesh.SetInds(indices);
        LastUploadMilliseconds=Stopwatch.GetElapsedTime(start).TotalMilliseconds; IndexUploads++;
    }
    private void SortAndUpload(Vector3 direction) { LastSortMilliseconds=Sort(direction); CompletedSorts++; Upload(); }
    private void FinishPending(bool upload) {
        if(pending==null) return;
        var work=pending; pending=null;
        LastSortMilliseconds=work.GetAwaiter().GetResult(); CompletedSorts++;
        if(upload) Upload();
    }
    public void Draw(Matrix transform) => Draw(transform,false);
    // Diagnostic only: freeze the last valid index order. A new model still needs
    // an initial sort; never draw stale indices after a model/count change.
    public void Draw(Matrix transform,bool freezeSort)
    {
        if(freezeSort && !dirty && sorted) {
            if(pending?.IsCompleted==true)FinishPending(true);
            mesh.Draw(material,transform);
            return;
        }
        var head=Input.Head.Forward;
        var origin=transform.Transform(new Vec3(0,0,0));
        var x=transform.Transform(new Vec3(1,0,0))-origin;
        var y=transform.Transform(new Vec3(0,1,0))-origin;
        var z=transform.Transform(new Vec3(0,0,1))-origin;
        static float Dot(Vec3 a,Vec3 b)=>a.x*b.x+a.y*b.y+a.z*b.z;
        var direction=new Vector3(Dot(x,head),Dot(y,head),Dot(z,head));
        if(direction.LengthSquared()<1e-20f) return;
        direction=Vector3.Normalize(direction);
        if(distanceSort){
            // Convert the camera into scene coordinates. Exact for rigid/uniform root transforms.
            var world=new Matrix4x4(x.x,x.y,x.z,0,y.x,y.y,y.z,0,z.x,z.y,z.z,0,origin.x,origin.y,origin.z,1);
            if(!Matrix4x4.Invert(world,out var inv))return;
            var h=Input.Head.position;direction=Vector3.Transform(new Vector3(h.x,h.y,h.z),inv);
        }
        if(pending?.IsCompleted==true) FinishPending(true);
        var now=Stopwatch.GetTimestamp();
        float threshold=MathF.Cos(Math.Clamp(SortAngleDegrees,0,180)*MathF.PI/180);
        bool changed=distanceSort?Vector3.DistanceSquared(direction,lastDirection)>0.000004f:Vector3.Dot(direction,lastDirection)<threshold;
        if(dirty||!sorted||(pending==null&&changed&&(now-lastSortTick)/(double)Stopwatch.Frequency>=SortIntervalSeconds)) {
            if(dirty||!sorted||!AsyncSort) { FinishPending(false); SortAndUpload(direction); }
            else pending=Task.Run(()=>Sort(direction));
            lastDirection=direction; lastSortTick=now; sorted=true; dirty=false;
        }
        mesh.Draw(material,transform);
    }
    /// <summary>Reference capture: sort in camera direction and optionally upload only visible indices.
    /// Culling is a diagnostic, not a stereo or interactive optimization.</summary>
    public void DrawReference(ReferenceCamera camera,RenderQuality quality,bool cpuCull=false) {
        if(scene!=null)throw new InvalidOperationException("Reference capture supports static PLY/SPLAT only.");
        FinishPending(false);
        LastCullMilliseconds=0;LastReferenceDrawCount=Count;
        if(!cpuCull)SortAndUpload(camera.Forward);
        else {
            if(!Matrix4x4.Invert(camera.CameraToWorld,out var view))throw new InvalidOperationException("Invalid camera matrix.");
            var vp=view*camera.Projection();
            var start=Stopwatch.GetTimestamp();
            var visible=new List<int>(Math.Min(Count,65536));
            for(int i=0;i<Count;i++)if(ReferenceVisibility.MayBeVisible(model.Splats[i],vp,quality,camera.Width,camera.Height))visible.Add(i);
            LastCullMilliseconds=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            LastReferenceDrawCount=visible.Count;
            // Avoid submitting an empty index buffer to StereoKit; known no-draw issue on some drivers.
            if(visible.Count==0)throw new InvalidOperationException("No visible Gaussians; use unculled reference capture to inspect this view.");
            var subset=new uint[checked(visible.Count*6)];
            start=Stopwatch.GetTimestamp();
            var order=sorter.SortSubset(camera.Forward,System.Runtime.InteropServices.CollectionsMarshal.AsSpan(visible));
            DepthSorter.FillIndices(order,subset);
            LastSortMilliseconds=Stopwatch.GetElapsedTime(start).TotalMilliseconds;CompletedSorts++;
            start=Stopwatch.GetTimestamp();mesh.SetInds(subset);
            LastUploadMilliseconds=Stopwatch.GetElapsedTime(start).TotalMilliseconds;IndexUploads++;
        }
        mesh.Draw(material,new Matrix(Matrix4x4.Identity));
        sorted=false;dirty=true; // ordinary Draw restores the full index buffer
    }
    // Call before SK.Shutdown; no GPU API calls are made by worker threads.
    public void CompleteSort()=>FinishPending(false);
}
