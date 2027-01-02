using System;
using System.IO;
using System.Linq;

namespace GSdnt.ContentRuntime;

// Pure startup resolution, independently testable without StereoKit or a GPU.
internal sealed record StartupAssets(string Robot, string Circle, string Shaders)
{
    internal static StartupAssets Resolve(string[] args, string appDirectory, string workingDirectory)
    {
        var paths = args.Where(x => !x.StartsWith("--", StringComparison.Ordinal)).ToArray();
        if (paths.Length != 0 && paths.Length != 3)
            throw new ArgumentException("Specify either no paths or ROBOT.glb CIRCLE.glb ASSETS together.");
        string Full(string path) => Path.GetFullPath(path, workingDirectory);
        bool HasShader(string dir) => File.Exists(Path.Combine(dir, "gaussian.hlsl.sks")) || File.Exists(Path.Combine(dir, "gaussian.sks"));
        if (paths.Length == 3)
            return Validate(Full(paths[0]), Full(paths[1]), Full(paths[2]));

        string? root = null;
        foreach (var start in new[] { appDirectory, workingDirectory })
        {
            for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "samples", "StereoKit.AIWorld", "StereoKit.AIWorld.csproj")))
                { root = dir.FullName; break; }
            if (root != null) break;
        }
        string Model(string name)
        {
            var bundled = Path.Combine(appDirectory, "BundledSamples", name);
            return File.Exists(bundled) || root == null ? bundled : Path.Combine(root, "samples", "GLB", name);
        }
        var shaders = Path.Combine(appDirectory, "Assets");
        if (!HasShader(shaders) && root != null)
            shaders = Path.Combine(root, "samples", "StereoKit.Viewer", "bin", "Release", "net10.0", "Assets");
        return Validate(Model("robot-animated.glb"), Model("summoning-circle-flat.glb"), shaders);

        StartupAssets Validate(string robot, string circle, string shaderDir)
        {
            if (!File.Exists(robot)) throw new FileNotFoundException("Missing robot sample: " + robot);
            if (!File.Exists(circle)) throw new FileNotFoundException("Missing summoning circle: " + circle);
            if (!HasShader(shaderDir)) throw new FileNotFoundException("Missing compiled Gaussian shader in " + shaderDir + "; run make build from repository root.");
            return new StartupAssets(robot, circle, shaderDir);
        }
    }
}
