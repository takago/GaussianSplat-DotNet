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
