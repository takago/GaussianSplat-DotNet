using UnityEngine;

// Compatibility component for existing scenes and the CLI setup script.
// New apps can attach GaussianWorldController alone and build their own UI.
[AddComponentMenu("Gaussian Splat/Gaussian AI World Example")]
public sealed class GaussianAIWorldExample : GaussianWorldController
{
    [Tooltip("Optional Japanese font asset for the sample panel.")]
    public Font dialogueFont;
    public bool showExamplePanel=true;
    protected override void Start()
    {
        base.Start();
        if(showExamplePanel && GetComponent<GaussianWorldPanel>()==null)
        {
            var panel=gameObject.AddComponent<GaussianWorldPanel>();
            panel.controller=this;
            panel.dialogueFont=dialogueFont;
        }
    }
}
