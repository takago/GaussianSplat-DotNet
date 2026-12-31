using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GaussianSplat.Core.Remote;
using UnityEngine;
using UnityEngine.Serialization;

namespace GaussianSplat.Unity.Samples
{
    // One simple desktop GUI for TextTo3D and ImageTo3D. The underlying public
    // Jobs and Objects API is independent of this UI and can be used by other applications.
    public sealed class GaussianGenerationExample : MonoBehaviour
    {
        public Shader gaussianShader;
        [FormerlySerializedAs("cameraMode")] public bool imageMode;
        public bool appendTimestamp = true;
        public GaussianObjectQuality quality = GaussianObjectQuality.Balanced;
        [Range(1, 1048576)] public int maxGaussians = 50000;
        private string budgetText;
        private Guid displayedId;
        private volatile string status = "List generators before submitting a job.";
        private string nameText = "Generated Object", prompt = "A glowing blue magic circle rotating slowly", photoPath = "", jobText = "";
        private HubGeneration.Choice[] choices = Array.Empty<HubGeneration.Choice>();
        private HubGeneration.Choice selected;
        private HubGeneration.ServiceState[] services = Array.Empty<HubGeneration.ServiceState>();
        private byte[] imageBytes;
        private string imageMedia, imageLabel = "No image selected";
        private Texture2D imagePreview;
        private string submittedName = "";
        private GaussianSplatPlayer current;
        [NonSerialized] private ServerProfile sessionProfile; // generator choices and job UUIDs belong to this Hub
        private CancellationTokenSource request;
        private WebCamTexture camera;
        private bool cameraReady;
        private int cameraIndex;
        private Vector2 scroll;

        private async void Run(Func<GaussianHubClient,CancellationToken,Task> action)
        {
            if(request != null) return;
            var work = new CancellationTokenSource(); request = work;
            try {
                sessionProfile ??= GaussianHubClient.ResolveProfile();
                using(var hub = GaussianHubClient.FromProfile(sessionProfile)) await action(hub,work.Token);
            }
            catch(OperationCanceledException) { status="Wait cancelled. A submitted Hub job may still be running. Resume by job ID."; }
            catch(Exception e) { status="Operation failed: "+HubGeneration.DescribeFailure(e)+". Check GaussianSplat > Hub Settings."; }
            finally { request=null;work.Dispose(); }
        }
        private void Start() => ListGenerators();
        private void ListGenerators() => Run(async (hub,ct) => {
            status = await hub.TestConnectionAsync(ct);
            var discovery = await hub.Jobs.DiscoverAsync(ct,s=>status=s);ct.ThrowIfCancellationRequested();
            services = discovery.Services;
            var previous=selected;
            choices = discovery.Choices.Where(g=>g.Kind=="object" && (!imageMode || g.Model=="idol")).ToArray();
            selected = previous==null?null:choices.FirstOrDefault(g=>g.Id==previous.Id&&g.Model==previous.Model);
            if(selected==null && choices.Length==1)selected=choices[0];
            status = choices.Length == 0 ? $"No Object models returned. {services.Length} registered service(s); see status below." : $"{choices.Length} Object model(s), {choices.Count(g=>g.Available)} available. Select a generator.";
        });
        private void Submit()
        {
            if(request != null || selected == null || (imageMode && imageBytes==null)) return;
            var choice = selected;string name, text = prompt;
            try { name=HubGeneration.MakeName(nameText,appendTimestamp); }
            catch(ArgumentException e) {status=e.Message;return;}
            // Snapshot is already selected and previewed; no capture or network action on image selection.
            byte[] snapshot=imageBytes;string media=imageMedia;bool useImage=imageMode;
            Run(async (hub,ct) => {
                status = await hub.TestConnectionAsync(ct);
                var actual = await hub.Jobs.ResolveAsync(choice.Id,choice.Model,ct,s=>status=s);
                if(actual.Kind!="object"||actual.Mock!=choice.Mock||actual.Format!=choice.Format||actual.Input!=choice.Input)
                    throw new InvalidOperationException("Generator choice changed; list again.");
                // The old UUID remains in the Console; do not confuse it with a new unacknowledged POST.
                jobText=""; submittedName="";
                status="Submitting once: "+name;
                Guid id=useImage?await hub.Jobs.SubmitImage(actual,name,snapshot,media,ct):await hub.Jobs.Submit(actual,name,text,ct);
                jobText=id.ToString("D");submittedName=name;Debug.Log("GaussianSplat Hub job ID: "+jobText);
                await WaitAndDisplay(hub,id,ct,actual.Format);
            });
        }
        private void SetImage(byte[] bytes,string media,string label)
        {
            // Local trusted image. Keep the actual bytes, not a second encoding of the preview.
            var preview=new Texture2D(2,2,TextureFormat.RGBA32,false,false);
            try {
                if(!ImageConversion.LoadImage(preview,bytes,true)||preview.width>8192||preview.height>8192||(long)preview.width*preview.height>33_554_432)
                    throw new System.IO.InvalidDataException("Unsupported or oversized image.");
            }catch{Destroy(preview);throw;}
            ClearImage();imageBytes=bytes;imageMedia=media;imageLabel=label;imagePreview=preview;
            status=$"Image ready: {preview.width} x {preview.height}. Press Generate to send it to Hub.";
        }
        private void ClearImage()
        {
            if(imagePreview!=null)Destroy(imagePreview);
            imagePreview=null;imageBytes=null;imageMedia=null;imageLabel="No image selected";
        }
        private void Capture()
        {
            try {SetImage(GaussianCameraCapture.CaptureJpeg(camera),"image/jpeg","Camera snapshot");}
            catch(Exception e){status="Capture failed: "+e.GetType().Name;}
        }
        private async void OpenPhoto(string path)
        {
            if(request!=null||string.IsNullOrWhiteSpace(path))return;
            var work=new CancellationTokenSource();request=work;
            try {
                status="Reading local image...";
                var photo=await Task.Run(()=>GaussianCameraCapture.ReadPhoto(path),work.Token);
                work.Token.ThrowIfCancellationRequested();
                if(this!=null&&isActiveAndEnabled)SetImage(photo.Bytes,photo.MediaType,System.IO.Path.GetFileName(path));
            }catch(OperationCanceledException){status="Image selection cancelled.";}
            catch(Exception e){status="Open image failed: "+e.GetType().Name+". Select a valid JPEG/PNG (max 32 MiB).";}
            finally{request=null;work.Dispose();}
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
            status=file.Manifest.Trust+"; hashes checked; decoding model...";
            if(current==null) {
                var next=await hub.DisplayDownloadedAsync(file,gaussianShader,quality,maxGaussians,transform,ct);
                if(this==null || !isActiveAndEnabled || ct.IsCancellationRequested) { if(next!=null)Destroy(next.gameObject);return; }
                current=next;
            } else {
                // Preserve the old model and its playback until the new model has been verified and uploaded.
                await hub.LoadDownloadedAsync(current,file,quality,maxGaussians,ct);
            }
            displayedId=file.Manifest.Id;
            status=$"Ready: {current.Count:N0}/{current.SourceCount:N0} Gaussians. Job {id:D}";
        }
        // Reload the displayed Object, not the job UUID. Never submit another generation request.
        private void ReloadDisplayed() => Run(async (hub,ct)=>{
            if(current==null || displayedId==Guid.Empty)return;
            status="Verifying and reloading displayed Object...";
            await hub.LoadAsync(current,displayedId,quality,maxGaussians,ct);
            status=$"Ready: {current.Count:N0}/{current.SourceCount:N0} Gaussians (reloaded).";
        });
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
        private void Preview(Texture texture)
        {
            float width=320f,height=Mathf.Min(220f,width*texture.height/Mathf.Max(1,texture.width));
            var rect=GUILayoutUtility.GetRect(width,height,GUILayout.ExpandWidth(false));
            GUI.DrawTexture(rect,texture,ScaleMode.ScaleToFit);
        }
        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(12,12,400,Mathf.Max(150,Screen.height-24)),GUI.skin.box);
            GUILayout.Label(imageMode?"Image to 3D (Hub)":"Text to 3D (Hub)");
            GUILayout.Label(sessionProfile == null ? "Hub: saved settings / environment" : "Hub: " + sessionProfile.Name);
            GUILayout.Label(status,new GUIStyle(GUI.skin.label){wordWrap=true});
            scroll=GUILayout.BeginScrollView(scroll);
            GUI.enabled=request==null;
            bool validBudget = GaussianLoadBudgetControls.Draw(ref quality, ref maxGaussians, ref budgetText, current);
            GUI.enabled=request==null && validBudget && current!=null && displayedId!=Guid.Empty;
            if(GUILayout.Button("Reload displayed Object"))ReloadDisplayed();
            GUI.enabled=request==null;
            if(GUILayout.Button("List / refresh generators"))ListGenerators();
            foreach(var g in choices) if(GUILayout.Button((ReferenceEquals(selected,g)?"> ":"")+g.Model+(g.Mock?" [MOCK]":"")+" | "+g.Connection+(g.Available?" / available":" / unavailable")+" | "+g.Id.ToString("D").Substring(0,8)))selected=g;
            foreach(var service in services.Where(s=>!s.Available||s.Connection!="online"))
                GUILayout.Label("Service "+service.Name+" ("+service.Id.ToString("D").Substring(0,8)+"): "+service.Connection+" / "+(service.Available?"available":"unavailable"));
            if(imageMode) {
                GUILayout.Label("Image source: local JPEG/PNG or camera");
#if UNITY_EDITOR
                if(GUILayout.Button("Browse image...")) {
                    string path=UnityEditor.EditorUtility.OpenFilePanelWithFilters("Select image","",new[]{"JPEG / PNG","jpg,jpeg,png"});
                    if(!string.IsNullOrEmpty(path)){photoPath=path;OpenPhoto(path);}
                }
#endif
                GUILayout.Label("Image path (also works in standalone builds)");photoPath=GUILayout.TextField(photoPath,2048);
                if(GUILayout.Button("Open image"))OpenPhoto(photoPath);
                GUI.enabled=request==null;
                GUILayout.BeginHorizontal();
                if(GUILayout.Button("Start camera"))StartCamera();
                if(GUILayout.Button("Next")){cameraIndex++;StartCamera();}
                if(GUILayout.Button("Stop"))StopCamera();
                GUILayout.EndHorizontal();
                if(camera!=null && cameraReady)Preview(camera);
                GUI.enabled=request==null && cameraReady;
                if(GUILayout.Button("Capture photo (local only)"))Capture();
                GUI.enabled=request==null;
                GUILayout.Label("Selected image: "+imageLabel);
                if(imagePreview!=null)Preview(imagePreview);
                if(GUILayout.Button("Clear selected image"))ClearImage();
            } else {
                GUILayout.Label("Prompt");prompt=GUILayout.TextArea(prompt,4000,GUILayout.MinHeight(65));
            }
            GUI.enabled=request==null;
            GUILayout.Label("Object name");nameText=GUILayout.TextField(nameText,200);
            appendTimestamp=GUILayout.Toggle(appendTimestamp,"Append timestamp (yyyyMMdd_HHmmss_fff)");
            GUI.enabled=request==null && validBudget && selected!=null && !string.IsNullOrWhiteSpace(nameText) && (imageMode?imageBytes!=null:!string.IsNullOrWhiteSpace(prompt));
            if(GUILayout.Button(imageMode?"Generate 3D Object":"Generate on Hub (new job)"))Submit();
            GUI.enabled=request==null;
            if(submittedName.Length>0)GUILayout.Label("Last accepted name: "+submittedName);
            GUILayout.Label("Job UUID (copy for resume)");jobText=GUILayout.TextField(jobText,64);
            GUI.enabled=request==null && validBudget;
            if(GUILayout.Button("Resume existing job"))Resume();
            GUI.enabled=request==null;
            if(GUILayout.Button("Remove displayed Object")&&current!=null){Destroy(current.gameObject);current=null;displayedId=Guid.Empty;}
            GUI.enabled=request!=null;
            if(GUILayout.Button("Cancel local wait (not server job)"))request?.Cancel();
            GUI.enabled=true;GUILayout.EndScrollView();GUILayout.EndArea();
        }
        private void OnDisable(){request?.Cancel();StopCamera();ClearImage();}
    }
}
