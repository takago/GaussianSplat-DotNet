using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GSdnt.ContentRuntime;
using UnityEngine;

namespace GSdnt
{
    // Opt-in local, no-network/no-LLM test for a separate scene. Not a dependency of the controller.
    [AddComponentMenu("GSdnt/Tests/Content API Smoke")]
    public sealed class ContentApiSmoke : MonoBehaviour
    {
        public ContentManager controller;
        private readonly CancellationTokenSource stop=new CancellationTokenSource();
        private bool running;
        private bool readyEvent,changedEvent,removedEvent;
        private int ownerThread;
        private Guid instance;
        private GameObject testAnchor;
        private bool wrongThread;
        private void Awake(){
            if(controller==null)controller=GetComponent<ContentManager>();
            if(controller==null){Debug.LogError("AIWORLD_API_FAIL: assign controller");enabled=false;return;}
            ownerThread=Thread.CurrentThread.ManagedThreadId;
            controller.SessionReady+=OnReady;controller.InstanceChanged+=OnChanged;controller.InstanceRemoved+=OnRemoved;
            // Isolated test configuration: never writes Hub mode or credentials to disk.
            controller.ConfigureBeforeStart(new ContentSettings(),local:true);
            if(controller.userAnchor==null){testAnchor=new GameObject("API Smoke Anchor");controller.userAnchor=testAnchor.transform;}
            controller.summoningEffect=false;
        }
        private void CheckThread(){if(Thread.CurrentThread.ManagedThreadId!=ownerThread)wrongThread=true;}
        private void OnReady(bool ready){CheckThread();readyEvent=ready;}
        private void OnChanged(ContentInstance item){CheckThread();if(item.InstanceId==instance&&item.State==InstanceState.Ready)changedEvent=true;}
        private void OnRemoved(Guid id){CheckThread();if(id==instance)removedEvent=true;}
        private sealed class TestFailure:Exception{public TestFailure(string name):base(name){}}
        private static void Check(bool condition,string name){if(!condition)throw new TestFailure(name);}
        private async Task Until(Func<bool> condition){
            float until=Time.realtimeSinceStartup+10;
            while(!condition()){stop.Token.ThrowIfCancellationRequested();Check(Time.realtimeSinceStartup<until,"event timeout");await Task.Yield();}
        }
        private async void Start(){
            running=true;
            try{
                await Until(()=>controller.IsReady&&readyEvent);
                Check(!controller.IsHubMode&&!controller.CanGenerate&&!controller.HasDialogue,"local policy / no dialogue");
                var schema=controller.GetToolSchema();Check(schema.Count==7,"local tool schema");schema.Clear();
                Check(controller.GetToolSchema().Count==7,"schema copy");
                var dispatch=controller.CreateToolDispatcher();
                var listing=await Task.Run(()=>dispatch("list_instances","{}",stop.Token));
                Check((bool)listing["ok"],"external worker tool dispatcher");
                var results=await controller.SearchContentAsync("robot",ct:stop.Token);Check(results.Length==1,"local search");
                var obj=await controller.PlaceAsync(results[0].Id,"API robot",new Vector3(0,.7f,2),relativeToUser:false,ct:stop.Token);
                instance=obj.InstanceId;Check(obj.ContentId==results[0].Id&&instance!=results[0].Id,"content vs instance");
                // A Ready snapshot may have been delivered before the awaiting caller resumed.
                controller.MoveInstance(instance,new Vector3(.4f,.8f,2));
                controller.RotateInstance(instance,new Vector3(0,45,0));controller.ScaleInstance(instance,.8f);
                await Until(()=>changedEvent);
                var item=controller.ListInstances().Single();Check(Mathf.Abs(item.Position.X-.4f)<.001f&&Mathf.Abs(item.RotationDegrees.Y-45)<.001f&&Mathf.Abs(item.Scale-.8f)<.001f,"transform API");
                Check(controller.TryGetGaussianCounts(instance,out int rendered,out int source)&&rendered>0&&source>=rendered,"renderer counts");
                Check(await controller.RemoveInstanceAsync(instance),"remove API");await Until(()=>removedEvent);
                Check(controller.ListInstances().Length==0&&!wrongThread,"empty world / main-thread events");
                Debug.Log("AIWORLD_API_PASS: local search, summon, transform, counts, remove, events (no GUI)");
            }catch(OperationCanceledException){Debug.Log("AIWORLD_API_CANCELLED");}
            catch(TestFailure e){Debug.LogError("AIWORLD_API_FAIL: "+e.Message);}
            catch(Exception e){Debug.LogError("AIWORLD_API_FAIL: "+ContentManager.SafeError(e));}
            finally{running=false;if(this==null)stop.Dispose();}
        }
        private void OnDestroy(){
            stop.Cancel();if(controller!=null){controller.SessionReady-=OnReady;controller.InstanceChanged-=OnChanged;controller.InstanceRemoved-=OnRemoved;}
            if(testAnchor!=null)Destroy(testAnchor);
            if(!running)stop.Dispose();
        }
    }
}
