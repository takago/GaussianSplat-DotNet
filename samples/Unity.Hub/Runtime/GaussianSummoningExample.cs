using System;
using System.Threading;
using System.Threading.Tasks;
using GaussianSplat.Core;
using GaussianSplat.Core.Remote;
using UnityEngine;
using N = System.Numerics;

namespace GaussianSplat.Unity.Samples
{
    // Desktop URP sample. Select a verified Hub Object, or replay the bundled robot locally.
    public sealed class GaussianSummoningExample : MonoBehaviour
    {
        public Shader gaussianShader;
        public float riseSeconds=3f, fadeSeconds=.7f;
        public GaussianObjectQuality quality=GaussianObjectQuality.Balanced;
        private GaussianSplatPlayer circle, target;
        private CancellationTokenSource work;
        private ServerProfile profile;
        private RemoteManifest[] items=Array.Empty<RemoteManifest>();
        private string query="", status="Choose a Hub Object or the local robot.";
        private int offset,total;
        private bool rising;
        private double elapsed;
        private float minY,maxY;
        private Vector2 scroll;
        private const string CirclePath="GaussianSplatDotNet/magic-circle.glb";
        private const string RobotPath="GaussianSplatDotNet/robot-animated.glb";
        private const float PlaneY=-.45f;

        private GaussianSplatPlayer NewHidden(string name)
        {
            var obj=new GameObject(name); obj.SetActive(false); obj.transform.SetParent(transform,false);
            var p=obj.AddComponent<GaussianSplatPlayer>();
            p.gaussianShader=gaussianShader; p.loadOnEnable=false; p.playOnLoad=false;
            p.SetAppearance(new GaussianAppearance(0)); obj.SetActive(true); return p;
        }
        private async Task EnsureCircle(CancellationToken ct)
        {
            if(circle!=null && circle.IsLoaded) return;
            var p=NewHidden("Summoning circle");
            try {
                p.modelSize=1.55f; p.quality=GaussianObjectQuality.Full;
                await p.LoadAsync(CirclePath,ct); ct.ThrowIfCancellationRequested();
                p.transform.localPosition=new Vector3(0,PlaneY,0);
                p.Play(); circle=p;
            } catch { if(p!=null) Destroy(p.gameObject); throw; }
        }
        private void ShowCircle() { circle.SetAppearance(GaussianAppearance.Normal); circle.Play(); }
        private async void Run(Func<CancellationToken,Task> action)
        {
            if(work!=null || rising) return;
            var cts=new CancellationTokenSource(); work=cts;
            try { await action(cts.Token); }
            catch(OperationCanceledException) { status="Cancelled."; }
            catch(Exception e) { status="Summoning operation failed: "+e.GetType().Name; }
            finally {
                if(!rising && circle!=null) circle.SetAppearance(new GaussianAppearance(0));
                work=null; cts.Dispose();
            }
        }
        private void Search(int start) => Run(async ct=> {
            profile ??= GaussianHubClient.ResolveProfile();
            using(var hub=GaussianHubClient.FromProfile(profile)) {
                status=await hub.TestConnectionAsync(ct);
                var page=await hub.ListAsync(query,start,ct); ct.ThrowIfCancellationRequested();
                items=page.Items;offset=page.Offset;total=page.Total;
                status=$"Objects: {total} (rejected {page.Rejected})";
            }
        });
        private void Summon(Guid? id) => Run(async ct=> {
            // Keep the old target until a fully decoded replacement succeeds.
            status="Preparing the summoning circle...";
            await EnsureCircle(ct); ShowCircle();
            var p=NewHidden("Summoned Object"); p.quality=quality;
            try {
                status="Loading / verifying the Object...";
                if(id.HasValue) {
                    profile ??= GaussianHubClient.ResolveProfile();
                    using(var hub=GaussianHubClient.FromProfile(profile)) await hub.LoadAsync(p,id.Value,ct);
                } else await p.LoadAsync(RobotPath,ct);
                ct.ThrowIfCancellationRequested();
                if(this==null || !isActiveAndEnabled) throw new OperationCanceledException(ct);
                p.Pause(); if(p.ClipCount>0) p.Seek(0);
                var bounds=p.LocalBounds; minY=bounds.min.y; maxY=bounds.max.y;
                // Validate before replacing the old model.
                _=GaussianSummoning.Evaluate(0,minY,maxY,riseSeconds,fadeSeconds);
                if(target!=null) Destroy(target.gameObject); target=p; p=null;
                BeginRise();
            } finally { if(p!=null) Destroy(p.gameObject); }
        });
        private void BeginRise()
        {
            elapsed=0; rising=true; ShowCircle(); ApplyFrame();
            status=$"Summoning {target.Count:N0}/{target.SourceCount:N0} Gaussians...";
        }
        private void Replay() => Run(async ct=> {
            if(target==null) return;
            await EnsureCircle(ct); ct.ThrowIfCancellationRequested();
            target.Pause(); if(target.ClipCount>0) target.Seek(0);
            var b=target.LocalBounds; minY=b.min.y; maxY=b.max.y;
            _=GaussianSummoning.Evaluate(0,minY,maxY,riseSeconds,fadeSeconds);
            BeginRise();
        });
        private void ApplyFrame()
        {
            var f=GaussianSummoning.Evaluate(elapsed,minY,maxY,riseSeconds,fadeSeconds);
            target.transform.localPosition=new Vector3(0,PlaneY+f.OffsetY,0);
            // Plane remains fixed in world space while the Object moves. Supports a rotated host.
            var normal=transform.localToWorldMatrix.inverse.transpose.MultiplyVector(Vector3.up).normalized;
            var origin=transform.TransformPoint(new Vector3(0,PlaneY,0));
            var plane=new N.Vector4(normal.x,normal.y,normal.z,-Vector3.Dot(normal,origin));
            target.SetAppearance(f.Clip?new GaussianAppearance(1,plane):GaussianAppearance.Normal);
            circle.SetAppearance(new GaussianAppearance(f.CircleOpacity));
            if(f.Complete) { rising=false; target.Play(); status=$"Ready: {target.Count:N0}/{target.SourceCount:N0} Gaussians"; }
        }
        private void Update() { if(rising && target!=null && circle!=null) { elapsed+=Time.unscaledDeltaTime; ApplyFrame(); } }
        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(12,12,390,Mathf.Max(180,Screen.height-24)),GUI.skin.box);
            GUILayout.Label("Gaussian Summoning"); GUILayout.Label(status);
            GUI.enabled=work==null && !rising;
            if(GUILayout.Button("Summon bundled robot (no Hub)")) Summon(null);
            if(target!=null && GUILayout.Button("Replay displayed Object")) Replay();
            query=GUILayout.TextField(query,200);
            if(GUILayout.Button("Search Hub Objects")) Search(0);
            scroll=GUILayout.BeginScrollView(scroll);
            foreach(var item in items) if(GUILayout.Button($"{item.Name} | {item.Format} | {item.GaussianCount:N0}")) { Summon(item.Id); break; }
            if(offset>0 && GUILayout.Button("Previous")) Search(Math.Max(0,offset-RemoteClient.PageSize));
            if(offset+RemoteClient.PageSize<total && GUILayout.Button("Next")) Search(offset+RemoteClient.PageSize);
            GUILayout.EndScrollView();
            GUI.enabled=work!=null;
            if(GUILayout.Button("Cancel load")) work?.Cancel();
            GUI.enabled=true; GUILayout.EndArea();
        }
        private void OnDisable()
        {
            work?.Cancel(); rising=false;
            if(circle!=null) { Destroy(circle.gameObject);circle=null; }
            if(target!=null) { Destroy(target.gameObject);target=null; }
        }
    }
}
