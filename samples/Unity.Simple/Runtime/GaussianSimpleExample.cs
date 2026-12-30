using System;
using System.Threading;
using GaussianSplat.Unity;
using UnityEngine;

namespace GaussianSplat.Unity.Samples
{
    // Small runtime example: add and replace a model while the other one keeps playing.
    public sealed class GaussianSimpleExample : MonoBehaviour
    {
        public Shader gaussianShader;
        private GaussianSplatPlayer robot, circle;
        private CancellationTokenSource request;
        private string status = "Add a model while the application is running.";
        private const string Robot = "GaussianSplatDotNet/robot-animated.glb";
        private const string Circle = "GaussianSplatDotNet/magic-circle.glb";
        private const string Torus = "GaussianSplatDotNet/torus-animated.glb";

        private async void AddOrReplace(bool left, string file)
        {
            if (request != null) return;
            var work = new CancellationTokenSource(); request = work;
            try
            {
                status = "Loading " + file;
                var model = left ? robot : circle;
                if (model == null)
                {
                    // All the actual loading/animation/rendering is in the library.
                    model = await GaussianSplatPlayer.CreateAsync(file, gaussianShader, transform, work.Token);
                    if (this == null || !isActiveAndEnabled || work.IsCancellationRequested)
                    { if (model != null) Destroy(model.gameObject); return; }
                    model.transform.localPosition = new Vector3(left ? -.65f : .65f, 0, 0);
                    if (left) robot = model; else circle = model;
                }
                else await model.LoadAsync(file, work.Token);
                status = "Ready: " + model.Count.ToString("N0") + " Gaussians";
            }
            catch (OperationCanceledException) { status = "Load cancelled"; }
            catch (Exception e) { status = e.Message; }
            finally { if (ReferenceEquals(request, work)) request = null; work.Dispose(); }
        }
        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(12,12,340,240), GUI.skin.box);
            GUILayout.Label(status);
            GUI.enabled = request == null;
            if (GUILayout.Button("Add / replace left: Robot")) AddOrReplace(true, Robot);
            if (GUILayout.Button("Add / replace right: Magic circle")) AddOrReplace(false, Circle);
            if (GUILayout.Button("Replace right: Torus")) AddOrReplace(false, Torus);
            if (GUILayout.Button("Remove left") && robot != null) { Destroy(robot.gameObject); robot = null; }
            if (GUILayout.Button("Remove right") && circle != null) { Destroy(circle.gameObject); circle = null; }
            GUI.enabled = request != null;
            if (GUILayout.Button("Cancel load")) request?.Cancel();
            GUI.enabled = true;
            GUILayout.EndArea();
        }
        private void OnDisable() => request?.Cancel();
    }
}
