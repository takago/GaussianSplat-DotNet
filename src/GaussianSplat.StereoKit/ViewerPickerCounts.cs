using GaussianSplat.Core;

namespace GaussianSplat.StereoKit;

/// <summary>UI-thread-owned source metadata cache. One bounded worker at a time;
/// generation changes discard stale results without blocking the frame loop.</summary>
internal sealed class ViewerPickerCounts
{
    private readonly Dictionary<string,int?> counts=new(StringComparer.Ordinal);
    private int generation;
    private Task<(int Generation,(string Path,int? Count)[] Counts)>? work;

    public void Clear(){counts.Clear();generation++;}
    public void Invalidate(string path){counts.Remove(path);generation++;}
    public bool TryGetValue(string path,out int? count)=>counts.TryGetValue(path,out count);
    public bool ContainsKey(string path)=>counts.ContainsKey(path);
    public string Label(string path)=>counts.TryGetValue(path,out int? n)?(n.HasValue?$"{n.Value:N0}":"?"):"...";

    public void Update(IEnumerable<string> paths)
    {
        if(work is {IsCompleted:true}){
            if(work.IsCompletedSuccessfully){
                var result=work.Result;
                if(result.Generation==generation)
                    foreach(var item in result.Counts)counts[item.Path]=item.Count;
            }
            else if(work.IsFaulted){_ = work.Exception;}
            work=null;
        }
        if(work!=null)return;
        var missing=paths.Distinct(StringComparer.Ordinal).Where(p=>!counts.ContainsKey(p)).Take(6).ToArray();
        if(missing.Length==0)return;
        int current=generation;
        work=Task.Run(()=>(current,missing.Select(p=>(p,ViewerModelCount.TryRead(p))).ToArray()));
    }
}
