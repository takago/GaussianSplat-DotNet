using System.Diagnostics;
using System.Globalization;
using GaussianSplat.StereoKit;
using StereoKit;

// Desktop-only relative-view benchmark. No camera input or UI handles required.
internal sealed class ViewSweep : IDisposable
{
    private record View(string Name,float Distance,float Pitch,float Yaw,bool Orbit=false);
    private record Sample(double FrameMs,double SubmitMs,double? SortMs,double? UploadMs,long Sorts,long Uploads);
    private readonly GaussianRenderer renderer;
    private readonly View[] views;
    private readonly double warmup,measure;
    private readonly float radius,alphaCutoff;
    private readonly bool tightBounds,noDraw,objectYawOrbit;
    private readonly StreamWriter summary,frames;
    private readonly List<Sample> samples=new();
    private readonly string path;
    private int index;
    private long start,previous;
    private bool started,previousMeasured;
    private Pose anchor;
    private double lastSubmit;
    private double? lastSort,lastUpload;
    private long lastSorts,lastUploads;
    public bool Completed { get; private set; }

    public ViewSweep(GaussianRenderer renderer,float size,double warmup,double measure,string path,int width,int height,float radius,float alphaCutoff,bool tightBounds,bool noDraw,bool objectYawOrbit=false)
    {
        this.objectYawOrbit=objectYawOrbit;this.radius=radius;this.alphaCutoff=alphaCutoff;this.tightBounds=tightBounds;this.noDraw=noDraw;
        this.renderer=renderer;this.warmup=warmup;this.measure=measure;this.path=Path.GetFullPath(path);
        float d=Math.Max(1.4f,size*1.8f),near=size*.8f,far=d*1.8f;
        views=new[]{new View("side",d,0,0),new View("oblique",d,45,0),new View("face",d,90,0),new View("side_yaw90",d,0,90),
            new View("near_side",near,0,0),new View("near_oblique",near,45,0),new View("near_face",near,90,0),
            new View("far_face",far,90,0),new View("orbit",d,0,0,true),new View("near_orbit",near,0,0,true),new View("side_repeat",d,0,0)};
        Directory.CreateDirectory(Path.GetDirectoryName(this.path)!);
        summary=new StreamWriter(this.path,false);frames=new StreamWriter(this.path+".frames.csv",false);
        summary.WriteLine("view,n,requested_width,requested_height,async_sort,distance_m,pitch_deg,yaw_deg,orbit,frames,seconds,fps,frame_p50_ms,frame_p95_ms,frame_p99_ms,frame_max_ms,submit_mean_ms,sort_events,sort_mean_ms,upload_events,upload_mean_ms,radius_sigma,alpha_cutoff,tight_bounds,no_draw");
        frames.WriteLine("view,frame,frame_ms,submit_cpu_ms,sort_events,sort_ms,upload_events,upload_ms");summary.Flush();frames.Flush();
        Width=width;Height=height;
        Console.WriteLine($"Sweep: {views.Length} views, warmup {warmup}s + measurement {measure}s each, requested resolution {width}x{height}; keep window focused, do not move simulator camera.");
        Console.WriteLine("Relative view is changed by transforming model, not physical head/camera. Orbit makes a full "+(objectYawOrbit?"yaw":"pitch")+" revolution during measurement.");
    }
    private int Width {get;} private int Height {get;}
    private static string F(double v)=>v.ToString("F4",CultureInfo.InvariantCulture);
    private static string FOpt(double? v)=>v.HasValue?F(v.Value):"";
    private static double P(double[] sorted,double p)=>sorted[Math.Clamp((int)Math.Ceiling(sorted.Length*p)-1,0,sorted.Length-1)];
    private void Begin(long now){start=now;previous=now;previousMeasured=false;samples.Clear();var v=views[index];Console.WriteLine($"[{index+1}/{views.Length}] {v.Name} distance={v.Distance:F2}m pitch={v.Pitch} yaw={v.Yaw} orbit={v.Orbit}");}
    public void Step()
    {
        long now=Stopwatch.GetTimestamp();
        if(!started){anchor=Input.Head;started=true;Begin(now);}
        double elapsed=Stopwatch.GetElapsedTime(start,now).TotalSeconds;
        // The callback interval includes the preceding submitted frame's rendering/present and CPU work.
        // Exclude intervals crossing the warmup boundary, include the final complete measured frame.
        if(previousMeasured) samples.Add(new Sample(Stopwatch.GetElapsedTime(previous,now).TotalMilliseconds,lastSubmit,lastSort,lastUpload,lastSorts,lastUploads));
        if(elapsed>=warmup+measure){
            Finish();index++;
            if(index>=views.Length){Completed=true;Console.WriteLine("PASS: sweep completed: "+path);return;}
            now=Stopwatch.GetTimestamp();Begin(now);elapsed=0;
        }
        var view=views[index];
        float phase=(float)(360*(elapsed-warmup)/measure);
        float pitch=view.Orbit&&!objectYawOrbit?phase:view.Pitch;
        float yaw=view.Orbit&&objectYawOrbit?phase:view.Yaw;
        var center=anchor.position+anchor.Forward*view.Distance;
        long sortBefore=renderer.CompletedSorts,uploadBefore=renderer.IndexUploads;
        long drawStart=Stopwatch.GetTimestamp();
        if(!noDraw)renderer.Draw(Matrix.TRS(center,anchor.orientation*Quat.FromAngles(pitch,yaw,0),1));
        lastSubmit=Stopwatch.GetElapsedTime(drawStart).TotalMilliseconds;
        lastSorts=renderer.CompletedSorts-sortBefore;lastUploads=renderer.IndexUploads-uploadBefore;
        lastSort=lastSorts>0?renderer.LastSortMilliseconds:null;lastUpload=lastUploads>0?renderer.LastUploadMilliseconds:null;
        previous=now;previousMeasured=elapsed>=warmup;
    }
    private void Finish()
    {
        if(samples.Count==0)throw new InvalidOperationException("No measured frames in "+views[index].Name+"; increase measurement duration.");
        var v=views[index];var sorted=samples.Select(s=>s.FrameMs).OrderBy(x=>x).ToArray();double total=sorted.Sum()/1000,fps=samples.Count/total;
        var sorts=samples.Where(s=>s.SortMs.HasValue).Select(s=>s.SortMs!.Value).ToArray();var uploads=samples.Where(s=>s.UploadMs.HasValue).Select(s=>s.UploadMs!.Value).ToArray();
        summary.WriteLine(string.Join(",",new[]{v.Name,renderer.Count.ToString(CultureInfo.InvariantCulture),Width.ToString(),Height.ToString(),renderer.AsyncSort?"1":"0",F(v.Distance),F(v.Pitch),F(v.Yaw),v.Orbit?"1":"0",samples.Count.ToString(),F(total),F(fps),F(P(sorted,.5)),F(P(sorted,.95)),F(P(sorted,.99)),F(sorted[^1]),F(samples.Average(s=>s.SubmitMs)),samples.Sum(s=>s.Sorts).ToString(),sorts.Length==0?"":F(sorts.Average()),samples.Sum(s=>s.Uploads).ToString(),uploads.Length==0?"":F(uploads.Average()),F(radius),alphaCutoff.ToString("G9",CultureInfo.InvariantCulture),tightBounds?"1":"0",noDraw?"1":"0"}));
        for(int i=0;i<samples.Count;i++){var s=samples[i];frames.WriteLine(string.Join(",",new[]{v.Name,(i+1).ToString(),F(s.FrameMs),F(s.SubmitMs),s.Sorts.ToString(),FOpt(s.SortMs),s.Uploads.ToString(),FOpt(s.UploadMs)}));}
        summary.Flush();frames.Flush();
        Console.WriteLine($"RESULT {v.Name,-14} FPS {fps:F1} | P95 {P(sorted,.95):F2} ms | P99 {P(sorted,.99):F2} ms | max {sorted[^1]:F2} ms | sort events {samples.Sum(s=>s.Sorts)} | N={renderer.Count:N0}");
    }
    public void Dispose(){summary.Dispose();frames.Dispose();}
}
