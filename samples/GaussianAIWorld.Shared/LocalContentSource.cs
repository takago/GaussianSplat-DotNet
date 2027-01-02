using System;
using System.Threading;
using System.Threading.Tasks;

namespace GSdnt.ContentRuntime;

// Explicitly local fixture, not a Hub UUID or a generation emulator.
public sealed class LocalContentSource : IContentSource
{
    public static readonly Guid RobotId=new Guid("bf47710c-34bc-40de-bb80-f37a8ad40b8e");
    readonly string path;
    public LocalContentSource(string path) { this.path=path; }
    public Task<ContentInfo[]> SearchContentAsync(string query,int offset,CancellationToken ct)
    { ct.ThrowIfCancellationRequested(); return Task.FromResult(offset==0&&"Robot".IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0?new[]{new ContentInfo(RobotId,"Robot")}:Array.Empty<ContentInfo>()); }
    public Task<PreparedContent> DownloadAsync(Guid id,CancellationToken ct)
    { ct.ThrowIfCancellationRequested(); if(id!=RobotId)throw new ArgumentException("Unknown local fixture."); return Task.FromResult(new PreparedContent(id,path,0)); }
    public Task<PreparedContent> GenerateAsync(string name,string prompt,Action<Guid> jobStarted,CancellationToken ct)
        =>Task.FromException<PreparedContent>(new NotSupportedException("Local fixture does not generate content."));
}
