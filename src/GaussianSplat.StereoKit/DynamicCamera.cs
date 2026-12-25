using GaussianSplat.Core;
using StereoKit;
using System.Numerics;

namespace GaussianSplat.StereoKit;

/// <summary>Single head camera for Screen Area selection. No native XR calls.</summary>
public sealed class DynamicCamera
{
    public SelectionView Capture(bool xr,int width,int height,float desktopFov=60,float near=.05f,float far=200) {
        var pose=Input.Head;
        var world=DynamicGaussianRenderer.Numerics(Matrix.TRS(pose.position,pose.orientation,1));
        if(!Matrix4x4.Invert(world,out var view))throw new InvalidOperationException("Invalid head pose");
        return new(view,xr?90:desktopFov,width,height,near,far);
    }
}
