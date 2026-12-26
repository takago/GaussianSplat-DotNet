namespace GaussianSplat.StereoKit;

// CPU-only admission plan. The old background is retained until preparation and
// renderer creation succeed. All other entries retain their reservations.
internal readonly record struct ViewerPlacementPlan(int ReplaceId,int RetainedCount,int Remaining)
{
    public bool CanLoad=>RetainedCount<ViewerSceneBudget.MaxModels&&Remaining>0;
    public static ViewerPlacementPlan Create(bool scene,int total,IEnumerable<(int Id,bool Scene,int Reserved)> entries) {
        var rows=entries.ToArray();
        int replace=scene?rows.Where(m=>m.Scene).Select(m=>m.Id).FirstOrDefault():0;
        var retained=rows.Where(m=>m.Id!=replace).ToArray();
        return new(replace,retained.Length,ViewerSceneBudget.Remaining(total,retained.Sum(m=>m.Reserved),0,true));
    }
}
