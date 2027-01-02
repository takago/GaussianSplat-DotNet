using System;
using System.Linq;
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
        private string query="", status="Choose a Hub Object, local robot, text or image.";
        private volatile string generationStatus="";
        private string prompt="A small red dragon", objectName="Summoned Object", imagePath="", jobIdText="";
        private HubGeneration.Choice[] generators=Array.Empty<HubGeneration.Choice>();
        private HubGeneration.Choice selectedGenerator;
        private int mode; // 0: catalogue, 1: text, 2: image
        private bool appendTimestamp=true;
        private Vector2 mainScroll;
        private int offset,total;
        private bool rising;
        private double elapsed;
        private float minY,maxY;
        private const string CirclePath="GaussianSplatDotNet/summoning-circle-flat.glb";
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
            catch(Exception e) { status="Summoning operation failed: "+HubGeneration.DescribeFailure(e); }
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
        private void DiscoverGenerators() => Run(async ct=> {
            profile ??= GaussianHubClient.ResolveProfile();
            using(var hub=GaussianHubClient.FromProfile(profile)) {
                status=await hub.TestConnectionAsync(ct);
                var discovery=await hub.Jobs.DiscoverAsync(ct,s=>generationStatus=s);
                ct.ThrowIfCancellationRequested();
                generators=discovery.Choices.Where(g=>g.Kind=="object" && g.Supported).ToArray();
                selectedGenerator=null; generationStatus="";
                status=$"Found {generators.Length} Object generator(s). Select one.";
            }
        });
        private void Generate(bool image) {
            if(work!=null || rising || selectedGenerator==null) return;
            var choice=selectedGenerator; string name=objectName, text=prompt, photo=imagePath;
            bool timestamp=appendTimestamp;
            Run(async ct=> {
                // Validate local inputs before sending anything to Hub.
                string safeName=HubGeneration.MakeName(name,timestamp);
                if(!image && string.IsNullOrWhiteSpace(text)) throw new ArgumentException("Prompt required.");
                byte[] bytes=null; string media=null;
                if(image) {
                    var snapshot=await Task.Run(()=>GaussianCameraCapture.ReadPhoto(photo),ct);
                    bytes=snapshot.Bytes; media=snapshot.MediaType;
                }
                ct.ThrowIfCancellationRequested();
                await EnsureCircle(ct); ShowCircle();
                profile ??= GaussianHubClient.ResolveProfile();
                using(var hub=GaussianHubClient.FromProfile(profile)) {
                    status=await hub.TestConnectionAsync(ct);
                    var actual=await hub.Jobs.ResolveAsync(choice.Id,choice.Model,ct,s=>generationStatus=s);
                    if(!actual.Supported || !actual.Available || actual.Kind!="object" || actual.Format!=choice.Format ||
                       actual.Input!=choice.Input || actual.Mock!=choice.Mock || (image && actual.Model!="idol"))
                        throw new InvalidOperationException("Generator choice changed; list again.");
                    // Exactly one explicit POST. On ambiguous submission inspect Hub history.
                    jobIdText=""; generationStatus="";
                    status=actual.Mock?"Submitting mock job...":"Submitting generation...";
                    var id=image?await hub.Jobs.SubmitImage(actual,safeName,bytes,media,ct):await hub.Jobs.Submit(actual,safeName,text,ct);
                    jobIdText=id.ToString("D"); Debug.Log("GaussianSplat summoning job ID: "+jobIdText);
                    await WaitAndSummon(hub,id,actual.Format,ct);
                }
            });
        }
        private void ResumeJob() {
            if(!Guid.TryParse(jobIdText,out var id) || id==Guid.Empty) { status="Enter a valid job UUID."; return; }
            Run(async ct=> {
                await EnsureCircle(ct); ShowCircle();
                profile ??= GaussianHubClient.ResolveProfile();
                using(var hub=GaussianHubClient.FromProfile(profile)) {
                    status=await hub.TestConnectionAsync(ct);
                    await WaitAndSummon(hub,id,null,ct);
                }
            });
        }
        private async Task WaitAndSummon(GaussianHubClient hub,Guid id,string expectedFormat,CancellationToken ct) {
            status="Waiting for generated Object...";
            var file=await hub.Objects.WaitAsync(id,s=>generationStatus=s,ct,
                p=>generationStatus=$"Downloading {p.Received:N0}/{p.Total:N0} bytes",expectedFormat);
            ct.ThrowIfCancellationRequested(); generationStatus="";
            await LoadAndRise(async (player,token)=>await hub.LoadDownloadedAsync(player,file,quality,50000,token),ct);
        }
        private void Summon(Guid? id) => Run(async ct=> {
            // Keep the old target until a fully decoded replacement succeeds.
            status="Preparing the summoning circle...";
            await EnsureCircle(ct); ShowCircle();
            await LoadAndRise(async (player,token)=> {
                if(id.HasValue) {
                    profile ??= GaussianHubClient.ResolveProfile();
                    using(var hub=GaussianHubClient.FromProfile(profile)) await hub.LoadAsync(player,id.Value,token);
                } else await player.LoadAsync(RobotPath,token);
            },ct);
        });
        private async Task LoadAndRise(Func<GaussianSplatPlayer,CancellationToken,Task> load,CancellationToken ct) {
            ct.ThrowIfCancellationRequested();
            var p=NewHidden("Summoned Object"); p.quality=quality;
            try {
                status="Loading / verifying the Object...";
                await load(p,ct);
                ct.ThrowIfCancellationRequested();
                if(this==null || !isActiveAndEnabled) throw new OperationCanceledException(ct);
                p.Pause(); if(p.ClipCount>0) p.Seek(0);
                var bounds=p.LocalBounds; minY=bounds.min.y; maxY=bounds.max.y;
                // Validate before replacing the old model.
                _=GaussianSummoning.Evaluate(0,minY,maxY,riseSeconds,fadeSeconds);
                if(target!=null) Destroy(target.gameObject); target=p; p=null;
                BeginRise();
            } finally { if(p!=null) Destroy(p.gameObject); }
        }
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
            GUILayout.Label("Gaussian Summoning"); GUILayout.Label(status,new GUIStyle(GUI.skin.label){wordWrap=true});
            if(work!=null && !string.IsNullOrEmpty(generationStatus)) GUILayout.Label(generationStatus,new GUIStyle(GUI.skin.label){wordWrap=true});
            mainScroll=GUILayout.BeginScrollView(mainScroll);
            GUI.enabled=work==null && !rising;
            if(GUILayout.Button("Summon bundled robot (no Hub)")) Summon(null);
            if(target!=null && GUILayout.Button("Replay displayed Object")) Replay();
            int newMode=GUILayout.Toolbar(mode,new[]{"Catalogue","Text","Image"});
            if(newMode!=mode) { mode=newMode; selectedGenerator=null; }
            if(mode==0) {
                query=GUILayout.TextField(query,200);
                if(GUILayout.Button("Search Hub Objects")) Search(0);
                foreach(var item in items) if(GUILayout.Button($"{item.Name} | {item.Format} | {item.GaussianCount:N0}")) { Summon(item.Id); break; }
                if(offset>0 && GUILayout.Button("Previous")) Search(Math.Max(0,offset-RemoteClient.PageSize));
                if(offset+RemoteClient.PageSize<total && GUILayout.Button("Next")) Search(offset+RemoteClient.PageSize);
            } else {
                bool idle=work==null && !rising;
                if(GUILayout.Button("List / refresh generators")) DiscoverGenerators();
                foreach(var g in generators.Where(g=>mode==1 || g.Model=="idol" && g.Input=="image")) {
                    GUI.enabled=idle && g.Available;
                    if(GUILayout.Button((ReferenceEquals(g,selectedGenerator)?"> ":"")+g.Model+" | "+g.Id.ToString("D").Substring(0,8)+(g.Mock?" [MOCK]":"")+(g.Available?"":" [unavailable]"))) selectedGenerator=g;
                }
                GUI.enabled=idle;
                GUILayout.Label("Object name"); objectName=GUILayout.TextField(objectName,200);
                appendTimestamp=GUILayout.Toggle(appendTimestamp,"Append timestamp");
                if(mode==1) {
                    GUILayout.Label("Prompt"); prompt=GUILayout.TextArea(prompt,4000,GUILayout.MinHeight(65));
                } else {
#if UNITY_EDITOR
                    if(GUILayout.Button("Browse JPEG / PNG...")) {
                        string path=UnityEditor.EditorUtility.OpenFilePanelWithFilters("Select image","",new[]{"JPEG / PNG","jpg,jpeg,png"});
                        if(!string.IsNullOrEmpty(path)) imagePath=path;
                    }
#endif
                    GUILayout.Label("Local image path (sent only on Generate)"); imagePath=GUILayout.TextField(imagePath,2048);
                }
                GUI.enabled=idle && selectedGenerator!=null && !string.IsNullOrWhiteSpace(objectName) &&
                    (mode==1?!string.IsNullOrWhiteSpace(prompt):!string.IsNullOrWhiteSpace(imagePath));
                if(GUILayout.Button(mode==1?"Generate & summon from text":"Generate & summon from image")) Generate(mode==2);
            }
            GUI.enabled=work==null && !rising;
            GUILayout.Label("Job UUID (copy to resume; no new generation)");
            jobIdText=GUILayout.TextField(jobIdText,64);
            if(GUILayout.Button("Resume job & summon")) ResumeJob();
            GUILayout.EndScrollView();
            GUI.enabled=work!=null;
            if(GUILayout.Button("Cancel local wait (job may continue)")) work?.Cancel();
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
