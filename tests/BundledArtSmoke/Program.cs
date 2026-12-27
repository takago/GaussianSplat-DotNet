using System.Numerics;
using GaussianSplat.Core;

static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
static void Compare(GaussianModel a, GaussianModel b) {
    Check(a.Splats.Length == b.Splats.Length, "snapshot count");
    for (int i = 0; i < a.Splats.Length; i++) {
        var x = a.Splats[i]; var y = b.Splats[i];
        Check(Vector3.Distance(x.Center,y.Center)<2e-5f && Vector3.Distance(x.AxisX,y.AxisX)<2e-5f &&
            Vector3.Distance(x.AxisY,y.AxisY)<2e-5f && Vector3.Distance(x.AxisZ,y.AxisZ)<2e-5f &&
            Vector4.Distance(x.Rgba,y.Rgba)<2e-5f, $"loop mismatch {i}");
    }
}
Check(args.Length==1, "Expected sample directory");
foreach (string name in new[]{"magic-circle.glb","magic-circle-namuamidabutsu.glb"}) {
    string path=Path.Combine(args[0],name);
    var scene=GltfScene.Load(path,20000);
    Check(scene.Model.Splats.Length is >0 and <=20000 && scene.Nodes.Length==4, "sample size/hierarchy");
    Check(scene.Clips.Length==1 && scene.Clips[0].Duration==12 && scene.Clips[0].Tracks.Length==6, "sample animation");
    var p=scene.CreatePlayer();
    p.Evaluate(0,0,false);var start=p.Snapshot();
    p.Evaluate(0,1.5,false);var moving=p.Snapshot();
    Check(moving.Splats.Where((g,i)=>Vector3.Distance(g.Center,start.Splats[i].Center)>1e-4f).Any(), "animation must move geometry");
    p.Evaluate(0,12,false);Compare(start,p.Snapshot());
    p.Evaluate(0,12,true);Compare(start,p.Snapshot());
    Console.WriteLine($"Bundled sample PASS: {name}, {scene.Model.Splats.Length} Gaussians, 12 s");
}
