namespace GaussianSplat.Core;

public enum OversizeMode { Reject=0, Clamp=1 }

/// <summary>Optional projection safeguards; all zero/default settings reproduce dev2.
/// SigmaFraction is a fraction of the shorter render-target edge, not a radius.
/// CenterMargin is an NDC limit (1 = screen edge); NearSigma is an eye-plane guard in depth sigmas.
/// These are heuristic approximations, not exact near-plane integration.</summary>
public readonly record struct ProjectionGuard(OversizeMode Mode=OversizeMode.Reject,float SigmaFraction=0,float CenterMargin=0,float NearSigma=0) {
    public float ResolveSigma(float pixels,int width,int height) {
        if(Mode is not (OversizeMode.Reject or OversizeMode.Clamp)||!float.IsFinite(pixels)||pixels<0||width<=0||height<=0||
            !float.IsFinite(SigmaFraction)||SigmaFraction<0||SigmaFraction>1||
            !float.IsFinite(CenterMargin)||CenterMargin<0||(CenterMargin>0&&CenterMargin<1)||CenterMargin>4||
            !float.IsFinite(NearSigma)||NearSigma<0||NearSigma>3|| (pixels>0&&SigmaFraction>0))
            throw new ArgumentException("Invalid projection guard: choose pixels OR fraction; center margin 0 or 1..4; near sigma 0..3.");
        return SigmaFraction>0?SigmaFraction*Math.Min(width,height):pixels;
    }
}

/// <summary>Backend-independent quality parameters. Platform defaults intentionally differ.</summary>
public readonly record struct RenderQuality(float Radius,float AlphaCutoff,bool TightBounds,float Variance,float MaxSigmaPixels,float MinOpacity,float Scale,ProjectionGuard Guard=default);
