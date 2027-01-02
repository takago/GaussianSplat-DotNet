using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GSdnt.ContentRuntime;
using UnityEngine;

namespace GSdnt
{
    /// <summary>Optional desktop sample UI. The controller has no dependency on this component.</summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("GSdnt/ContentPanel")]
    public sealed class ContentPanel : MonoBehaviour
    {
        public ContentManager controller;
        public Font dialogueFont;
        public enum Tab { Chat, Objects, Library, Settings }
        [Range(300,600)] public int panelWidth=430;
        public Tab initialTab=Tab.Chat;
        private static readonly int[] Budgets={50000,100000,200000,300000,500000};
        private Font ownedFont;
        private GUIStyle label,input,button;
        private Vector2 scroll,historyScroll;
        private int tab;
        private bool collapsed,initialTabSet;
        private string chat="",query="",prompt="A small red dragon",nameText="Dragon",status="",llmProbe="",hubProbe="";
        private ContentInfo[] results=Array.Empty<ContentInfo>();
        private Guid selected;
        private readonly List<Task> pending=new List<Task>();
        private bool llmTesting,hubTesting;
        private void Awake(){if(controller==null)controller=GetComponent<ContentManager>();}
        private void Run(Func<Task> action){try{pending.Add(action());}catch(Exception e){status=ContentManager.SafeError(e);}}
        private void Change(Action action){try{action();}catch(Exception e){status=ContentManager.SafeError(e);}}
        private void Update(){foreach(var task in pending.ToArray())if(task.IsCompleted){if(task.IsFaulted)status=ContentManager.SafeError(task.Exception.GetBaseException());else if(task.IsCanceled)status="Cancelled";else status="Completed";pending.Remove(task);}}
        private void EnsureStyles(){
            if(label!=null)return;
            Font font=dialogueFont;
            if(font==null)try{
                var installed=Font.GetOSInstalledFontNames();
                var names=new[]{"Noto Sans CJK JP","Noto Sans JP","IPA Gothic","IPAGothic","Yu Gothic","Hiragino Sans"};
                var match=names.FirstOrDefault(n=>installed.Any(f=>string.Equals(f,n,StringComparison.OrdinalIgnoreCase)));
                if(match!=null)font=ownedFont=Font.CreateDynamicFontFromOSFont(match,16);
            }catch(Exception){ }
            label=new GUIStyle(GUI.skin.label){wordWrap=true,richText=false};
            input=new GUIStyle(GUI.skin.textField){richText=false};
            button=new GUIStyle(GUI.skin.button){wordWrap=true,richText=false};
            if(font!=null){label.font=font;input.font=font;button.font=font;}
        }
        private void Label(string text)=>GUILayout.Label(text??"",label);
        private void OnGUI(){
            EnsureStyles();
            float width=Mathf.Min(panelWidth,Mathf.Max(100,Screen.width-24));
            GUILayout.BeginArea(new Rect(12,12,width,collapsed?42:Mathf.Max(80,Screen.height-24)),GUI.skin.box);
            try{
                GUILayout.BeginHorizontal();GUILayout.Label("GSdnt Content  /  v0.3.5");
                if(GUILayout.Button(collapsed?"Show":"Hide",GUILayout.Width(58)))collapsed=!collapsed;
                GUILayout.EndHorizontal();if(collapsed)return;
                if(controller==null){Label("Assign a ContentManager.");return;}
                Label(controller.ModeStatus);Label(controller.Status);
                if(!string.IsNullOrEmpty(status))Label(status);
                if(!string.IsNullOrEmpty(controller.CircleStatus))Label(controller.CircleStatus);
                if(!controller.IsReady){Label("Session unavailable. Restart Play after checking configuration.");return;}
                if(!initialTabSet){initialTabSet=true;tab=Mathf.Clamp((int)initialTab,0,3);if(!controller.UsesExplicitConfiguration&&!controller.IsHubMode&&controller.NextMode=="Hub")tab=3;}
                tab=GUILayout.Toolbar(tab,new[]{"Chat","Objects","Library","Settings"});
                scroll=GUILayout.BeginScrollView(scroll);
                try{switch(tab){case 0:DrawChat();break;case 1:DrawObjects();break;case 2:DrawLibrary();break;case 3:DrawSettings();break;}}
                finally{GUILayout.EndScrollView();}
            }finally{GUILayout.EndArea();}
        }
        private void DrawChat(){
            Label(controller.HasDialogue?"AI dialogue":"LLM not configured. Open Settings.");
            historyScroll=GUILayout.BeginScrollView(historyScroll,GUILayout.Height(220));
            foreach(var line in controller.Transcript)Label(line);
            GUILayout.EndScrollView();
            chat=GUILayout.TextField(chat,4000,input);
            bool enabled=GUI.enabled;GUI.enabled=enabled&&controller.HasDialogue;
            if(controller.IsDialogueBusy){if(GUILayout.Button("Cancel dialogue"))Change(controller.CancelDialogue);}
            else if(GUILayout.Button("Send")&&!string.IsNullOrWhiteSpace(chat)){
                string message=chat;Run(async()=>{await controller.SendMessageAsync(message);historyScroll.y=float.MaxValue;});chat="";
            }
            GUI.enabled=enabled;Label(controller.DialogueStatus);
            Label(controller.HubProgress);
        }
        private void DrawObjects(){
            var items=controller.ListInstances();Label("Instances: "+items.Length);
            controller.summoningEffect=GUILayout.Toggle(controller.summoningEffect,"Summoning effect (optional)");
            Label($"New object budget: {controller.GaussianBudget:N0}");
            GUILayout.BeginHorizontal();foreach(var budget in Budgets)if(GUILayout.Button((budget/1000)+"k"))Change(()=>controller.SetGaussianBudget(budget));GUILayout.EndHorizontal();
            foreach(var item in items){
                string counts=controller.TryGetGaussianCounts(item.InstanceId,out int rendered,out int source)?$" ({rendered:N0}/{source:N0})":"";
                if(GUILayout.Button((item.InstanceId==selected?"> ":"")+item.Name+" "+item.InstanceId.ToString("N").Substring(0,8)+" "+item.State+counts,button))selected=item.InstanceId;
            }
            var current=items.FirstOrDefault(x=>x.InstanceId==selected);if(current==null)return;
            var id=current.InstanceId;var v=current.Position;var pos=new Vector3(v.X,v.Y,v.Z);
            Label($"Position: {v.X:F2}, {v.Y:F2}, {v.Z:F2}  |  Scale: {current.Scale:F2}");
            bool enabled=GUI.enabled;GUI.enabled=enabled&&controller.CanApplyQuality(id);
            if(GUILayout.Button("Apply budget to selected Object"))Run(()=>controller.ApplyQualityAsync(id));GUI.enabled=enabled;
            Label(controller.QualityStatus);
            GUILayout.BeginHorizontal();if(GUILayout.Button("Left"))Change(()=>controller.MoveInstance(id,pos+controller.UserRelativeOffset(new Vector3(-.2f,0,0))));if(GUILayout.Button("Right"))Change(()=>controller.MoveInstance(id,pos+controller.UserRelativeOffset(new Vector3(.2f,0,0))));GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();if(GUILayout.Button("Up"))Change(()=>controller.MoveInstance(id,pos+Vector3.up*.2f));if(GUILayout.Button("Down"))Change(()=>controller.MoveInstance(id,pos-Vector3.up*.2f));GUILayout.EndHorizontal();
            if(GUILayout.Button("Rotate"))Change(()=>controller.RotateInstance(id,new Vector3(0,(current.RotationDegrees.Y+30)%360,0)));
            GUILayout.BeginHorizontal();if(GUILayout.Button("Smaller"))Change(()=>controller.ScaleInstance(id,Math.Max(.01f,current.Scale*.8f)));if(GUILayout.Button("Larger"))Change(()=>controller.ScaleInstance(id,Math.Min(100,current.Scale*1.25f)));GUILayout.EndHorizontal();
            if(GUILayout.Button("Remove selected"))Run(()=>controller.RemoveInstanceAsync(id));
        }
        private void DrawLibrary(){
            Label(controller.IsHubMode?"Hub library":"Local robot fixture");
            if(!controller.IsHubMode){if(GUILayout.Button("Place local robot"))Run(()=>controller.PlaceAsync(LocalContentSource.RobotId,"Robot",controller.DefaultSpawnPosition(),relativeToUser:false));return;}
            query=GUILayout.TextField(query,200,input);
            if(GUILayout.Button("Search Content"))Run(async()=>{results=await controller.SearchContentAsync(query);});
            foreach(var item in results.Take(30))if(GUILayout.Button(item.Name,button))Run(()=>controller.PlaceAsync(item.Id,item.Name,controller.DefaultSpawnPosition(),relativeToUser:false));
            Label(controller.CanGenerate?"Generate new content":"Generation disabled: configure Hub API key");
            if(controller.CanGenerate){nameText=GUILayout.TextField(nameText,160,input);prompt=GUILayout.TextField(prompt,4000,input);
                if(GUILayout.Button("Generate and place"))Run(()=>controller.GenerateAndPlaceAsync(nameText,prompt,controller.DefaultSpawnPosition(),relativeToUser:false));}
            Label(controller.HubProgress);
        }
        private void DrawSettings(){
            if(controller.UsesExplicitConfiguration){Label("The embedding application owns configuration.");return;}
            Label("Next Play mode: "+controller.NextMode);
            GUILayout.BeginHorizontal();if(GUILayout.Button("Hub"))Change(()=>controller.SelectNextMode(true));if(GUILayout.Button("Local only"))Change(()=>controller.SelectNextMode(false));GUILayout.EndHorizontal();
            Label("Restart Play to apply Hub or mode changes.");
            var llm=controller.LlmDraft;
            Label("LLM settings");Label("Base URL");var url=GUILayout.TextField(llm.Url);if(url!=llm.Url){llm.Url=url;llm.Key="";}
            Label("Model");llm.Model=GUILayout.TextField(llm.Model);Label("API key");llm.Key=GUILayout.PasswordField(llm.Key,'*');Label("Reasoning effort");llm.Effort=GUILayout.TextField(llm.Effort);llm.VerifyTls=GUILayout.Toggle(llm.VerifyTls,"Verify LLM TLS (recommended)");
            bool enabled=GUI.enabled;GUI.enabled=enabled&&!controller.IsDialogueBusy;
            if(GUILayout.Button("Apply LLM (new conversation)"))Change(()=>controller.ApplyDialogueSettings(llm));
            GUI.enabled=GUI.enabled&&!llmTesting;
            if(GUILayout.Button("Test draft LLM"))Run(async()=>{llmTesting=true;try{llmProbe=await controller.TestDialogueAsync(llm);}finally{llmTesting=false;}});GUI.enabled=enabled;
            Label(controller.ConnectionStatus);Label(llmProbe);
            var hub=controller.HubDraft;
            Label("Hub settings");Label("URL (without /v1)");var hubUrl=GUILayout.TextField(hub.Url);if(hubUrl!=hub.Url){hub.Url=hubUrl;hub.ApiKey="";hub.Service="";}
            Label("API key");hub.ApiKey=GUILayout.PasswordField(hub.ApiKey,'*');hub.VerifyTls=GUILayout.Toggle(hub.VerifyTls,"Verify Hub TLS (recommended)");hub.AllowLoopbackHttp=GUILayout.Toggle(hub.AllowLoopbackHttp,"Allow loopback HTTP");
            Label("Generator (auto recommended)");hub.Generator=GUILayout.TextField(hub.Generator);Label("Service UUID (optional)");hub.Service=GUILayout.TextField(hub.Service);
            GUI.enabled=enabled&&!hubTesting;
            if(GUILayout.Button("Test draft Hub"))Run(async()=>{hubTesting=true;try{hubProbe=await controller.TestHubSettingsAsync(hub);}finally{hubTesting=false;}});
            if(controller.IsHubMode&&GUILayout.Button("Test active Hub"))Run(async()=>{hubTesting=true;try{hubProbe=await controller.TestHubAsync();}finally{hubTesting=false;}});GUI.enabled=enabled;
            if(GUILayout.Button("Save settings + keys locally"))Change(()=>{controller.SaveSampleSettings();status="Settings saved";});
            if(GUILayout.Button("Save and use Hub next Play"))Change(()=>{controller.SaveSampleSettings();controller.SelectNextMode(true);status="Saved; restart Play";});
            Label(controller.HubConnectionStatus);Label(hubProbe);
        }
        private void OnDestroy(){foreach(var task in pending)_=task.ContinueWith(t=>{_ = t.Exception;},TaskScheduler.Default);if(ownedFont!=null)Destroy(ownedFont);}
    }
}
