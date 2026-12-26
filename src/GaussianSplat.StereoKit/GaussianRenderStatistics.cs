namespace GaussianSplat.StereoKit;

public sealed record GaussianRenderStatistics(int SourceCount,int SelectedCount,int EligibleCount,bool Selecting,
    double SelectMilliseconds,double PrepareMilliseconds,double CommitMilliseconds,double SortMilliseconds,
    double RequestAgeMilliseconds,double Retention,int Updates,int Discarded,string? Error)
{
    public int EmptyResults {get;init;}
    public bool HoldingPrevious {get;init;}
    public double PendingAgeMilliseconds {get;init;}
    public double ViewErrorDegrees {get;init;}
    // Diagnostic ages are CPU monotonic-clock measurements, not GPU fence times.
    public bool HasAppliedSelection {get;init;}
    public double AppliedRequestAgeMilliseconds {get;init;} = -1;
    public double ResidentDataAgeMilliseconds {get;init;} = -1;
    public double FirstDrawSubmitAgeMilliseconds {get;init;} = -1;
    public double ViewPositionErrorSourceUnits {get;init;} = -1;
}
