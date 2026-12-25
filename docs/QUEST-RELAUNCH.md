# Quest relaunch regression test

The initial Quest viewer could show overlapping images on a second launch.
The process-lifetime workaround follows MotionAI's AndroidXrProcess pattern:
only one XR worker is allowed per app process. On normal Exit or Activity
destruction the worker stops, the existing QuestViewer finally block completes
sorting and calls SK.Shutdown, then the Activity finishes and its own process
is recycled. OnPause alone does not stop XR. A duplicate Activity during
shutdown requests the previous worker to stop instead of starting a second one.

Install the updated APK, then launch and close via the in-app Exit button at
least three times. The donut and UI should remain single and stereoscopic.
Also open and close the Quest system menu, then resume. Pause must not cause
an unwanted process recycle. Check logs with:

    adb logcat -s GaussianSplat-XR GaussianSplatViewer

Expect one worker start per process, a worker-finished/recycle log at normal
exit, and a fresh process on the next launch. Reopen after worker shutdown;
a launch arriving during shutdown may need to be retried. Models in app
storage are not removed. Device verification of this workaround is pending.
