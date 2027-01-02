using System;
using GSdnt;
using UnityEngine;

namespace GSdnt.Samples
{
    // Attach to an empty GameObject. Set a local .spz/.ply/.splat path and the shader.
    [AddComponentMenu("GSdnt/Samples/ObjectDemo")]
    public sealed class ObjectDemo : MonoBehaviour
    {
        public string modelPath;
        public Shader gaussianShader;
        public ObjectQuality quality = ObjectQuality.Balanced;

        private async void Start()
        {
            if (string.IsNullOrWhiteSpace(modelPath)) return;
            try
            {
                var model = await Player.CreateAsync(modelPath, gaussianShader,
                    transform, destroyCancellationToken, quality);
                model.transform.localPosition = Vector3.zero;
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { if (this != null) Debug.LogError(e.Message, this); }
        }
    }
}
