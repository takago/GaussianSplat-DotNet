using System;
using GaussianSplat.Unity;
using UnityEngine;

namespace GaussianSplat.Unity.Samples
{
    // Attach to an empty GameObject. Set a local .spz/.ply/.splat path and the shader.
    public sealed class GaussianObjectExample : MonoBehaviour
    {
        public string modelPath;
        public Shader gaussianShader;
        public GaussianObjectQuality quality = GaussianObjectQuality.Balanced;

        private async void Start()
        {
            if (string.IsNullOrWhiteSpace(modelPath)) return;
            try
            {
                var model = await GaussianSplatPlayer.CreateAsync(modelPath, gaussianShader,
                    transform, destroyCancellationToken, quality);
                model.transform.localPosition = Vector3.zero;
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { if (this != null) Debug.LogError(e.Message, this); }
        }
    }
}
