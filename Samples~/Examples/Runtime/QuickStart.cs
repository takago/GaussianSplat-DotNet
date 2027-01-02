using System;
using GSdnt;
using UnityEngine;

namespace GSdnt.Samples
{
    // Attach to an empty GameObject, assign the shader, and press Play.
    [AddComponentMenu("GSdnt/Samples/QuickStart")]
    public sealed class QuickStart : MonoBehaviour
    {
        public Shader gaussianShader;
        public string modelPath = "GaussianSplatDotNet/robot-animated.glb";

        public ObjectQuality quality = ObjectQuality.Custom;

        private async void Start()
        {
            try
            {
                var model = await Player.CreateAsync(modelPath, gaussianShader, transform, destroyCancellationToken, quality);
                model.transform.localPosition = Vector3.zero;
                model.Play();
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { if (this != null) Debug.LogError(e.Message, this); }
        }
    }
}
