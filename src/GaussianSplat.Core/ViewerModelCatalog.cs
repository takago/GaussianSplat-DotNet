namespace GaussianSplat.Core;

/// <summary>The unified model picker lists only explicitly categorized files.
/// Explicit command-line startup retains compatibility with old flat files.</summary>
public static class ViewerModelCatalog
{
    public static bool IsModel(string path)=>Path.GetExtension(path).ToLowerInvariant() is ".splat" or ".ply" or ".spz" or ".glb";
    private static string Folder(bool scene)=>scene?"scenes":"objects";
    private static bool InFolder(string root,string path,string folder) {
        var relative=Path.GetRelativePath(root,path);
        return relative.StartsWith(folder+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
    }
    public static bool SuggestedScene(string root,string path) {
        if(InFolder(root,path,"scenes"))return true;
        if(InFolder(root,path,"objects"))return false;
        return !ViewerRenderPolicy.IsGlb(path);
    }
    public static string[] Discover(string root,bool scene) {
        var folder=Path.Combine(root,Folder(scene));
        if(!Directory.Exists(folder))return [];
        return Directory.EnumerateFiles(folder).Where(IsModel)
            .OrderBy(p=>Path.GetFileName(p),StringComparer.OrdinalIgnoreCase).ThenBy(p=>p,StringComparer.Ordinal).ToArray();
    }
    public static string ResolveStartup(string root,string name) {
        if(Path.GetFileName(name)!=name||!IsModel(name))throw new ArgumentException("Model must be a SPLAT, PLY, SPZ or GLB filename.");
        string flat=Path.Combine(root,name);if(File.Exists(flat))return flat;
        string scene=Path.Combine(root,"scenes",name),obj=Path.Combine(root,"objects",name);
        if(File.Exists(scene)&&File.Exists(obj))throw new ArgumentException("Model name is in both folders; select it in the viewer.");
        if(File.Exists(scene))return scene;if(File.Exists(obj))return obj;
        return flat; // preserve the old missing-file reporting path
    }
}
