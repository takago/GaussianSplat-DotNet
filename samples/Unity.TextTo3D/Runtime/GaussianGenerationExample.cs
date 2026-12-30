using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GaussianSplat.Core.Remote;
using UnityEngine;

namespace GaussianSplat.Unity.Samples
{
    // One simple desktop GUI for TextTo3D and CameraTo3D. The underlying public
    // Jobs and Objects API is independent of this UI and can be used by other applications.
    public sealed class GaussianGenerationExample : MonoBehaviour
    {
        public Shader gaussianShader;
        public bool cameraMode;
        public GaussianObjectQuality quality = GaussianObjectQuality.Balanced;
        private volatile string status = "List generators before submitting a job.";
        private string nameText = "Generated Object", prompt = "A glowing blue magic circle rotating slowly", photoPath = "", jobText = "";
        private HubGeneration.Choice[] choices = Array.Empty<HubGeneration.Choice>();
        private HubGeneration.Choice selected;
        private GaussianSplatPlayer current;
        private CancellationTokenSource request;
        private WebCamTexture camera;
        private bool cameraReady;
        private int cameraIndex;
        private Vector2 scroll;

        private async void Run(Func<GaussianHubClient,CancellationToken,Task> action)
        {
            if(request != null) return;
            var work = new CancellationTokenSource(); request = work;
            try { using(var hub = GaussianHubClient.FromEnvironment()) await action(hub,work.Token); }
            catch(OperationCanceledException) { status="Wait cancelled. A submitted Hub job may still be running. Resume by job ID."; }
            catch(Exception e) { status="Operation failed: "+e.GetType().Name+". Inspect Hub history before retrying a submission."; }
            finally { request=null;work.Dispose(); }
        }
        private void ListGenerators() => Run(async (hub,ct) => {
            status = await hub.TestConnectionAsync(ct);
            var all = await hub.Jobs.Choices(ct);ct.ThrowIfCancellationRequested();
            choices = all.Where(g=>g.Kind=="object" && g.Available && (!cameraMode || g.Model=="idol")).ToArray();
            selected = null;
            status = choices.Length == 0 ? "No available Object generators. Refresh services on Hub." : "Select a generator (mock choices are labeled).";
        });
        private void Submit(bool capture, bool file)
        {
            if(request != null || selected == null) return;
            var choice = selected;string name = nameText, text = prompt, path = photoPath;
            // Capture on Unity's main thread only. No camera images are transmitted until this explicit action.
            byte[] snapshot = null;
            if(capture) {
                try { snapshot = GaussianCameraCapture.CaptureJpeg(camera); }
                catch(Exception e) { status="Capture failed: "+e.Message;return; }
            }
            Run(async (hub,ct) => {
                if(!string.IsNullOrEmpty(jobText)) status="Previous job ID remains until new submission is confirmed.";
                status = await hub.TestConnectionAsync(ct);
                // Refresh and confirm the selected service/model to avoid stale choices.
                var actual = (await hub.Jobs.Choices(ct)).SingleOrDefault(g=>g.Id==choice.Id && g.Model==choice.Model && g.Kind=="object" && g.Available && g.Mock==choice.Mock && g.Format==choice.Format && g.Input==choice.Input)
                    ?? throw new InvalidOperationException("Generator choice changed; list again.");
                Guid id;
                status="Submitting once...";
                if(capture) id=await hub.Jobs.SubmitImage(actual,name,snapshot,"image/jpeg",ct);
                else if(file) {
                    var photo=await Task.Run(()=>GaussianCameraCapture.ReadPhoto(path),ct);
                    id=await hub.Jobs.SubmitImage(actual,name,photo.Bytes,photo.MediaType,ct);
                } else id=await hub.Jobs.Submit(actual,name,text,ct);
                jobText=id.ToString("D");Debug.Log("GaussianSplat Hub job ID: "+jobText);
                await WaitAndDisplay(hub,id,ct,actual.Format);
            });
        }
        private void Resume()
        {
            if(!Guid.TryParse(jobText,out var id)||id==Guid.Empty) { status="Enter a valid Hub job UUID.";return; }
            Run(async (hub,ct)=>{status=await hub.TestConnectionAsync(ct);await WaitAndDisplay(hub,id,ct,null);});
        }
        private async Task WaitAndDisplay(GaussianHubClient hub,Guid id,CancellationToken ct,string expectedFormat)
        {
            // Callbacks can execute on a worker. Only write a managed string, never use Unity API there.
            var file=await hub.Objects.WaitAsync(id,s=>status=s,ct,p=>status=$"Verifying / downloading: {p.Received:N0}/{p.Total:N0} bytes",expectedFormat);
            ct.ThrowIfCancellationRequested();
            status="Verified; decoding model...";
            if(current==null) {
                var next=await GaussianHubClient.DisplayAsync(file,gaussianShader,transform,ct,quality);
                if(this==null || !isActiveAndEnabled || ct.IsCancellationRequested) { if(next!=null)Destroy(next.gameObject);return; }
                current=next;
            } else {
                // Preserve the old model and its playback until the new model has been verified and uploaded.
                current.quality=quality;
                await current.LoadAsync(file.Path,ct,file.Manifest.GaussianCount);
            }
            status=$"Ready: {current.Count:N0}/{current.SourceCount:N0} Gaussians. Job {id:D}";
        }
        private void StartCamera()
        {
            StopCamera();
            try {
                var devices=WebCamTexture.devices;
                if(devices.Length==0) { status="No Unity camera device. Use a JPEG/PNG captured outside Unity.";return; }
                cameraIndex=(cameraIndex%devices.Length+devices.Length)%devices.Length;
                camera=new WebCamTexture(devices[cameraIndex].name,1280,720,15);camera.Play();
                status="Camera: "+devices[cameraIndex].name+". Wait for a frame.";
            } catch(Exception e) { StopCamera();status="Camera unavailable: "+e.GetType().Name+". Use a JPEG/PNG file."; }
        }
        private void StopCamera()
        {
            if(camera!=null){camera.Stop();Destroy(camera);camera=null;}cameraReady=false;
        }
        private void Update()
        {
            if(camera!=null && camera.isPlaying && camera.didUpdateThisFrame && camera.width>=32 && camera.height>=32)cameraReady=true;
        }
        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(12,12,380,Mathf.Max(150,Screen.height-24)),GUI.skin.box);
            scroll=GUILayout.BeginScrollView(scroll);
            GUILayout.Label(cameraMode?"Camera to 3D (Idol)":"Text to 3D (Hub)");GUILayout.Label(status);
            GUI.enabled=request==null;
            if(GUILayout.Button("List generators"))ListGenerators();
            foreach(var g in choices) if(GUILayout.Button((ReferenceEquals(selected,g)?"> ":"")+g.Model+(g.Mock?" [MOCK]":"")+" | "+g.Id.ToString("D").Substring(0,8)))selected=g;
            GUILayout.Label("Object name");nameText=GUILayout.TextField(nameText,200);
            if(cameraMode) {
                GUILayout.Label("USB camera (desktop) or a local JPEG/PNG");
                if(GUILayout.Button("Start / restart camera"))StartCamera();
                if(GUILayout.Button("Next camera")){cameraIndex++;StartCamera();}
                if(GUILayout.Button("Stop camera"))StopCamera();
                if(camera!=null && cameraReady)GUILayout.Label(camera,GUILayout.Width(320),GUILayout.Height(180));
                GUILayout.Label("Photo path (optional fallback)");photoPath=GUILayout.TextField(photoPath,2048);
                GUI.enabled=request==null && selected!=null && selected.Model=="idol" && cameraReady;
                if(GUILayout.Button("Capture and submit to Hub"))Submit(true,false);
                GUI.enabled=request==null && selected!=null && selected.Model=="idol" && !string.IsNullOrWhiteSpace(photoPath);
                if(GUILayout.Button("Send photo and generate"))Submit(false,true);
            } else {
                GUILayout.Label("Prompt");prompt=GUILayout.TextArea(prompt,4000,GUILayout.MinHeight(65));
                GUI.enabled=request==null && selected!=null && !string.IsNullOrWhiteSpace(prompt);
                if(GUILayout.Button("Generate on Hub (new job)"))Submit(false,false);
            }
            GUI.enabled=request==null;
            GUILayout.Label("Job UUID (copy for resume)");jobText=GUILayout.TextField(jobText,64);
            if(GUILayout.Button("Resume existing job"))Resume();
            if(GUILayout.Button("Remove displayed Object")&&current!=null){Destroy(current.gameObject);current=null;}
            GUI.enabled=request!=null;
            if(GUILayout.Button("Cancel local wait (not server job)"))request?.Cancel();
            GUI.enabled=true;GUILayout.EndScrollView();GUILayout.EndArea();
        }
        private void OnDisable(){request?.Cancel();StopCamera();}
    }
}
