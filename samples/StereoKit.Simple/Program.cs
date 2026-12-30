using GaussianSplat.Core;
using GaussianSplat.StereoKit;
using StereoKit;
using System.Diagnostics;

// Direct library usage: no SampleHost or Viewer dependency.
if (args.Length < 2 || args.Length > 3 || (args.Length == 3 && args[2] != "--xr"))
{
    Console.Error.WriteLine("StereoKit.Simple MODEL.glb|spz|ply|splat ASSETS [--xr]");
    return 2;
}
var quality = DynamicQuality.ViewerDefaults(50_000, 1) with { AdaptiveObjectSelection = true };
var data = ViewerModelData.LoadObject(args[0], quality);
bool xr = args.Contains("--xr");
if (!SK.Initialize(new SKSettings { appName = "Gaussian Simple", assetsFolder = Path.GetFullPath(args[1]),
    mode = xr ? AppMode.XR : AppMode.Simulator })) return 1;
GaussianRenderer? renderer = null;
try
{
    var shader = Shader.FromFile("gaussian.hlsl.sks") ?? Shader.FromFile("gaussian.sks")
        ?? throw new InvalidOperationException("Run make build to compile the shader.");
    var player = data.Player;
    bool animated = data.Scene?.Clips.Length > 0;
    renderer = new GaussianRenderer(data.Model!, shader, data.Linearize, scene: data.Scene, player: player);
    renderer.AsyncSort = !animated;
    var clock = Stopwatch.StartNew();
    Matrix placement = Matrix.TRS(new Vec3(0,0,-1), Quat.Identity, 1);
    bool placed = false;
    while (SK.Step(() =>
    {
        if (SK.System.displayWidth <= 0 || SK.System.displayHeight <= 0) return;
        if (!placed)
        {
            var head = Input.Head;
            placement = Matrix.TRS(head.position + head.Forward * 1.2f, Quat.Identity, 1);
            placed = true;
        }
        if (animated) { player!.Evaluate(0, clock.Elapsed.TotalSeconds); renderer.SetPose(player); }
        renderer.Draw(placement);
    })) { }
    return 0;
}
finally { try { renderer?.CompleteSort(); } finally { SK.Shutdown(); } }
