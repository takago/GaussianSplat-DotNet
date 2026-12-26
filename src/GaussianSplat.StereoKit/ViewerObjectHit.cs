using System.Numerics;

namespace GaussianSplat.StereoKit;

// CPU-only oriented bounds hit testing shared with hand capture. Distances
// are measured in world metres so different model scales are comparable.
internal static class ViewerObjectHit
{
    internal readonly record struct Score(float BoundsDistanceSquared,float CenterDistanceSquared,int Id);

    public static bool Eligible(bool scene,bool visible,bool directGrab)=>!scene&&visible&&directGrab;

    public static bool TryScore(Vector3 point,Vector3 position,Quaternion rotation,float scale,
        Vector3 min,Vector3 max,int id,out Score score)
    {
        score=default;
        if(!float.IsFinite(scale)||scale<=0)return false;
        var local=Vector3.Transform(point-position,Quaternion.Inverse(rotation))/scale;
        // Preserve the existing 8 cm per-axis tolerance in the rotated box.
        var margin=new Vector3(.08f/scale);
        var lo=min-margin;var hi=max+margin;
        if(!(local.X>=lo.X&&local.X<=hi.X&&local.Y>=lo.Y&&local.Y<=hi.Y&&local.Z>=lo.Z&&local.Z<=hi.Z))return false;
        var outside=(local-Vector3.Clamp(local,min,max))*scale;
        var center=(local-(min*.5f+max*.5f))*scale;
        score=new(outside.LengthSquared(),center.LengthSquared(),id);
        return float.IsFinite(score.BoundsDistanceSquared)&&float.IsFinite(score.CenterDistanceSquared);
    }

    public static bool Prefer(Score candidate,Score previous)
    {
        if(candidate.BoundsDistanceSquared!=previous.BoundsDistanceSquared)
            return candidate.BoundsDistanceSquared<previous.BoundsDistanceSquared;
        if(candidate.CenterDistanceSquared!=previous.CenterDistanceSquared)
            return candidate.CenterDistanceSquared<previous.CenterDistanceSquared;
        return candidate.Id<previous.Id;
    }
}
