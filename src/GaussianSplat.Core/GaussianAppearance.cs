using System;
using System.Numerics;

namespace GaussianSplat.Core;

/// <summary>Per-object appearance. Plane is in WORLD coordinates, dot(n,p)+d >= 0 retained.
/// Normal is normalized together with d. No change to the source Gaussian records.</summary>
public readonly struct GaussianAppearance
{
    public float Opacity { get; }
    public bool ClipEnabled { get; }
    public Vector4 Plane { get; }
    public static GaussianAppearance Normal => new GaussianAppearance(1);
    public GaussianAppearance(float opacity, Vector4? clipPlane = null)
    {
        if (!float.IsFinite(opacity) || opacity < 0 || opacity > 1)
            throw new ArgumentOutOfRangeException(nameof(opacity));
        Opacity = opacity; ClipEnabled = clipPlane.HasValue; Plane = Vector4.Zero;
        if (clipPlane is Vector4 p)
        {
            float length = new Vector3(p.X,p.Y,p.Z).Length();
            if (!float.IsFinite(length) || length < 1e-6f || !float.IsFinite(p.W))
                throw new ArgumentException("Expected a finite nonzero clipping plane.", nameof(clipPlane));
            Plane = p / length;
            if (!float.IsFinite(Plane.W)) throw new ArgumentException("Plane offset overflow.", nameof(clipPlane));
        }
    }
}

/// <summary>Shared, frame-rate-independent rise/fade sequence. Bounds are in model space,
/// with Y up and scale already applied. Keep the object in its initial pose until rise ends.</summary>
public static class GaussianSummoning
{
    public readonly struct Frame
    {
        public float OffsetY { get; }
        public float CircleOpacity { get; }
        public bool Clip { get; }
        public bool Complete { get; }
        public Frame(float y,float alpha,bool clip,bool complete)
        { OffsetY=y; CircleOpacity=alpha; Clip=clip; Complete=complete; }
    }
    public static Frame Evaluate(double seconds, float minY, float maxY,
        float riseSeconds = 3, float fadeSeconds = .7f, float margin = .04f)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) ||
            !float.IsFinite(minY) || !float.IsFinite(maxY) || maxY < minY ||
            !float.IsFinite(riseSeconds) || riseSeconds <= 0 ||
            !float.IsFinite(fadeSeconds) || fadeSeconds <= 0 ||
            !float.IsFinite(margin) || margin < 0)
            throw new ArgumentOutOfRangeException("Invalid summoning time or bounds.");
        float t=(float)Math.Max(0,Math.Min(1,seconds/riseSeconds));
        float eased=t*t*(3-2*t);
        float start=-maxY-margin, end=-minY;
        float fade=(float)Math.Max(0,Math.Min(1,(seconds-riseSeconds)/fadeSeconds));
        return new Frame(t>=1?end:start+(end-start)*eased,1-fade,t<1,fade>=1);
    }
}
