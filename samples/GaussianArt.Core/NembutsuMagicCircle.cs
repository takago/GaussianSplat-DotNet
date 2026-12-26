using System.Numerics;
using GaussianSplat.Core;

namespace GaussianArt.Core;

public static class NembutsuMagicCircle
{
    public static ArtScene Create(float spacing = MagicCircle.DefaultSpacing, int maximum = MagicCircle.DefaultMaximum, bool glow = true)
    {
        var budget = new GaussianBudget(maximum);
        var nodes = new List<ArtNode> { new("Root", -1, Vector3.Zero, Quaternion.Identity, Vector3.One, []) };
        var tracks = new List<GltfTrack>();
        var amber = new Vector3(1.0f, .73f, .30f);
        var vermilion = new Vector3(.95f, .40f, .22f);
        var teal = new Vector3(.24f, .86f, .78f);
        StrokeBuilder Layer() => new(budget, spacing, glow);
        int Add(string name, StrokeBuilder builder, float y)
        {
            int id = nodes.Count;
            nodes.Add(new(name, 0, new(0, y, 0), Quaternion.Identity, Vector3.One, builder.Build()));
            return id;
        }

        var text = Layer();
        text.Circle(1.24f, .014f, amber, .90f);
        text.Circle(1.20f, .008f, amber, .58f);
        text.Circle(.80f, .010f, amber, .62f);
        AddGlyphRing(text, 1.0f, .36f, amber, startAngle: -MathF.PI / 2);
        for (int i = 0; i < 12; i++)
        {
            float a = -MathF.PI / 2 + (i + .5f) * MathF.Tau / 12f;
            text.Stroke([StrokeBuilder.Polar(.83f, a), StrokeBuilder.Polar(1.17f, a)], false, .0065f, teal, .55f);
        }
        int textId = Add("Nembutsu ring", text, .03f);
        tracks.Add(Spin(textId, 1));

        var lotus = Layer();
        lotus.Circle(.66f, .012f, vermilion, .88f);
        lotus.Circle(.58f, .0085f, teal, .70f);
        for (int i = 0; i < 12; i++)
        {
            float a = i * MathF.Tau / 12f;
            var points = Enumerable.Range(0, 49).Select(j => {
                float t = j * MathF.Tau / 48f;
                float radial = .34f + .16f * MathF.Pow(MathF.Sin(t), 2) + .05f * MathF.Cos(t);
                return StrokeBuilder.Polar(radial, a + .16f * MathF.Sin(t));
            }).ToArray();
            lotus.Stroke(points, true, .0125f, vermilion, .88f);
        }
        var hex = Enumerable.Range(0, 6).Select(i => StrokeBuilder.Polar(.40f, i * MathF.Tau / 6f)).ToArray();
        lotus.Stroke([hex[0], hex[2], hex[4]], true, .009f, amber, .60f);
        lotus.Stroke([hex[1], hex[3], hex[5]], true, .009f, amber, .60f);
        int lotusId = Add("Lotus orbit", lotus, .17f);
        tracks.Add(Spin(lotusId, -2));
        tracks.Add(Oscillate(lotusId, "translation", 2, t => new(0, .17f + .03f * MathF.Sin(t), 0, 0)));

        var core = Layer();
        core.Circle(.24f, .012f, teal, .86f);
        core.Circle(.14f, .011f, amber, .90f);
        var rays = Enumerable.Range(0, 8).Select(i => StrokeBuilder.Polar(i % 2 == 0 ? .23f : .08f, i * MathF.Tau / 8f)).ToArray();
        core.Stroke(rays, true, .0135f, amber, .92f);
        foreach (float angle in new[] { 0f, MathF.PI / 3f, 2f * MathF.PI / 3f })
        {
            var points = Enumerable.Range(0, 96).Select(i => {
                float t = i * MathF.Tau / 96f;
                return new Vector3(.10f * MathF.Cos(t) * MathF.Cos(angle), .12f * MathF.Sin(t), .10f * MathF.Cos(t) * MathF.Sin(angle));
            }).ToArray();
            core.Stroke(points, true, .0085f, teal, .68f);
        }
        int coreId = Add("Radiant core", core, .34f);
        tracks.Add(Spin(coreId, 2));
        tracks.Add(Oscillate(coreId, "translation", 3, t => new(0, .34f + .04f * MathF.Sin(t), 0, 0)));
        tracks.Add(Oscillate(coreId, "scale", 3, t => { float s = 1 + .11f * MathF.Sin(t); return new(s, s, s, 0); }));
        return new(nodes.ToArray(), new("Namu Amida Butsu", tracks.ToArray()));
    }

    // Six fixed rendered text masks (Noto Serif CJK JP Bold). No font or
    // font library is needed at runtime. Bit x denotes column x, top row first.
    // These are rendered sample artwork, not a reusable font.
    private const int GlyphSize = 40;
    private static readonly ulong[][] GlyphRows =
    [
        // 南
        [
            0x0000000000UL, 0x0000000000UL, 0x0000000000UL, 0x00000C0000UL, 0x00007C0000UL,
            0x00003C0000UL, 0x01803C0000UL, 0x07C03C0000UL, 0x0FFFFFFFF0UL, 0x00003C0000UL,
            0x00003C0000UL, 0x00003C0000UL, 0x00C03C0000UL, 0x01C03C0180UL, 0x03FFFFFF80UL,
            0x07FFFFFF80UL, 0x03E1C0C780UL, 0x03E3C3C780UL, 0x03E1C38780UL, 0x03E0E78780UL,
            0x03E2678780UL, 0x03EF638780UL, 0x03EFFFE780UL, 0x03E03C0780UL, 0x03E03C0780UL,
            0x03E23C0780UL, 0x03EF3C0780UL, 0x03FFFFF780UL, 0x03E03C0780UL, 0x03E03C0780UL,
            0x03E03C0780UL, 0x03E03C0780UL, 0x03FE3C0780UL, 0x01F83C0780UL, 0x01F03C0780UL,
            0x00F01C0780UL, 0x0000000180UL, 0x0000000000UL, 0x0000000000UL, 0x0000000000UL,
        ],
        // 無
        [
            0x0000000000UL, 0x0000000000UL, 0x0000000000UL, 0x0000000E00UL, 0x0000003E00UL,
            0x0040003F00UL, 0x00E0001F00UL, 0x01E0000F80UL, 0x03FFFFFF80UL, 0x003EF3EFC0UL,
            0x003CF1CFC0UL, 0x003CF1CFE0UL, 0x003CF1CF70UL, 0x003CF1CF38UL, 0x01BCF1CF08UL,
            0x039C71CF00UL, 0x07FFFFFFF8UL, 0x003EFBEFF0UL, 0x003C71CF00UL, 0x003CF1CF00UL,
            0x003CF1CF00UL, 0x003CF1CF00UL, 0x01BCF1CF00UL, 0x039C71CF00UL, 0x07FFFFFFF0UL,
            0x07FFFFFFF0UL, 0x0000000000UL, 0x001C182200UL, 0x0078306300UL, 0x01F0F0E300UL,
            0x03E1E1C380UL, 0x03E1E1C3E0UL, 0x07C1E1C1F0UL, 0x0781C1C1F8UL, 0x0781C1C0F8UL,
            0x0300008070UL, 0x0000000000UL, 0x0000000000UL, 0x0000000000UL, 0x0000000000UL,
        ],
        // 阿
        [
            0x0000000000UL, 0x0000000000UL, 0x0000000000UL, 0x0000000000UL, 0x0300002000UL,
            0x07800070E0UL, 0x0FFFFFFFE0UL, 0x03FFFFF9E0UL, 0x03C000F1E0UL, 0x03C00079E0UL,
            0x03C00079E0UL, 0x03C30039E0UL, 0x03C78E19E0UL, 0x03CFFE19E0UL, 0x03C78E0DE0UL,
            0x03C78E05E0UL, 0x03C78E0DE0UL, 0x03C78E19E0UL, 0x03C78E39E0UL, 0x03C78E31E0UL,
            0x03C78E71E0UL, 0x03C78E71E0UL, 0x03C79EF1E0UL, 0x03C7FEF1E0UL, 0x03C78EF1E0UL,
            0x03C78EF9E0UL, 0x03C38EFFE0UL, 0x03C0067DE0UL, 0x03C00079E0UL, 0x03C00019E0UL,
            0x03C00001E0UL, 0x03E00001E0UL, 0x03FF0001E0UL, 0x01F80001E0UL, 0x01F80001E0UL,
            0x00F00001E0UL, 0x0000000000UL, 0x0000000000UL, 0x0000000000UL, 0x0000000000UL,
        ],
        // 弥
        [
            0x0000000000UL, 0x0000000000UL, 0x0000000000UL, 0x0000080000UL, 0x0000FC1800UL,
            0x0000FC7FF8UL, 0x00007C7FF0UL, 0x00807C3C00UL, 0x01803C3C00UL, 0x03C03E3C00UL,
            0x07E01E3C00UL, 0x07FFFE3C00UL, 0x00030F3C30UL, 0x000F873FF0UL, 0x0007833FF0UL,
            0x000783BCF0UL, 0x00078180F0UL, 0x00278CC0F0UL, 0x0067FC0070UL, 0x00E7BC1870UL,
            0x01C7BE3C78UL, 0x03C79E7FF8UL, 0x03C79E7C78UL, 0x07878F3C78UL, 0x0787873C00UL,
            0x0787873C00UL, 0x078783BC00UL, 0x078781BC00UL, 0x070780BC00UL, 0x0207807E00UL,
            0x0007801E00UL, 0x0007801E00UL, 0x0007F81F00UL, 0x0007E00FF0UL, 0x0007C00FC0UL,
            0x0003C007C0UL, 0x0000000180UL, 0x0000000000UL, 0x0000000000UL, 0x0000000000UL,
        ],
        // 陀
        [
            0x0000000000UL, 0x0000000000UL, 0x0000000000UL, 0x0000000000UL, 0x000F0060E0UL,
            0x000F00FFE0UL, 0x000F01FFE0UL, 0x070F04F1E0UL, 0x0FFFFCF1E0UL, 0x1F800E79E0UL,
            0x07800F39E0UL, 0x03800FB9E0UL, 0x01800799E0UL, 0x0080FF99E0UL, 0x0000FB8DE0UL,
            0x0080780DE0UL, 0x01C07819E0UL, 0x03E07839E0UL, 0x07F87831E0UL, 0x01FC7871E0UL,
            0x007E78F1E0UL, 0x000FF8F1E0UL, 0x0000F8E1E0UL, 0x000078E1E0UL, 0x000078F1E0UL,
            0x000078FFE0UL, 0x040078FDE0UL, 0x060078F9E0UL, 0x06007879E0UL, 0x06007819E0UL,
            0x0700F801E0UL, 0x0FFFF801E0UL, 0x0FFFF001E0UL, 0x0FFFF001E0UL, 0x01FFC001E0UL,
            0x00000000E0UL, 0x0000000000UL, 0x0000000000UL, 0x0000000000UL, 0x0000000000UL,
        ],
        // 仏
        [
            0x0000000000UL, 0x0000000000UL, 0x0000000000UL, 0x0000E07E00UL, 0x0007E03E00UL,
            0x0003E03E00UL, 0x0003F01F00UL, 0x0001F01F00UL, 0x0001F00F00UL, 0x0001F00F80UL,
            0x0001F00780UL, 0x0000F00780UL, 0x0000F00FC0UL, 0x0000F807C0UL, 0x00007807E0UL,
            0x00007807E0UL, 0x00007807F0UL, 0x00003807B0UL, 0x000C3C0798UL, 0x001C1C0788UL,
            0x00381C0780UL, 0x00781C0780UL, 0x00F00C0780UL, 0x01F00E0780UL, 0x01E0060780UL,
            0x03E0060780UL, 0x07FE020780UL, 0x07DFFFC780UL, 0x07C7FFF780UL, 0x07C0FFE780UL,
            0x07801FE780UL, 0x078003C780UL, 0x0780004780UL, 0x0300000780UL, 0x0000000000UL,
            0x0000000000UL, 0x0000000000UL, 0x0000000000UL, 0x0000000000UL, 0x0000000000UL,
        ],
    ];

    private static void AddGlyphRing(StrokeBuilder builder, float radius, float glyphScale, Vector3 color, float startAngle)
    {
        float cell = glyphScale / GlyphSize;
        for (int i = 0; i < GlyphRows.Length; i++)
        {
            float a = startAngle + i * MathF.Tau / GlyphRows.Length;
            Vector3 center = StrokeBuilder.Polar(radius, a);
            Vector3 tangent = new(-MathF.Sin(a), 0, MathF.Cos(a));
            Vector3 radial = new(MathF.Cos(a), 0, MathF.Sin(a));
            for (int y = 0; y < GlyphSize; y++)
            {
                ulong row = GlyphRows[i][y];
                int x = 0;
                while (x < GlyphSize)
                {
                    if ((row & (1UL << x)) == 0) { x++; continue; }
                    int first = x++;
                    while (x < GlyphSize && (row & (1UL << x)) != 0) x++;
                    float up = (GlyphSize * .5f - y - .5f) * cell;
                    Vector3 P(float col) => center + tangent * ((col - GlyphSize * .5f) * cell) + radial * up;
                    // Even a single occupied cell is a short nonzero stroke.
                    builder.Stroke([P(first + .25f), P(x - .25f)], false, cell * .87f, color, .94f);
                }
            }
        }
    }

    private static GltfTrack Spin(int node, int turns)
    {
        int segments = Math.Abs(turns) * 8;
        var times = new float[segments + 1]; var values = new Vector4[times.Length];
        for (int i = 0; i <= segments; i++)
        {
            times[i] = MagicCircle.Duration * i / segments;
            var q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Tau * turns * i / segments);
            values[i] = new(q.X, q.Y, q.Z, q.W);
        }
        return new(node, "rotation", "LINEAR", times, values);
    }

    private static GltfTrack Oscillate(int node, string path, int cycles, Func<float, Vector4> sample)
    {
        int segments = 16 * cycles;
        var times = new float[segments + 1]; var values = new Vector4[times.Length];
        for (int i = 0; i <= segments; i++)
        {
            times[i] = MagicCircle.Duration * i / segments;
            values[i] = sample(i == segments ? 0 : MathF.Tau * cycles * i / segments);
        }
        return new(node, path, "LINEAR", times, values);
    }
}
