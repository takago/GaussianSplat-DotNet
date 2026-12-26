namespace GaussianSplat.Core;

/// <summary>Explicit folders determine placement. Existing flat files and previous
/// online samples remain accessible without migration; their format is only a hint.</summary>
public static class ViewerModelCatalog
{
    public static bool IsModel(string path)=>Path.GetExtension(path).ToLowerInvariant() is ".splat" or ".ply" or ".glb";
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
    public static string[] Discover(string root,bool scene,bool otherLegacy=false) {
        if(!Directory.Exists(root))return [];
        var folder=Path.Combine(root,Folder(scene));
        var explicitFiles=Directory.Exists(folder)?Directory.EnumerateFiles(folder).Where(IsModel):Enumerable.Empty<string>();
        var legacy=LocalModelFiles.Discover(root,true).Where(p=>otherLegacy||SuggestedScene(root,p)==scene);
        return explicitFiles.Concat(legacy).Distinct(StringComparer.Ordinal).OrderBy(p=>Path.GetFileName(p),StringComparer.OrdinalIgnoreCase).ThenBy(p=>p,StringComparer.Ordinal).ToArray();
    }
    public static string ResolveStartup(string root,string name) {
        if(Path.GetFileName(name)!=name||!IsModel(name))throw new ArgumentException("Model must be a SPLAT, PLY or GLB filename.");
        string flat=Path.Combine(root,name);if(File.Exists(flat))return flat;
        string scene=Path.Combine(root,"scenes",name),obj=Path.Combine(root,"objects",name);
        if(File.Exists(scene)&&File.Exists(obj))throw new ArgumentException("Model name is in both folders; select it in the viewer.");
        if(File.Exists(scene))return scene;if(File.Exists(obj))return obj;
        return flat; // preserve the old missing-file reporting path
    }
}
