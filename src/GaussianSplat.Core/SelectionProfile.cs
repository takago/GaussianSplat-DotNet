using System.Diagnostics;

namespace GaussianSplat.Core;

/// <summary>Optional per-request CPU timings; sampled score/heap ticks are not total phase times.</summary>
public sealed class SelectionProfile {
    public const int SampleStride=256;
    public int Visited {get;internal set;}
    public int Eligible {get;internal set;}
    public int HeapInserted {get;internal set;}
    public int HeapReplaced {get;internal set;}
    public int ScoreSamples {get;internal set;}
    public int HeapSamples {get;internal set;}
    public long ScoreTicks {get;internal set;}
    public long HeapTicks {get;internal set;}
    public double SetupMilliseconds {get;internal set;}
    public double ScanMilliseconds {get;internal set;}
    public double ExportMilliseconds {get;internal set;}
    public double ScoreSampleNanoseconds=>ScoreSamples==0?0:ScoreTicks*1e9/Stopwatch.Frequency/ScoreSamples;
    public double HeapSampleNanoseconds=>HeapSamples==0?0:HeapTicks*1e9/Stopwatch.Frequency/HeapSamples;
}
