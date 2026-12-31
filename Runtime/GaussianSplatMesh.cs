using System;
using GaussianSplat.Core;
using UnityEngine;
using UnityEngine.Rendering;
using N = System.Numerics;

namespace GaussianSplat.Unity
{
    // One immutable Gaussian texture, one mutable node palette, one sorted index buffer.
    // Geometry is a quad per Gaussian, expanded by the projection Jacobian in the shader.
    internal sealed class GaussianSplatMesh : IDisposable
    {
        private readonly GltfScene scene;
        private readonly DepthSorter sorter;
        private readonly int[] indices;
        private readonly Color[] rows;
        private readonly N.Matrix4x4[] worldPalette;
        private static readonly N.Matrix4x4 ReflectZ = N.Matrix4x4.CreateScale(1, 1, -1);
        private Mesh mesh;
        private Material material;
        private Texture2D data, palette;
        private GameObject child;
        private bool disposed;
        private readonly bool preview;
        private static readonly int RadiusId = Shader.PropertyToID("_Radius");
        private float lastRadius = -1;

        public GaussianSplatMesh(Transform parent, GltfScene scene, Shader shader, bool preview = false)
        {
            this.scene = scene; this.preview = preview;
            var splats = scene.Model.Splats;
            int count = splats.Length;
            if (count <= 0 || count > FixedObjectLoader.MaxRenderRecords) throw new ArgumentOutOfRangeException(nameof(scene));
            if (!SystemInfo.SupportsTextureFormat(TextureFormat.RGBAFloat) || !SystemInfo.supports32bitsIndexBuffer)
                throw new NotSupportedException("RGBAFloat textures and 32-bit mesh indices are required.");
            int width = 1024, height = (count + 255) / 256;
            if (width > SystemInfo.maxTextureSize || height > SystemInfo.maxTextureSize || scene.Nodes.Length > SystemInfo.maxTextureSize)
                throw new NotSupportedException("Gaussian data or node palette exceeds GPU texture limits.");
            sorter = new DepthSorter(splats);
            indices = new int[checked(count * 6)];
            rows = new Color[checked(scene.Nodes.Length * 4)];
            worldPalette = new N.Matrix4x4[scene.Nodes.Length];
            try
            {
                data = NewTexture(width, height, "Gaussian data");
                if (preview) data.hideFlags = HideFlags.HideAndDontSave;
                var pixels = new Color[checked(width * height)];
                bool inputSrgb = scene.ColorSpace == "srgb_rec709_display";
                bool outputLinear = QualitySettings.activeColorSpace == ColorSpace.Linear;
                for (int i = 0; i < count; i++)
                {
                    var g = splats[i]; int p = i * 4;
                    pixels[p] = new Color(g.AxisX.X, g.AxisX.Y, g.AxisX.Z, g.Center.X);
                    pixels[p+1] = new Color(g.AxisY.X, g.AxisY.Y, g.AxisY.Z, g.Center.Y);
                    pixels[p+2] = new Color(g.AxisZ.X, g.AxisZ.Y, g.AxisZ.Z, g.Center.Z);
                    float ConvertColor(float x) => inputSrgb == !outputLinear ? x : outputLinear ? Mathf.GammaToLinearSpace(x) : Mathf.LinearToGammaSpace(x);
                    pixels[p+3] = new Color(ConvertColor(g.Rgba.X), ConvertColor(g.Rgba.Y), ConvertColor(g.Rgba.Z), g.Rgba.W);
                }
                data.SetPixelData(pixels, 0); data.Apply(false, true);
                palette = NewTexture(4, scene.Nodes.Length, "Gaussian node palette");
                if (preview) palette.hideFlags = HideFlags.HideAndDontSave;
                material = new Material(shader) { name = "GaussianSplat runtime", enableInstancing = true };
                if (preview) material.hideFlags = HideFlags.HideAndDontSave;
                material.SetTexture("_SplatData", data); material.SetTexture("_NodePalette", palette);
                material.SetInteger("_DataWidth", width);
                mesh = new Mesh { name = "Gaussian quads", indexFormat = IndexFormat.UInt32 };
                if (preview) mesh.hideFlags = HideFlags.HideAndDontSave;
                mesh.MarkDynamic();
                var vertices = new Vector3[checked(count * 4)];
                var corners = new Vector2[vertices.Length];
                var address = new Vector2[vertices.Length];
                var quad = new[] { new Vector2(-1,-1), new Vector2(1,-1), new Vector2(1,1), new Vector2(-1,1) };
                for (int i = 0; i < count; i++)
                {
                    for (int k = 0; k < 4; k++) { corners[4*i+k] = quad[k]; address[4*i+k] = new Vector2(i, scene.NodeIds[i]); }
                    PutIndices(i, i);
                }
                mesh.vertices = vertices; mesh.uv = corners; mesh.uv2 = address;
                mesh.SetIndices(indices, MeshTopology.Triangles, 0, false);
                child = new GameObject("GaussianSplat (runtime)") { layer = parent.gameObject.layer };
                child.transform.SetParent(parent, false);
                if (preview) { child.name = "GaussianSplat (preview)"; child.hideFlags = HideFlags.HideAndDontSave; }
                var filter = child.AddComponent<MeshFilter>(); filter.sharedMesh = mesh;
                var renderer = child.AddComponent<MeshRenderer>(); renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off; renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
            catch { Dispose(); throw; }
        }
        private static Texture2D NewTexture(int w, int h, string name) => new Texture2D(w, h, TextureFormat.RGBAFloat, false, true)
        { name = name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        private void PutIndices(int offset, int id)
        {
            int i = offset * 6, b = id * 4;
            indices[i] = b; indices[i+1] = b+1; indices[i+2] = b+2;
            indices[i+3] = b; indices[i+4] = b+2; indices[i+5] = b+3;
        }
        public void SetAppearance(GaussianAppearance appearance)
        {
            if (!material.HasProperty("_Opacity") || !material.HasProperty("_ClipEnabled") || !material.HasProperty("_ClipPlane"))
                throw new InvalidOperationException("Appearance requires the matching Gaussian URP shader.");
            var p=appearance.Plane;
            material.SetFloat("_Opacity",appearance.Opacity);
            material.SetFloat("_ClipEnabled",appearance.ClipEnabled?1:0);
            material.SetVector("_ClipPlane",new Vector4(p.X,p.Y,p.Z,p.W));
        }
        public void SetRadius(float radius)
        {
            if (float.IsNaN(radius) || float.IsInfinity(radius)) radius = 3;
            if (lastRadius == radius) return;
            material.SetFloat(RadiusId, radius); lastRadius = radius;
        }
        public void SetPose(GltfPlayer player, float radius)
        {
            for (int i = 0; i < player.Palette.Length; i++)
            {
                var m = player.Palette[i]; int p = i * 4;
                rows[p] = new Color(m.M11,m.M12,m.M13,m.M14);
                rows[p+1] = new Color(m.M21,m.M22,m.M23,m.M24);
                rows[p+2] = new Color(m.M31,m.M32,m.M33,m.M34);
                rows[p+3] = new Color(m.M41,m.M42,m.M43,m.M44);
            }
            palette.SetPixelData(rows, 0); palette.Apply(false, false);
            SetRadius(radius);
            // Core bounds enclose the animated 3-sigma ellipsoids. Reflect Z once.
            var (lo, hi) = player.Bounds();
            var min = new Vector3(lo.X, lo.Y, -hi.Z); var max = new Vector3(hi.X, hi.Y, -lo.Z);
            mesh.bounds = new Bounds((min + max) * .5f, max - min + Vector3.one * .001f);
        }
        // System.Numerics uses row vectors, Unity uses column vectors. Transpose on conversion.
        private static N.Matrix4x4 RowMatrix(Matrix4x4 m) => new N.Matrix4x4(
            m.m00,m.m10,m.m20,m.m30, m.m01,m.m11,m.m21,m.m31,
            m.m02,m.m12,m.m22,m.m32, m.m03,m.m13,m.m23,m.m33);
        public void SyncLayer(int layer) { if (child != null && child.layer != layer) child.layer = layer; }
        public void Sort(Camera camera, GltfPlayer player)
        {
            if (child == null) return;
            // World-space distances also handle non-uniform host scaling.
            var host = ReflectZ * RowMatrix(child.transform.localToWorldMatrix);
            for (int i = 0; i < worldPalette.Length; i++) worldPalette[i] = player.Palette[i] * host;
            sorter.SetTransformedCenters(scene.Model.Splats, scene.NodeIds, worldPalette);
            var p = camera.transform.position;
            var order = sorter.SortDistance(new N.Vector3(p.x, p.y, p.z));
            for (int i = 0; i < order.Length; i++) PutIndices(i, order[i]);
            mesh.SetIndices(indices, MeshTopology.Triangles, 0, false);
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (child != null) { child.SetActive(false); DestroyOwned(child); }
            DestroyOwned(mesh); DestroyOwned(material); DestroyOwned(data); DestroyOwned(palette);
        }
        private void DestroyOwned(UnityEngine.Object value)
        {
            if (value == null) return;
            if (!preview && Application.isPlaying) UnityEngine.Object.Destroy(value); else UnityEngine.Object.DestroyImmediate(value);
        }
    }
}
