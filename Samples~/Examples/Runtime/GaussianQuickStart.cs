using System;
using GaussianSplat.Unity;
using UnityEngine;

namespace GaussianSplat.Unity.Samples
{
    // Attach to an empty GameObject, assign the shader, and press Play.
    public sealed class GaussianQuickStart : MonoBehaviour
    {
        public Shader gaussianShader;
        public string modelPath = "GaussianSplatDotNet/robot-animated.glb";

        public GaussianObjectQuality quality = GaussianObjectQuality.Custom;

        private async void Start()
        {
            try
            {
                var model = await GaussianSplatPlayer.CreateAsync(modelPath, gaussianShader, transform, destroyCancellationToken, quality);
                model.transform.localPosition = Vector3.zero;
                model.Play();
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { if (this != null) Debug.LogError(e.Message, this); }
        }
    }
}
