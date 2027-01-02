// Sony SRD is an explicit opt-in; importing this sample without its SDK is safe.
#if GAUSSIANSPLAT_SRD
using System;
using UnityEngine;
using global::SRD.Core;

namespace GSdnt.SRD
{
    /// <summary>Adapter for the Sony v2.6 SRDManager. Does not change the SDK cameras or render pipeline.
    /// Width maps to logical world units; depth/height are application policy, not guaranteed physical viewing volume.</summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    [AddComponentMenu("GSdnt/SRD/Placement")]
    public sealed class Placement : MonoBehaviour
    {
        public SRDManager manager;
        public ContentManager controller;
        [Min(.01f)] public float logicalWidth=2f;
        [Range(0,1)] public float depthFraction=.18f;
        [Min(.01f)] public float maximumObjectExtent=.65f;
        Transform root,anchor;
        public bool IsPlacementReady {get;private set;}
        void Awake(){
            if(controller==null)controller=GetComponent<ContentManager>();
            if(manager==null||controller==null){Debug.LogError("SRD placement: assign SRDManager and world controller");enabled=false;return;}
            root=new GameObject("SRD Gaussian Content Root").transform;
            root.gameObject.layer=controller.gameObject.layer;
            anchor=new GameObject("SRD Logical User Anchor").transform;anchor.SetParent(root,false);
            anchor.localPosition=new Vector3(0,-.35f,-1.8f);
            controller.contentRoot=root;controller.userAnchor=anchor;controller.summoningEffect=false;
            controller.fitModelExtent=maximumObjectExtent;
        }
        void LateUpdate(){
            if(manager==null||root==null)return;
            var e=manager.DisplayEdges;
            if(e==null||e.LeftBottom==null||e.RightBottom==null||e.LeftUp==null||e.RightUp==null)return;
            var left=e.LeftBottom.position;var right=e.RightBottom.position;
            float width=Vector3.Distance(left,right);
            if(float.IsNaN(width)||float.IsInfinity(width)||width<1e-5f||logicalWidth<=0)return;
            var x=(right-left).normalized;
            // Objects stand in the manager's upright frame, not normal to the slanted panel.
            var up=Vector3.ProjectOnPlane(manager.transform.up,x).normalized;
            if(up.sqrMagnitude<.5f)return;
            var forward=Vector3.Cross(x,up).normalized;
            if(forward.sqrMagnitude<.5f)return;
            var centre=(left+right+e.LeftUp.position+e.RightUp.position)*.25f;
            root.SetPositionAndRotation(centre+forward*(width*depthFraction),Quaternion.LookRotation(forward,up));
            root.localScale=Vector3.one*(width/logicalWidth);
            IsPlacementReady=true;
        }
        void OnDestroy(){if(root!=null)Destroy(root.gameObject);}
    }
}
#endif
