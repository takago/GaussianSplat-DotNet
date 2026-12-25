namespace GaussianSplat.Core;

/// <summary>Backend-independent quality parameters. Platform defaults intentionally differ.</summary>
public readonly record struct RenderQuality(float Radius,float AlphaCutoff,bool TightBounds,float Variance,float MaxSigmaPixels,float MinOpacity,float Scale);
