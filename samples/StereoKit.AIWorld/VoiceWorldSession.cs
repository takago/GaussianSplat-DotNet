#if AIWORLD_VOICE
using GaussianAIWorld;
using Newtonsoft.Json;
using System.Text.Json;
using StereoKit;
using VoiceEngine.Core.Realtime;
using VoiceEngine.StereoKit;

// Host owns this object on the frame thread. Tool callbacks run on workers.
internal sealed class VoiceWorldSession
{
    readonly object gate=new();
    readonly WorldTools tools;
    readonly RealtimeEngine engine;
    readonly StereoKitRealtimeAudio audio;
    readonly VoiceGenerationPermit permit=new();
    readonly List<Task> pending=new();
    UserFrame frame;
    bool stopped;
    string lastDiagnostic="";
    Task? stopTask;
    public Task Connection {get;}
    public string Status=>engine.Status;
    public string UserText=>engine.UserText;
    public string AssistantText=>engine.AssistantText;
    public bool Idle=>engine.Connected&&!engine.Busy&&!engine.InputPending&&!engine.PlaybackActive;
    public bool Muted {get=>engine.MicMuted;set=>engine.MicMuted=value;}
    public bool GenerationAvailable=>permit.Available;
    public bool Disconnected=>engine.Completion.IsCompleted;
    public VoiceWorldSession(VoiceSettings settings,WorldTools tools,UserFrame initial)
    {
        settings.Validate();this.tools=tools;frame=initial;
        var cfg=new RealtimeSettings{Url=settings.Url,Model=settings.Model,ApiKey=settings.ApiKey,Voice=settings.Voice,TranscriptionLanguage=settings.Language,TranscriptionModel=settings.TranscriptionModel,GatewayExtensions=settings.GatewayExtensions,SkipTlsVerification=!settings.VerifyTls,HalfDuplex=true,ResponseTimeoutSeconds=600,AecRecordWav=false,AecLogEvents=true};
        cfg.Instructions=WorldDialogue.SystemPrompt+" Voice mode: a generation grant is consumed by the first attempt; ask the user to press Allow next generation before another. User-relative coordinates refer to the current head yaw at tool execution. Do not assume fixed world position from earlier turns. Never retry generation automatically.";
        engine=new RealtimeEngine(cfg);
        audio=new StereoKitRealtimeAudio(engine);
        try{
            foreach(var entry in tools.Schema){
                var f=entry["function"]!;string name=(string)f["name"]!;
                using var doc=JsonDocument.Parse(f["parameters"]!.ToString(Formatting.None));
                engine.Register(new RealtimeTool(name,(string?)f["description"]??name,doc.RootElement.Clone(),(args,ct)=>Dispatch(name,args,ct)));
            }
            audio.Start("default");
            Connection=engine.ConnectAsync();
        }catch{try{audio.Dispose();}finally{engine.Dispose();}throw;}
    }
    public void Tick(UserFrame current,Vec3 head){lock(gate){frame=current;pending.RemoveAll(x=>x.IsCompleted);}audio.Tick(head);
        var response=engine.ResponseSnapshot;
        string diagnostic=$"status={engine.Status} connected={engine.Connected} inputPending={engine.InputPending} busy={engine.Busy} playback={engine.PlaybackActive} epoch={response.Epoch} responseStarted={response.ResponseId.Length>0} completed={response.Completed} userChars={engine.UserText.Length} assistantChars={engine.AssistantText.Length} tools={response.Tools.Count}";
        if(diagnostic!=lastDiagnostic){lastDiagnostic=diagnostic;Console.WriteLine("[AIWorld voice] "+diagnostic);}
    }
    public void Arm(){if(Idle)permit.Arm();}
    public void Interrupt()=>engine.Interrupt();
    Task<object> Dispatch(string name,JsonElement args,CancellationToken ct)
    {
        lock(gate){
            if(stopped)return Task.FromResult<object>(new{ok=false,error="session stopped"});
            if(name=="generate_and_summon"&&!permit.TryConsume())return Task.FromResult<object>(new{ok=false,error="Generation grant consumed; ask user to allow next generation. Do not retry automatically."});
            var task=Execute(name,args,frame,ct);pending.Add(task);return task;
        }
    }
    async Task<object> Execute(string name,JsonElement args,UserFrame captured,CancellationToken ct)
    {
        var result=await tools.ExecuteAsync(name,args.GetRawText(),captured,id=>Console.WriteLine("Voice Job ID: "+id),ct).ConfigureAwait(false);
        // System.Text.Json serializes a cloned JsonElement correctly, unlike JObject.
        using var doc=JsonDocument.Parse(result.ToString(Formatting.None));return doc.RootElement.Clone();
    }
    public Task Stop()
    {
        Task[] work;lock(gate){if(stopTask!=null)return stopTask;stopped=true;work=pending.ToArray();}
        try{audio.Dispose();}catch(Exception e){Console.WriteLine("Voice audio stop: "+e.GetType().Name);}finally{engine.Dispose();}
        stopTask=Task.WhenAll(work.Append(engine.Completion));return stopTask;
    }
}
#endif
