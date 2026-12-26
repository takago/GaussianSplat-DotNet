using System.Numerics;

namespace GaussianSplat.Core;

/// <summary>Extra pixel margins beyond the existing symmetric margin, in the current selection camera.
/// Estimate direction from the forecast forward ray only; not a future frustum union or parallax correction.</summary>
public readonly record struct DirectionalMargin(double Left,double Right,double Top,double Bottom)
{
    public bool Active=>Left>0||Right>0||Top>0||Bottom>0;
    public static DirectionalMargin FromCameras(ReferenceCamera current,ReferenceCamera future) {
        if(current.Width<=0||current.Height<=0||!float.IsFinite(current.Fx)||!float.IsFinite(current.Fy)||current.Fx<=0||current.Fy<=0)
            throw new ArgumentException("Invalid directional camera intrinsics.");
        double depth=Vector3.Dot(future.Forward,current.Forward);
        if(!double.IsFinite(depth)||depth<=.1)return default;
        double x=current.Fx*(double)Vector3.Dot(future.Forward,current.Right)/depth;
        double y=current.Fy*(double)Vector3.Dot(future.Forward,current.Down)/depth;
        if(!double.IsFinite(x)||!double.IsFinite(y))return default;
        // Limit the extra margin independently to 35% of the corresponding image dimension.
        // Sub-pixel orientation noise and pure translation do not trigger an extra scan region.
        x=Math.Abs(x)<1?0:Math.Clamp(x,-.35*current.Width,.35*current.Width);
        y=Math.Abs(y)<1?0:Math.Clamp(y,-.35*current.Height,.35*current.Height);
        return new(Math.Max(0,-x),Math.Max(0,x),Math.Max(0,-y),Math.Max(0,y));
    }
}
