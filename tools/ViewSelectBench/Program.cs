using GaussianSplat.Core;
using System.Diagnostics;
using System.Text.Json;

if(args.Length is <2 or >4) { Console.Error.WriteLine("Usage: ViewSelectBench MODEL CAMERAS [count=50000] [rounds=3]"); return 2; }
int count=args.Length>2?int.Parse(args[2]):50000, rounds=args.Length>3?int.Parse(args[3]):3;
if(count<1||count>SplatSelectionSource.MaxRecords||rounds<1||rounds>100)throw new ArgumentOutOfRangeException();
var source=SplatSelectionSource.Load(args[0],keepRecords:false);
var cameras=ReferenceCamera.Load(args[1]);
var watch=Stopwatch.StartNew();var index=new ScreenAreaIndex(source.Splats);double build=watch.Elapsed.TotalMilliseconds;
Console.WriteLine(JsonSerializer.Serialize(new {source=source.Count,cells=index.CellCount,index_ms=build}));
foreach(double radius in new[]{2d,3d})
{
    int[] previous=[];
    for(int round=0;round<rounds;round++) foreach(var camera in cameras)
    {
        long start=GC.GetAllocatedBytesForCurrentThread();watch.Restart();
        var full=ScreenAreaSelector.Select(source.Splats,camera,count,radius);
        double fullMs=watch.Elapsed.TotalMilliseconds;long fullBytes=GC.GetAllocatedBytesForCurrentThread()-start;
        start=GC.GetAllocatedBytesForCurrentThread();watch.Restart();
        var indexed=ScreenAreaSelector.Select(source.Splats,camera,count,radius,index:index);
        double gridMs=watch.Elapsed.TotalMilliseconds;long gridBytes=GC.GetAllocatedBytesForCurrentThread()-start;
        if(full.EligibleCount!=indexed.EligibleCount||!full.SourceIds.AsSpan().SequenceEqual(indexed.SourceIds))throw new InvalidOperationException("Grid parity failed: "+camera.Name);
        var stable=ScreenAreaSelector.Select(source.Splats,camera,count,radius,index:index,previousIds:previous,retention:.15,margin:.15);
        var stableFull=ScreenAreaSelector.Select(source.Splats,camera,count,radius,previousIds:previous,retention:.15,margin:.15);
        if(stable.EligibleCount!=stableFull.EligibleCount||!stable.SourceIds.AsSpan().SequenceEqual(stableFull.SourceIds))throw new InvalidOperationException("Stable grid parity failed: "+camera.Name);
        double? keep=previous.Length==0?null:(double)previous.Intersect(stable.SourceIds).Count()/previous.Length;
        previous=stable.SourceIds;
        Console.WriteLine(JsonSerializer.Serialize(new {round,camera=camera.Name,radius,selected=full.SourceIds.Length,eligible=full.EligibleCount,full_ms=fullMs,grid_ms=gridMs,full_allocated=fullBytes,grid_allocated=gridBytes,stable_keep=keep,exact=true}));
    }
}
return 0;
