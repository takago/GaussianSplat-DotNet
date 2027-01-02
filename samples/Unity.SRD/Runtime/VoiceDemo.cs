// Sony SRD is an explicit opt-in; importing this sample without its SDK is safe.
#if GAUSSIANSPLAT_SRD
using UnityEngine;

namespace GSdnt.SRD
{
    /// <summary>Small sample policy, not a dependency of GaussianSplat-DotNet. Explicitly start voice via the optional voice UI or host API.</summary>
    [DefaultExecutionOrder(-90)]
    [DisallowMultipleComponent]
    [AddComponentMenu("GSdnt/SRD/Voice Demo")]
    public sealed class VoiceDemo : MonoBehaviour
    {
        public Placement placement;
        public VoiceDialogue voice;
        void Awake(){
            if(placement==null)placement=GetComponent<Placement>();
            if(voice==null)voice=GetComponent<VoiceDialogue>();
            if(placement==null||voice==null){Debug.LogError("SRD voice demo: assign placement and voice");enabled=false;return;}
            voice.StartGate=()=>placement!=null&&placement.IsPlacementReady;
            voice.additionalInstructions="SRD tabletop demo: coordinates are logical units, not physical metres. " +
                "For user-relative initial placement choose x from -0.55 to 0.55, y=0.35, z=1.8; scale 0.6 to 1.0. " +
                "For absolute world frame use x from -0.55 to 0.55, y=0, z=0. Avoid large moves or scales. " +
                "These are suggested positions, not hardware limits. Use list_instances before moving.";
            // No automatic microphone start; the operator chooses when to connect.
        }
    }
}
#endif
