using System.Numerics;

namespace GaussianSplat.Core;

/// <summary>Single symmetric selection camera in host world coordinates. Not an XR eye projection.</summary>
public readonly record struct SelectionView(Matrix4x4 View, float VerticalFov, int Width, int Height,
    float Near = .05f, float Far = 200f)
{
    public void Validate() {
        if(Width<=0||Height<=0||!float.IsFinite(VerticalFov)||VerticalFov<=0||VerticalFov>=180||
            !float.IsFinite(Near)||!float.IsFinite(Far)||Near<=0||Far<=Near||
            !Matrix4x4.Invert(View,out var inverse)||!float.IsFinite(inverse.GetDeterminant()))
            throw new ArgumentException("Invalid selection view.");
    }
}

/// <summary>Screen Area input in original model units, including the movement threshold.</summary>
public readonly record struct SelectionCamera(ReferenceCamera Camera,double Near,double Far,float MoveThreshold)
{
    public bool ChangedFrom(SelectionCamera old) =>
        Camera.Width!=old.Camera.Width||Camera.Height!=old.Camera.Height||Camera.Fx!=old.Camera.Fx||Camera.Fy!=old.Camera.Fy||
        Math.Abs(Near-old.Near)>1e-6*Math.Max(Near,old.Near)||Math.Abs(Far-old.Far)>1e-6*Math.Max(Far,old.Far)||
        Vector3.DistanceSquared(Camera.Position,old.Camera.Position)>=MoveThreshold*MoveThreshold||
        Vector3.Dot(Camera.Forward,old.Camera.Forward)<=.9961947f||Vector3.Dot(Camera.Right,old.Camera.Right)<=.9961947f;
    public float AngleFrom(SelectionCamera old)=>Math.Max(LiveViewTransform.AngleDegrees(Camera.Forward,old.Camera.Forward),
        LiveViewTransform.AngleDegrees(Camera.Right,old.Camera.Right));
}
