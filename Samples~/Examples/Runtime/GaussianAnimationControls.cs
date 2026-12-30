using GaussianSplat.Unity;
using UnityEngine;

namespace GaussianSplat.Unity.Samples
{
    // Minimal sample UI; the renderer itself has no UI dependency.
    [RequireComponent(typeof(GaussianSplatPlayer))]
    public sealed class GaussianAnimationControls : MonoBehaviour
    {
        private GaussianSplatPlayer player;
        private void Awake() => player = GetComponent<GaussianSplatPlayer>();
        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(12,12,350,220),GUI.skin.box);
            if (!player.IsLoaded) { GUILayout.Label("Model not loaded; inspect Unity Console."); GUILayout.EndArea(); return; }
            GUILayout.Label($"Gaussians: {player.Count:N0}/{player.SourceCount:N0}");
            GUILayout.Label($"Clip: {player.ClipName}  ({player.Duration:F2}s)");
            if (player.ClipCount > 0)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(player.IsPlaying ? "Pause" : "Play"))
                { if (player.IsPlaying) player.Pause(); else player.Play(); }
                if (GUILayout.Button("Restart")) player.Seek(0);
                if (player.ClipCount > 1 && GUILayout.Button("Next clip")) player.SelectClip((player.ClipIndex+1)%player.ClipCount);
                GUILayout.EndHorizontal();
                float position = (float)player.TimeSeconds;
                float next = GUILayout.HorizontalSlider(position,0,Mathf.Max(.001f,player.Duration));
                if (Mathf.Abs(next-position) > .0001f) player.Seek(next);
                player.loop = GUILayout.Toggle(player.loop,"Loop");
                GUILayout.Label($"Playback speed: {player.speed:F2}x");
                player.speed = GUILayout.HorizontalSlider(player.speed,.25f,2f);
            }
            GUILayout.EndArea();
        }
    }
}
