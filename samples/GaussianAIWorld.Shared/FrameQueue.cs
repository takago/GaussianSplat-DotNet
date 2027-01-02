using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace GSdnt.ContentRuntime;

// Worker-to-frame handoff. Stop on the owning frame thread before destroying render resources.
public sealed class FrameQueue
{
    readonly object gate=new object();
    readonly Queue<(Func<Task> run,TaskCompletionSource<bool> done)> queue=new Queue<(Func<Task>,TaskCompletionSource<bool>)>();
    bool stopped;
    public Task Post(Func<Task> action)
    {
        var done=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock(gate) { if(stopped) done.SetCanceled(); else queue.Enqueue((action,done)); }
        return done.Task;
    }
    public void Pump()
    {
        // Bound work per frame, including GPU construction.
        (Func<Task> run,TaskCompletionSource<bool> done) item;
        lock(gate) { if(stopped||queue.Count==0)return; item=queue.Dequeue(); }
        Execute(item.run,item.done);
    }
    static async void Execute(Func<Task> run,TaskCompletionSource<bool> done)
    {
        try { await run(); done.TrySetResult(true); }
        catch(OperationCanceledException) { done.TrySetCanceled(); }
        catch(Exception e) { done.TrySetException(e); }
    }
    public void Stop()
    {
        lock(gate) { stopped=true; while(queue.Count>0)queue.Dequeue().done.TrySetCanceled(); }
    }
}
