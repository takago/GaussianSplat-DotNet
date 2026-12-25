using Android.App;
using StereoKit;
using AndroidProcess = Android.OS.Process;

namespace GaussianSplat.Quest;

/// <summary>One StereoKit XR lifetime per process. Mirrors the relaunch workaround
/// used by MotionAI, without a dependency on that project.</summary>
internal sealed class AndroidXrProcess
{
    const string Tag = "GaussianSplat-XR";
    // Intentionally never cleared. Native XR state is reset by process exit.
    static AndroidXrProcess? owner;
    int stopping;

    public static void Trace(Activity activity, string state) =>
        global::Android.Util.Log.Info(Tag, $"pid={AndroidProcess.MyPid()} task={activity.TaskId} activity={activity.GetHashCode():x} {state}");

    public void RequestStop() => Interlocked.Exchange(ref stopping, 1);
    bool StopRequested() => Volatile.Read(ref stopping) != 0;

    public static AndroidXrProcess? Start(Activity activity, Action<Func<bool>> run, Action? notifyFailure = null)
    {
        var instance = new AndroidXrProcess();
        var previous = Interlocked.CompareExchange(ref owner, instance, null);
        if (previous != null)
        {
            Trace(activity, "duplicate Activity; requesting previous XR worker stop; relaunch after exit");
            previous.RequestStop();
            activity.Finish();
            return null;
        }

        void FinishAndRecycle()
        {
            activity.RunOnUiThread(() =>
            {
                try
                {
                    Trace(activity, "XR worker finished; finish Activity and recycle app process");
                    if (!activity.IsFinishing && !activity.IsDestroyed) activity.Finish();
                }
                finally { AndroidProcess.KillProcess(AndroidProcess.MyPid()); }
            });
        }

        void ReportFailure(Exception error)
        {
            global::Android.Util.Log.Error(Tag, error.ToString());
            if (notifyFailure != null)
                activity.RunOnUiThread(() => { if (!activity.IsDestroyed && !activity.IsFinishing) notifyFailure(); });
        }

        var thread = new Thread(() =>
        {
            try
            {
                Trace(activity, $"XR worker start managedThread={Environment.CurrentManagedThreadId}");
                if (!instance.StopRequested())
                {
                    SK.AndroidActivity = activity;
                    run(instance.StopRequested);
                }
            }
            catch (Exception error) { ReportFailure(error); }
            finally { FinishAndRecycle(); }
        }) { Name = "GaussianSplat XR" };
        try { thread.Start(); }
        catch (Exception error) { ReportFailure(error); FinishAndRecycle(); }
        return instance;
    }
}
