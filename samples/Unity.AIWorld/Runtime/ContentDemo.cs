using UnityEngine;

namespace GSdnt
{
    // Optional sample component: enables text dialogue and adds a panel.
    // New apps can attach ContentManager alone and build their own UI.
    [AddComponentMenu("GSdnt/Demos/Content Demo")]
    public sealed class ContentDemo : ContentManager
    {
        [Tooltip("Optional Japanese font asset for the sample panel.")]
        public Font dialogueFont;
        public bool showExamplePanel=true;
        private void Reset(){summoningEffect=true;enableTextDialogue=true;}
        protected override void Start()
        {
            enableTextDialogue=true; // sample, not the bare world component
            base.Start();
            if(showExamplePanel && GetComponent<ContentPanel>()==null)
            {
                var panel=gameObject.AddComponent<ContentPanel>();
                panel.controller=this;
                panel.dialogueFont=dialogueFont;
            }
        }
    }
}
