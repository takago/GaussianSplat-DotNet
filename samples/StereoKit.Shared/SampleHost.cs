using GaussianSplat.Core;
using GaussianSplat.StereoKit;
using StereoKit;
using System.Diagnostics;

// Shared *sample* host, not a new library API. The individual entry points show
// what to load; this file shows the actual StereoKit frame-loop integration.
internal sealed record Prepared(ViewerModelData Data, bool IsScene, ReferenceCamera[] Cameras);

internal static class SampleHost
{
    internal static DynamicQuality Quality(bool xr, int budget = 50_000) =>
        DynamicQuality.ViewerDefaults(budget, xr ? .75f : 1f) with
        { AdaptiveObjectSelection = true, SceneSelection = SceneSelectionMode.AdaptiveRoundedRect };

    internal static Prepared Load(string path, bool scene, DynamicQuality quality,
        CancellationToken ct, string? cameraPath = null)
    {
        // Preserve the v0.2.3 Object policy; never substitute uniform sampling.
        var data = scene
            ? ViewerModelData.Load(path, ViewerRenderPolicy.ForPlacement(path, true), quality.Budget, token: ct)
            : ViewerModelData.LoadObject(path, quality, token: ct);
        var cameras = cameraPath is null ? Array.Empty<ReferenceCamera>() : CameraImporter.Load(cameraPath);
        if (cameraPath is not null && cameras.Length == 0)
            throw new InvalidDataException("No cameras in the specified sidecar.");
        ct.ThrowIfCancellationRequested();
        return new Prepared(data, scene, cameras);
    }

    // SK.Initialize, all GPU work, and SK.Shutdown remain on the calling thread.
    // Network access and CPU parsing run on a worker, never inside the frame loop.
    internal static int Run(string title, string assets, bool xr, DynamicQuality quality,
        Func<CancellationToken, Action<string>, Task<Prepared>> prepare)
    {
        if (!SK.Initialize(new SKSettings { appName = title, assetsFolder = Path.GetFullPath(assets),
            mode = xr ? AppMode.XR : AppMode.Simulator })) return 2;
        using var cancel = new CancellationTokenSource();
        Task<Prepared>? work = null;
        DynamicGaussianRenderer? dynamicRenderer = null;
        GaussianRenderer? fixedRenderer = null;
        try
        {
            if (!xr) Renderer.SetFOV(60);
            Renderer.SetClip(.05f, 200);
            var shader = Shader.FromFile("gaussian.hlsl.sks") ?? Shader.FromFile("gaussian.sks")
                ?? throw new InvalidOperationException("Shader missing; run make build and supply its Assets directory.");
            string status = "Preparing model...";
            void Report(string value) { Volatile.Write(ref status, value); Console.WriteLine(value); }
            work = Task.Run(() => prepare(cancel.Token, Report), cancel.Token);
            Prepared? prepared = null;
            var camera = new DynamicCamera();
            var grab = new ModelGrab();
            Pose pose = default, panel = default;
            bool panelPlaced = false, placed = false;
            float scale = 1;
            int width = 0, height = 0;
            var clock = new Stopwatch();
            while (SK.Step(() =>
            {
                var info = SK.System;
                if (info.displayWidth <= 0 || info.displayHeight <= 0) return;
                var head = Input.Head;
                if (!panelPlaced)
                {
                    panel = new Pose(head.position + head.Forward * .7f, head.orientation);
                    panelPlaced = true;
                }
                if (prepared is null)
                {
                    if (!work.IsCompleted)
                    {
                        UI.WindowBegin("Loading", ref panel, new Vec2(.32f, 0));
                        UI.Label(Volatile.Read(ref status));
                        if (UI.Button("Cancel wait")) cancel.Cancel();
                        UI.WindowEnd();
                        return;
                    }
                    // Completed task: GetResult cannot wait for network on the frame thread.
                    prepared = work.GetAwaiter().GetResult();
                    var data = prepared.Data;
                    if (data.Source is not null)
                    {
                        dynamicRenderer = new DynamicGaussianRenderer(data.Source, shader, quality,
                            selectionReference: prepared.Cameras.FirstOrDefault());
                        dynamicRenderer.SetPrefetchAllowed(prepared.IsScene);
                    }
                    else
                    {
                        if (data.Player is not null && data.Scene!.Clips.Length > 0)
                            data.Player.Evaluate(0, 0);
                        fixedRenderer = new GaussianRenderer(data.Model!, shader, data.Linearize,
                            scene: data.Scene, player: data.Player) { AsyncSort = data.Player is null };
                    }
                    grab.SetBounds(data.Minimum, data.Maximum);
                    clock.Start();
                    Console.WriteLine($"Ready: {data.Mode}, {data.Count:N0}/{data.SourceCount:N0}");
                }
                if (!placed)
                {
                    if (prepared.IsScene && prepared.Cameras.Length > 0)
                    {
                        var p = LiveViewTransform.AlignNormalizedLevel(prepared.Cameras[0],
                            prepared.Data.Normalization, LiveViewTransform.EstimateUp(prepared.Cameras),
                            head.position, head.orientation);
                        pose = new Pose(p.Position, p.Rotation); scale = p.Scale;
                    }
                    else
                    {
                        pose = new Pose(head.position + head.Forward * 1.2f, Quat.Identity);
                        if (prepared.IsScene) Console.WriteLine("No camera sidecar: overview placement only.");
                    }
                    placed = true;
                }
                // Pinch an Object to translate/rotate; two hands to scale.
                if (!prepared.IsScene) grab.Step(ref pose, ref scale, Quat.Identity);
                var transform = Matrix.TRS(pose.position, pose.orientation, scale);
                if (dynamicRenderer is not null)
                {
                    dynamicRenderer.Update(transform, camera.Capture(xr, info.displayWidth, info.displayHeight));
                    dynamicRenderer.Draw();
                }
                else
                {
                    if (width != info.displayWidth || height != info.displayHeight)
                    {
                        width = info.displayWidth; height = info.displayHeight;
                        fixedRenderer!.ApplyQuality(new RenderQuality(quality.Radius, 1f/255f,
                            quality.TightBounds, 0, 0, 0, 1), width, height);
                    }
                    var player = prepared.Data.Player;
                    if (player is not null && player.Scene.Clips.Length > 0)
                    {
                        player.Evaluate(0, clock.Elapsed.TotalSeconds);
                        fixedRenderer!.SetPose(player);
                    }
                    fixedRenderer!.Draw(transform);
                }
            })) { }
            return cancel.IsCancellationRequested ? 130 : 0;
        }
        catch (OperationCanceledException) { Console.WriteLine("Local wait cancelled."); return 130; }
        catch (Exception e) { Console.Error.WriteLine($"Sample failed: {e.GetType().Name}. {e.Message}"); return 1; }
        finally
        {
            cancel.Cancel();
            // A remote job is NOT cancelled by stopping local polling.
            try { if (work is not null) work.GetAwaiter().GetResult(); } catch { }
            try { dynamicRenderer?.Dispose(); }
            finally { try { fixedRenderer?.CompleteSort(); } finally { SK.Shutdown(); } }
        }
    }
}
