using System;
using System.Threading;
using System.Threading.Tasks;
using GSdnt.ContentRuntime;
using UnityEngine;
using VoiceEngine.Core.Realtime;
using VoiceEngine.Unity;

namespace GSdnt
{
    /// <summary>Optional desktop voice demo. Omit this component and use VoiceTools for your own voice/VRM session.</summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("GSdnt/VoiceDialogue")]
    public sealed class VoiceDialogue : MonoBehaviour
    {
        public ContentManager controller;
        public AudioSource output;
        public Font dialogueFont;
        public bool showControls=true;
        [TextArea] public string additionalInstructions="";
        RealtimeEngine engine;
        UnityRealtimeAudio audio;
        CancellationTokenSource life;
        Task starting;
        VoiceGenerationPermit permit;
        VoiceSettings draft;
        string status="Voice not started";
        Vector2 scroll;
        bool showSettings;
        Font ownedFont;
        GUIStyle transcriptStyle;
        public Func<bool> StartGate {get;set;}
        public bool IsRunning=>engine!=null;
        public bool IsIdle=>engine!=null&&engine.Connected&&!engine.Busy&&!engine.InputPending&&!engine.PlaybackActive;
        public bool GenerationAvailable=>permit!=null&&permit.Available;
        public string UserText=>engine?.UserText??"";
        public string AssistantText=>engine?.AssistantText??"";
        public string Status=>status;
        void Awake(){if(controller==null)controller=GetComponent<ContentManager>();}
        public Task StartVoiceAsync(VoiceSettings settings)
        {
            if(!isActiveAndEnabled||controller==null||!controller.IsReady)throw new InvalidOperationException("Content manager not ready.");
            if(engine!=null||(starting!=null&&!starting.IsCompleted)||controller.IsDialogueBusy)throw new InvalidOperationException("Stop other dialogue first.");
            if(StartGate!=null&&!StartGate())throw new InvalidOperationException("Display placement not ready.");
            settings.Validate();
            if(output==null){output=gameObject.AddComponent<AudioSource>();output.playOnAwake=false;}
            if(output.isPlaying||output.clip!=null)throw new InvalidOperationException("Use a dedicated AudioSource.");
            starting=StartCore(settings);return starting;
        }
        async Task StartCore(VoiceSettings settings)
        {
            var token=new CancellationTokenSource();life=token;
            try{
                permit=new VoiceGenerationPermit();
                var cfg=new RealtimeSettings{Url=settings.Url,Model=settings.Model,ApiKey=settings.ApiKey,Voice=settings.Voice,
                    TranscriptionLanguage=settings.Language,TranscriptionModel=settings.NormalizedTranscriptionModel(),
                    SkipTlsVerification=!settings.VerifyTls,HalfDuplex=true,ResponseTimeoutSeconds=600,AecRecordWav=false,AecLogEvents=false};
                cfg.Instructions=ContentDialogue.SystemPrompt+" Voice mode: one generation grant per explicit operator action; never retry automatically. "+additionalInstructions;
                var session=new RealtimeEngine(cfg);engine=session;
                VoiceTools.Register(session,controller,permit);
                var adapter=new UnityRealtimeAudio(session,output);audio=adapter;
                status="Starting microphone";
                await adapter.StartAsync(token.Token);token.Token.ThrowIfCancellationRequested();
                status="Connecting";
                await session.ConnectAsync();token.Token.ThrowIfCancellationRequested();
                status="Connected";
            }catch(OperationCanceledException){if(life==token)StopVoice();}
            catch(Exception e){if(life==token){StopVoice();status="Voice start: "+e.GetType().Name;}throw;}
            finally{if(life==token)life=null;token.Dispose();}
        }
        public void StopVoice(){
            var token=life;life=null;token?.Cancel();
            var adapter=audio;audio=null;var session=engine;engine=null;permit=null;
            try{adapter?.Dispose();}catch(Exception e){Debug.LogWarning("Voice audio stop: "+e.GetType().Name);}
            finally{if(session!=null){session.Dispose();_=session.Completion.ContinueWith(t=>{_=t.Exception;},TaskScheduler.Default);}}
            status="Stopped; inspect Hub job history before retrying";
        }
        public void AllowNextGeneration(){if(IsIdle)permit.Arm();}
        public void Interrupt(){engine?.Interrupt();}
        public void SetMuted(bool muted){if(engine!=null)engine.MicMuted=muted;}
        void Update(){
            if(starting!=null&&starting.IsCompleted){_=starting.Exception;starting=null;}
            if(engine==null)return;
            if(controller==null||!controller.IsReady||(starting==null&&engine.Completion.IsCompleted)){StopVoice();return;}
            try{audio?.Tick();}catch(Exception e){StopVoice();status="Voice audio: "+e.GetType().Name;}
        }
        void OnDisable(){StopVoice();}
        void OnDestroy(){StopVoice();if(ownedFont!=null)Destroy(ownedFont);}
        void OnGUI(){
            if(!showControls||controller==null||!controller.IsReady)return;
            if(draft==null)draft=controller.GetVoiceSettings();
            float width=Mathf.Min(380,Mathf.Max(100,Screen.width-24));
            GUILayout.BeginArea(new Rect(Screen.width-width-12,12,width,Mathf.Max(80,Screen.height-24)),GUI.skin.box);
            try{
                GUILayout.Label("Voice dialogue");GUILayout.Label(status);
                if(GUILayout.Button(showSettings?"Hide voice settings":"Voice settings"))showSettings=!showSettings;
                scroll=GUILayout.BeginScrollView(scroll);
                try{
                    if(showSettings){
                        bool before=GUI.enabled;GUI.enabled=before&&!IsRunning&&starting==null;
                        GUILayout.Label("Realtime WSS URL");var url=GUILayout.TextField(draft.Url);if(url!=draft.Url){draft.Url=url;draft.ApiKey="";}
                        GUILayout.Label("Model");draft.Model=GUILayout.TextField(draft.Model);
                        GUILayout.Label("API key");draft.ApiKey=GUILayout.PasswordField(draft.ApiKey,'*');
                        GUILayout.Label("Voice");draft.Voice=GUILayout.TextField(draft.Voice);
                        GUILayout.Label("Transcription language");draft.Language=GUILayout.TextField(draft.Language);
                        GUILayout.Label("Transcription model (blank: default)");draft.TranscriptionModel=GUILayout.TextField(draft.TranscriptionModel);
                        draft.VerifyTls=GUILayout.Toggle(draft.VerifyTls,"Verify TLS (recommended)");
                        if(GUILayout.Button("Save voice settings + key locally"))try{controller.SaveVoiceSettings(draft);status="Saved";}catch(Exception e){status=e.GetType().Name;}
                        GUI.enabled=before;
                    }
                    if(!IsRunning&&starting==null&&GUILayout.Button("Start voice (microphone ON)"))try{_=StartVoiceAsync(draft);}catch(Exception e){status=e.GetType().Name;}
                    if(IsRunning){
                        if(GUILayout.Button("Stop voice")){StopVoice();return;}
                        if(GUILayout.Button(engine.MicMuted?"Unmute microphone":"Mute microphone"))SetMuted(!engine.MicMuted);
                        if(GUILayout.Button("Interrupt"))Interrupt();
                        GUILayout.Label(GenerationAvailable?"Generation grant: available":"Generation grant: used");
                        if(!GenerationAvailable&&IsIdle&&GUILayout.Button("Allow next generation"))AllowNextGeneration();
                        if(transcriptStyle==null){
                            transcriptStyle=new GUIStyle(GUI.skin.label){wordWrap=true,richText=false};
                            var font=dialogueFont;
                            if(font==null)try{
                                var names=Font.GetOSInstalledFontNames();
                                foreach(var candidate in new[]{"Noto Sans CJK JP","Noto Sans JP","Yu Gothic","Meiryo","IPA Gothic"}){
                                    if(Array.IndexOf(names,candidate)>=0){font=ownedFont=Font.CreateDynamicFontFromOSFont(candidate,16);break;}
                                }
                            }catch(Exception){}
                            if(font!=null)transcriptStyle.font=font;
                        }
                        GUILayout.Label("You: "+UserText,transcriptStyle);GUILayout.Label("AI: "+AssistantText,transcriptStyle);
                    }
                }finally{GUILayout.EndScrollView();}
            }finally{GUILayout.EndArea();}
        }
    }
}
