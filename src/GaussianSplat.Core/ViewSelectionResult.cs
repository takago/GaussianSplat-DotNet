namespace GaussianSplat.Core;

public sealed record ViewSelectionResult(int[] SourceIds, int EligibleCount) {
    public int PrefetchCount {get;init;}
    public int PrefetchCandidates {get;init;}
    public int PrefetchEvaluated {get;init;}
    public int DirectionalEvaluated {get;init;}
    public int DirectionalExtraProjected {get;init;}
    public AdaptiveCoverageReport? AdaptiveCoverage {get;init;}
}
