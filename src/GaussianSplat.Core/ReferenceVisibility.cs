using System.Numerics;
namespace GaussianSplat.Core;

/// <summary>Conservative screen-bound test for the current shader, in original model space.
/// No near/far rejection: retain ambiguous or nonfinite projections for GPU handling.</summary>
public static class ReferenceVisibility {
    public static bool MayBeVisible(Gaussian g, Matrix4x4 viewProjection, RenderQuality quality, int width, int height) {
        var c=Vector4.Transform(new Vector4(g.Center,1),viewProjection);
        if(!float.IsFinite(c.W)||c.W<=.0001f)return true;
        float x=c.X/c.W,y=c.Y/c.W;
        Vector2 Project(Vector3 axis) {
            var d=Vector4.Transform(new Vector4(axis*quality.Scale,0),viewProjection);
            return new((d.X-x*d.W)/c.W,(d.Y-y*d.W)/c.W);
        }
        var a=Project(g.AxisX);var b=Project(g.AxisY);var d=Project(g.AxisZ);
        float px=2f/width,py=2f/height;
        float ex=quality.Radius*MathF.Sqrt(a.X*a.X+b.X*b.X+d.X*d.X+quality.Variance*px*px);
        float ey=quality.Radius*MathF.Sqrt(a.Y*a.Y+b.Y*b.Y+d.Y*d.Y+quality.Variance*py*py);
        if(!float.IsFinite(x)||!float.IsFinite(y)||!float.IsFinite(ex)||!float.IsFinite(ey))return true;
        // Additional NDC margin for float/GPU differences; ignore optional tighter opacity bounds.
        return MathF.Abs(x)-ex<=1.001f && MathF.Abs(y)-ey<=1.001f;
    }
}
