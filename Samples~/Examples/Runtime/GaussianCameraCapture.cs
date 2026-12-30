using System;
using System.IO;
using UnityEngine;

namespace GaussianSplat.Unity.Samples
{
    // Desktop webcam snapshot. Capture only on explicit local action; never transmits the image.
    public static class GaussianCameraCapture
    {
        public const int MaxImageBytes = 32 * 1024 * 1024;
        public static byte[] CaptureJpeg(WebCamTexture camera)
        {
            if (camera == null || !camera.isPlaying || camera.width < 32 || camera.height < 32)
                throw new InvalidOperationException("Camera has no valid frame.");
            int w = camera.width, h = camera.height;
            if (w > 4096 || h > 4096 || (long)w*h > 8_388_608)
                throw new InvalidOperationException("Camera resolution too large. Use a smaller capture resolution.");
            var pixels = camera.GetPixels32();
            if (pixels.Length != w*h) throw new InvalidOperationException("Camera frame dimensions changed; try another frame.");
            int angle = ((camera.videoRotationAngle % 360) + 360) % 360;
            if (angle % 90 != 0) throw new InvalidOperationException("Unsupported camera rotation.");
            bool mirror = camera.videoVerticallyMirrored;
            int ow = angle == 90 || angle == 270 ? h : w, oh = angle == 90 || angle == 270 ? w : h;
            var oriented = new Color32[pixels.Length];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                // Unity pixel arrays use bottom-left origin. Correct vertical flip, then clockwise rotation.
                int v = mirror ? h-1-y : y, ox = x, oy = v;
                switch (angle) {
                    case 90: ox=v; oy=w-1-x; break;
                    case 180: ox=w-1-x; oy=h-1-v; break;
                    case 270: ox=h-1-v; oy=x; break;
                }
                oriented[oy*ow+ox] = pixels[y*w+x];
            }
            var tex = new Texture2D(ow,oh,TextureFormat.RGBA32,false,false);
            try {
                tex.SetPixels32(oriented);tex.Apply(false,false);
                byte[] jpg = ImageConversion.EncodeToJPG(tex,90);
                if(jpg == null || jpg.Length == 0 || jpg.Length > MaxImageBytes) throw new InvalidDataException("Invalid encoded snapshot.");
                return jpg;
            } finally { UnityEngine.Object.Destroy(tex); }
        }
        // Local trusted photograph fallback, useful where Unity's native camera backend is unavailable.
        public static (byte[] Bytes,string MediaType) ReadPhoto(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            string media = ext == ".png" ? "image/png" : ext == ".jpg" || ext == ".jpeg" ? "image/jpeg" : throw new InvalidDataException("Choose JPEG or PNG.");
            using (var input = File.OpenRead(path)) {
                long size = input.Length;
                if(size <= 0 || size > MaxImageBytes) throw new InvalidDataException("Image must be 1..32 MiB.");
                var data = new byte[(int)size];int offset=0;
                while(offset<data.Length){int n=input.Read(data,offset,data.Length-offset);if(n==0)throw new EndOfStreamException();offset+=n;}
                if(input.ReadByte()!=-1)throw new InvalidDataException("Image changed during reading.");
                return (data,media);
            }
        }
    }
}
