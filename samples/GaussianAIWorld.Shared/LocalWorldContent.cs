using System;
using System.Threading;
using System.Threading.Tasks;

namespace GSdnt.WorldRuntime;

// Explicitly local fixture, not a Hub UUID or a generation emulator.
public sealed class LocalWorldContent : IWorldContent
{
    public static readonly Guid RobotId=new Guid("bf47710c-34bc-40de-bb80-f37a8ad40b8e");
    readonly string path;
    public LocalWorldContent(string path) { this.path=path; }
    public Task<ContentObject[]> SearchAsync(string query,int offset,CancellationToken ct)
    { ct.ThrowIfCancellationRequested(); return Task.FromResult(offset==0&&"Robot".IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0?new[]{new ContentObject(RobotId,"Robot")}:Array.Empty<ContentObject>()); }
    public Task<PreparedObject> DownloadAsync(Guid id,CancellationToken ct)
    { ct.ThrowIfCancellationRequested(); if(id!=RobotId)throw new ArgumentException("Unknown local fixture."); return Task.FromResult(new PreparedObject(id,path,0)); }
    public Task<PreparedObject> GenerateAsync(string name,string prompt,Action<Guid> jobStarted,CancellationToken ct)
        =>Task.FromException<PreparedObject>(new NotSupportedException("Local fixture does not generate content."));
}
