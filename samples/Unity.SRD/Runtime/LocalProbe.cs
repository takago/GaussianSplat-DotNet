// Sony SRD is an explicit opt-in; importing this sample without its SDK is safe.
#if GAUSSIANSPLAT_SRD
using System;
using System.Threading;
using System.Threading.Tasks;
using GSdnt;
using UnityEngine;

namespace GSdnt.SRD
{
    [AddComponentMenu("GSdnt/SRD/Local Probe")]
    public sealed class LocalProbe : MonoBehaviour
    {
        public Placement placement;
        public ContentManager controller;
        public string modelPath="GaussianSplatDotNet/robot-animated.glb";
        CancellationTokenSource stop;
        Player loaded;
        async void Start(){
            if(placement==null)placement=GetComponent<Placement>();
            if(controller==null)controller=GetComponent<ContentManager>();
            if(placement==null||controller==null)return;
            stop=new CancellationTokenSource();var token=stop;
            try{
                float deadline=Time.realtimeSinceStartup+30;
                while(!placement.IsPlacementReady){token.Token.ThrowIfCancellationRequested();if(Time.realtimeSinceStartup>deadline)throw new TimeoutException();await Task.Yield();}
                var player=await Player.CreateAsync(modelPath,controller.gaussianShader,controller.contentRoot,token.Token,
                    ObjectQuality.Custom,maxGaussians:controller.objectGaussianBudget);
                if(token.IsCancellationRequested){if(player!=null)Destroy(player.gameObject);return;}
                loaded=player;
                var size=player.LocalBounds.size;float extent=Mathf.Max(size.x,Mathf.Max(size.y,size.z));
                if(extent>1e-6f)player.transform.localScale=Vector3.one*Mathf.Min(1,placement.maximumObjectExtent/extent);
                player.transform.localPosition=Vector3.zero;
                Debug.Log("SRD_LOCAL_LOAD_PASS: model loaded; verify left/right eye appearance on hardware");
            }catch(OperationCanceledException){}catch(Exception e){Debug.LogError("SRD_LOCAL_LOAD_FAIL: "+e.GetType().Name);}
            finally{if(stop==token)stop=null;token.Dispose();}
        }
        void OnDisable(){stop?.Cancel();if(loaded!=null){Destroy(loaded.gameObject);loaded=null;}}
        void OnDestroy(){stop?.Cancel();}
    }
}
#endif
