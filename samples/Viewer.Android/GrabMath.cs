using System.Numerics;

namespace GaussianSplat.Quest;

// No Android or StereoKit dependencies: also compiled by CoreSmoke.
internal static class GrabMath
{
    internal readonly record struct Transform(Vector3 Position, Quaternion Rotation, float Scale);

    // Reduce the world-space model size when bringing it closer, keeping
    // size / distance approximately constant. Never enlarge on this action.
    internal static float ScaleForReach(float scale, float currentDistance, float targetDistance)
    {
        if(!float.IsFinite(currentDistance)||!float.IsFinite(targetDistance)||
            currentDistance<=0||targetDistance<=0)return scale;
        float ratio=MathF.Min(1f,targetDistance/currentDistance);
        return Math.Clamp(scale*ratio,.2f,3f);
    }

    internal static Transform One(Transform start, Vector3 pivot, Quaternion palm,
        Vector3 current, Quaternion currentPalm)
    {
        var delta = Quaternion.Normalize(currentPalm * Quaternion.Inverse(palm));
        return new(current + Vector3.Transform(start.Position-pivot,delta),
            Quaternion.Normalize(delta*start.Rotation),start.Scale);
    }

    internal static Quaternion FromTo(Vector3 from, Vector3 to)
    {
        if(from.LengthSquared()<1e-10f || to.LengthSquared()<1e-10f) return Quaternion.Identity;
        from=Vector3.Normalize(from);to=Vector3.Normalize(to);
        float dot=Math.Clamp(Vector3.Dot(from,to),-1f,1f);
        if(dot>1f-1e-7f)return Quaternion.Identity;
        if(dot< -1f+1e-6f) {
            var basis=MathF.Abs(from.X)<.8f?Vector3.UnitX:Vector3.UnitY;
            return Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(from,basis)),MathF.PI);
        }
        return Quaternion.Normalize(new Quaternion(Vector3.Cross(from,to),1f+dot));
    }

    internal static Transform Two(Transform start, Vector3 left, Vector3 right,
        Vector3 currentLeft, Vector3 currentRight)
    {
        var before=right-left;var after=currentRight-currentLeft;
        if(before.Length()<.04f||after.Length()<.04f)return start;
        var delta=FromTo(before,after);
        float scale=Math.Clamp(start.Scale*after.Length()/before.Length(),.2f,3f);
        var center=(left+right)*.5f;var currentCenter=(currentLeft+currentRight)*.5f;
        return new(currentCenter+Vector3.Transform((start.Position-center)*(scale/start.Scale),delta),
            Quaternion.Normalize(delta*start.Rotation),scale);
    }
}
