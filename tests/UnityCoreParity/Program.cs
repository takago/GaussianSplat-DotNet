extern alias desktop;
extern alias unity;
using System.Numerics;
using D = desktop::GaussianSplat.Core;
using U = unity::GaussianSplat.Core;

string root = args.Length == 0 ? "samples/GLB" : args[0];
static void Require(bool ok, string message) { if (!ok) throw new Exception(message); }
static bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a,b) <= 2e-5f * Math.Max(1,Math.Max(a.Length(),b.Length()));
foreach (var name in new[] { "torus-static", "torus-animated", "robot-animated", "magic-circle", "magic-circle-namuamidabutsu" }) {
    var path = Path.Combine(root,name+".glb");
    var d = D.GltfScene.Load(path,50000); var u = U.GltfScene.Load(path,50000);
    Require(d.Model.SourceCount==u.Model.SourceCount && d.Model.Splats.Length==u.Model.Splats.Length,"Count mismatch");
    Require(d.NodeIds.SequenceEqual(u.NodeIds) && d.Nodes.Length==u.Nodes.Length && d.Clips.Length==u.Clips.Length && d.ColorSpace==u.ColorSpace,"Scene mismatch");
    for (int i=0;i<d.Model.Splats.Length;i++) {
        var a=d.Model.Splats[i]; var b=u.Model.Splats[i];
        Require(Near(a.Center,b.Center)&&Near(a.AxisX,b.AxisX)&&Near(a.AxisY,b.AxisY)&&Near(a.AxisZ,b.AxisZ)&&Vector4.Distance(a.Rgba,b.Rgba)<1e-6,"Gaussian mismatch");
    }
    var dp=d.CreatePlayer(1); var up=u.CreatePlayer(1);
    var ds=new D.DepthSorter(d.Model.Splats); var us=new U.DepthSorter(u.Model.Splats);
    for(int clip=-1;clip<d.Clips.Length;clip++) {
        var duration=clip<0?0:d.Clips[clip].Duration;
        if(clip>=0) Require(Math.Abs(duration-u.Clips[clip].Duration)<1e-6 && d.Clips[clip].Name==u.Clips[clip].Name,"Clip mismatch");
        foreach(double t in new[]{0,.23*duration,.61*duration,1.23*duration}) {
            dp.Evaluate(clip,t); up.Evaluate(clip,t);
            for(int i=0;i<dp.Palette.Length;i++) {
                var a=dp.Palette[i]; var b=up.Palette[i];
                Require(Near(Vector3.Transform(Vector3.Zero,a),Vector3.Transform(Vector3.Zero,b)) &&
                    Near(Vector3.TransformNormal(Vector3.UnitX,a),Vector3.TransformNormal(Vector3.UnitX,b)) &&
                    Near(Vector3.TransformNormal(Vector3.UnitY,a),Vector3.TransformNormal(Vector3.UnitY,b)) &&
                    Near(Vector3.TransformNormal(Vector3.UnitZ,a),Vector3.TransformNormal(Vector3.UnitZ,b)),"Pose mismatch");
            }
            var (lo,hi)=dp.Bounds(); var (ulo,uhi)=up.Bounds(); Require(Near(lo,ulo)&&Near(hi,uhi),"Bounds mismatch");
            ds.SetTransformedCenters(d.Model.Splats,d.NodeIds,dp.Palette); us.SetTransformedCenters(u.Model.Splats,u.NodeIds,up.Palette);
            Require(ds.SortDistance(new Vector3(.1f,.3f,2)).SequenceEqual(us.SortDistance(new Vector3(.1f,.3f,2))),"Sort mismatch");
        }
    }
    if (name!="torus-static") {
        Require(u.Clips.Length>0,"Missing animation");
        bool moved=false;
        for(int c=0;c<u.Clips.Length;c++) {
            up.Evaluate(c,0); var before=up.Palette.ToArray();
            for(int step=1;step<8;step++) { up.Evaluate(c,u.Clips[c].Duration*step/8.0); moved |= !before.SequenceEqual(up.Palette); }
        }
        Require(moved,"Animation did not change pose");
    }
    Console.WriteLine($"PASS: {name} ({u.Model.Splats.Length}/{u.Model.SourceCount}, {u.Clips.Length} clips)");
}
string tmp=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".glb");
try {
    File.WriteAllBytes(tmp,new byte[20]);
    try { U.GltfScene.Load(tmp); throw new Exception("Invalid GLB accepted"); }
    catch(InvalidDataException) { Console.WriteLine("PASS: invalid GLB rejected"); }
} finally { File.Delete(tmp); }

// Static-format and Adaptive Object parity against the unchanged desktop Viewer.
// Use independent Python/zstd SPZ vectors, plus generated SPLAT and original 3DGS PLY.
if (args.Length >= 2) {
    string fixtures = args[1];
    static void Equal(D.GaussianModel d, U.GaussianModel u, string label) {
        Require(d.SourceCount == u.SourceCount && d.Splats.Length == u.Splats.Length, label + ": count");
        for (int i=0;i<d.Splats.Length;i++) {
            var a=d.Splats[i]; var b=u.Splats[i];
            Require(Near(a.Center,b.Center) && Near(a.AxisX,b.AxisX) && Near(a.AxisY,b.AxisY) && Near(a.AxisZ,b.AxisZ)
                && Vector4.Distance(a.Rgba,b.Rgba)<1e-6f, label + ": attributes " + i);
        }
    }
    void CheckStatic(string path) {
        foreach (var sampling in new[]{D.GaussianSampling.Uniform,D.GaussianSampling.Opacity,D.GaussianSampling.Importance,D.GaussianSampling.Prefix}) {
            Equal(D.GaussianModel.Load(path,17,sampling),U.GaussianModel.Load(path,17,(U.GaussianSampling)(int)sampling),"Sampling "+sampling);
        }
        var full = D.GaussianModel.Load(path,U.FixedObjectLoader.MaxSourceRecords);
        foreach (int budget in new[]{1,17,73,50000}) {
            var q = D.DynamicQuality.ViewerDefaults(budget) with { AdaptiveObjectSelection=true };
            var expected = D.ViewerModelData.LoadObject(path,q,1).Model!;
            var actual = U.FixedObjectLoader.Load(path,budget,1);
            Equal(expected,actual,"Adaptive "+budget);
            var pose = U.FixedObjectLoader.ToScene(actual).CreatePlayer().Snapshot();
            Require(pose.Splats.Length==actual.Splats.Length,"Static scene count");
            var basis=Matrix4x4.CreateScale(1,-1,-1);
            for(int i=0;i<actual.Splats.Length;i++) {
                var a=actual.Splats[i];var b=pose.Splats[i];
                Require(Near(Vector3.Transform(a.Center,basis),b.Center)&&Near(Vector3.TransformNormal(a.AxisX,basis),b.AxisX)&&Near(Vector3.TransformNormal(a.AxisY,basis),b.AxisY)&&Near(Vector3.TransformNormal(a.AxisZ,basis),b.AxisZ),"Static basis");
            }
        }
        Equal(full.Fit(1),U.FixedObjectLoader.Load(path,1,1,full:true),"Full");
        using var cancel=new CancellationTokenSource();cancel.Cancel();
        try { U.FixedObjectLoader.Load(path,17,token:cancel.Token);throw new Exception("Cancellation ignored"); }
        catch(OperationCanceledException) { }
        Console.WriteLine($"PASS: static {Path.GetFileName(path)} ({full.Splats.Length}/{full.SourceCount}, Full/Adaptive/sampling/basis/cancel)");
    }
    foreach (string name in new[]{"sh0.spz","sh1.spz","sh2.spz","sh3.spz","sh4.spz","demo.spz"})
        CheckStatic(Path.Combine(fixtures,name));
    foreach (string path in Directory.GetFiles(fixtures,"bad-*.spz")) {
        try { U.FixedObjectLoader.Load(path,17); throw new Exception("Invalid SPZ accepted: "+path); }
        catch(InvalidDataException) { }
        catch(NotSupportedException) { }
        catch(EndOfStreamException) { }
    }
    Console.WriteLine("PASS: invalid SPZ rejected");
    string work=Path.Combine(Path.GetTempPath(),"gaussian-static-parity-"+Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(work);
    try {
        string splat=Path.Combine(work,"fixture.splat"), ply=Path.Combine(work,"fixture.ply");
        using(var writer=new BinaryWriter(File.Create(splat))) {
            for(int i=0;i<1024;i++) {
                writer.Write((float)(i%16)*.04f);writer.Write((float)(i/16%8)*.06f);writer.Write((float)(i/128)*.08f);
                writer.Write(.008f+(i%7)*.001f);writer.Write(.02f);writer.Write(.03f);
                writer.Write((byte)(i%256));writer.Write((byte)120);writer.Write((byte)220);writer.Write((byte)(i%255+1));
                writer.Write((byte)255);writer.Write((byte)128);writer.Write((byte)128);writer.Write((byte)128);
            }
        }
        using(var writer=new StreamWriter(ply)) {
            writer.WriteLine("ply\nformat ascii 1.0\nelement vertex 1024");
            foreach(string field in new[]{"x","y","z","f_dc_0","f_dc_1","f_dc_2","opacity","scale_0","scale_1","scale_2","rot_0","rot_1","rot_2","rot_3"}) writer.WriteLine("property float "+field);
            writer.WriteLine("end_header");
            for(int i=0;i<1024;i++) writer.WriteLine(FormattableString.Invariant($"{i%16*.04f} {i/16%8*.06f} {i/128*.08f} {i%7*.1f} 0 .1 1 {-4f+(i%5)*.05f} -3.8 -3.6 1 0 0 0"));
        }
        CheckStatic(splat); CheckStatic(ply);
    } finally { Directory.Delete(work,true); }
}
else Console.WriteLine("Static parity skipped: pass SPZ fixtures directory as second argument (see Unity.Object README).");
