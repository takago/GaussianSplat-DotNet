namespace GaussianSplat.Core;

/// <summary>Local viewer input discovery. Includes completed files from previous candidates without migrating or deleting them.</summary>
public static class LocalModelFiles
{
    public static string[] Discover(string directory)=>Discover(directory,false);
    public static string[] Discover(string directory,bool includeGlb)
    {
        IEnumerable<string> Models(string dir) => Directory.EnumerateFiles(dir)
            .Where(p => (Path.GetExtension(p).ToLowerInvariant() is ".splat" or ".ply" or ".spz") || (includeGlb&&ViewerRenderPolicy.IsGlb(p)));
        var files = Models(directory).ToList();
        // Compatibility only: no catalogue, downloads, or modification of these files.
        var previous = Path.Combine(directory, "online-samples");
        if (Directory.Exists(previous))
            foreach (var dir in Directory.EnumerateDirectories(previous))
                if (!Path.GetFileName(dir).StartsWith('.')) files.AddRange(Models(dir));
        return files.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
