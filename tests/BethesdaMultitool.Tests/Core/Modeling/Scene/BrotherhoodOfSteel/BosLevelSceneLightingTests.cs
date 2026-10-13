using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneTestSupport;
using Lit = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneLightingFixture;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The S11 world vertex lighting in the scene reader (V-LIGHT 2026-10-12/13) on the synthetic level of
///     <see cref="BosLevelSceneLightingFixture" />: the lit element's truecolor bake at texel centers, the constant
///     element's palette bake (above 0x80 too), the untextured element's vertex colors, the lighting rows and diagnostics,
///     the inspection read and DOCKS_1's start-up light. Every expected value is computed here from the GS arithmetic over
///     the fixture's palette and the reports' formula, never read back from the code under test.
/// </summary>
public sealed class BosLevelSceneLightingTests
{
    /// <summary>The unlit color: B (60, 40, 30) + A (20, 20, 10), Af 0x80.</summary>
    private static readonly int[] Unlit = [80, 60, 40, 128];

    /// <summary>Pool vertex 0 of the elements at the origin: the unlit color + the lamp's (100, 50, 25, 8) at attenuation 1.</summary>
    private static readonly int[] Lamp = [180, 110, 65, 136];

    private static readonly int[] UnlitRow = [80, 60, 40, 128];

    private static readonly int[] AmbientRow = [Lit.AmbientRed, Lit.AmbientGreen, Lit.AmbientBlue];

    /// <summary>
    ///     ⚑ The lit plain element draws a TRUECOLOR image: texel (x, y) takes, at its center (x + 0.5, y + 0.5) in texel
    ///     units, the mix of its triangle's corner colors (pool vertex 0 lit (180, 110, 65, 136), the others (80, 60, 40, 128)),
    ///     rounded to nearest; then its palette entry modulated, min(255, (Ct x Cf) >> 7), and darkened by As = (At x Af)
    ///     >> 7 with that texel's own Af; RGB, opaque, the source and PNG declaring Opaque.
    ///     ⛔ Control: the unlit element's palette bake of the same texture differs from it.
    /// </summary>
    [Fact]
    public void LitElement_BakesItsInterpolatedColorsAtTexelCenters()
    {
        var codec = new BakeSpy();
        var document = Read(Lit.Files(), Lit.DataFilePath, codec: codec).Document;

        var (pixels, alpha, width, height) = Assert.Single(codec.Truecolor);
        Assert.False(alpha);
        Assert.Equal((16, 16), (width, height));
        var expected = new byte[16 * 16 * 3];
        for (var i = 0; i < 256; i++)
        {
            var color = TexelColor(i % 16 + 0.5, i / 16 + 0.5);
            var (r, g, b) = Plain(i, color);
            (expected[3 * i], expected[3 * i + 1], expected[3 * i + 2]) = ((byte)r, (byte)g, (byte)b);
        }

        Assert.Equal(expected, pixels);
        var image = document.Images[MaterialOf(document, "element:0").Texture!.Value.ImageIndex].Source!;
        Assert.Equal(SceneTextureChannels.Rgb, image.Derivation!.Descriptor!.Channels);
        Assert.Equal(SceneAlphaMeaning.Opaque, image.Derivation.Descriptor.AlphaMeaning);
        Assert.Contains("\"lightBake\":\"texels\"", image.Derivation.DetailsJson, StringComparison.Ordinal);

        // ⛔ Control: the far element's palette bake of the unlit color, read through texel i's entry.
        var unlit = new byte[16 * 16 * 3];
        for (var i = 0; i < 256; i++)
        {
            var (r, g, b) = Plain(i, Unlit);
            (unlit[3 * i], unlit[3 * i + 1], unlit[3 * i + 2]) = ((byte)r, (byte)g, (byte)b);
        }

        Assert.NotEqual(unlit, pixels);
    }

    /// <summary>
    ///     ⚑ The element no light reaches keeps an INDEXED PNG whose PLTE is every logical entry modulated by its one color
    ///     (80, 60, 40) and darkened at Af 0x80. Under a vertex color above 0x80 (B (180, 140, 120): Cf (200, 160, 130)) the
    ///     same entry brightens before it darkens: logical entry 10's G is min(255, 245 x 160 >> 7) = 255 darkened by As 10
    ///     to 235.
    ///     ⛔ Control: S10's palette, darkened without the vertex color, holds 225 there.
    /// </summary>
    [Fact]
    public void ConstantElement_BakesItsOneColorIntoThePalette()
    {
        var codec = new BakeSpy();
        Read(Lit.Files(), Lit.DataFilePath, codec: codec);
        Assert.Equal(Palette(Unlit), Assert.Single(codec.Indexed).Rgb);

        var bright = new BakeSpy();
        Read(Lit.Files(red: 180, green: 140, blue: 120), Lit.DataFilePath, codec: bright);
        var rgb = Assert.Single(bright.Indexed).Rgb;
        int[] cf = [200, 160, 130, 128];
        Assert.Equal(Palette(cf), rgb);
        var entry = Logical(10);
        Assert.Equal(235, rgb[3 * entry + 1]);

        // ⛔ Control: S10's darkening of the stored colors.
        Assert.Equal(225, BosWorldAlpha.DarkenedRgb(Stored(), BosPlatform.Ps2, 0x80)[3 * entry + 1]);
    }

    /// <summary>
    ///     ⚑ The untextured element carries a white texel modulated by each pool vertex's Cf as linear COLOR_0: its vertex at
    ///     the origin (pool 0, lit) is the sRGB bytes (255, 219, 129), the others (159, 119, 79), converted to linear.
    ///     ⛔ Control: the textured elements keep white vertex colors (their colors are in their images).
    /// </summary>
    [Fact]
    public void UntexturedElement_CarriesItsColorsAsVertexColors()
    {
        var document = Read(Lit.Files(), Lit.DataFilePath).Document;
        var vertices = Primitive(document, "element:2").Vertices;

        Assert.Equal(4, vertices.Count);
        foreach (var vertex in vertices)
        {
            var expected = vertex.Position == Vector3.Zero ? Linear(255, 219, 129) : Linear(159, 119, 79);
            Assert.Equal(expected.X, vertex.Color.X, 6);
            Assert.Equal(expected.Y, vertex.Color.Y, 6);
            Assert.Equal(expected.Z, vertex.Color.Z, 6);
            Assert.Equal(1f, vertex.Color.W);
        }

        // ⛔ Control.
        Assert.All(Primitive(document, "element:0").Vertices, static v => Assert.Equal(Vector4.One, v.Color));
    }

    /// <summary>
    ///     ⚑ The lighting rows: one light (the lamp, grid index 0, Kept) at the origin; B (60, 40, 30, 0x80), A (20, 20, 10),
    ///     unlit (80, 60, 40, 128); census 3 elements, 12 pool vertices, 2 lit (pool 0 of the two elements at the origin),
    ///     2 elements listing a light, 1 constant; the element rows give the lit element candidates [0], slots [0, -, -],
    ///     bake Texels, the far one its color and bake Palette, the untextured one bake VertexColors. The diagnostics name
    ///     the rule, the census and the bake.
    ///     ⛔ Control: the far element lists no light.
    /// </summary>
    [Fact]
    public void Rows_StateTheLightsTheCensusAndTheBakes()
    {
        var document = Read(Lit.Files(), Lit.DataFilePath).Document;
        var row = Row(document, BosLevelSceneLightingNativeState.LightingKind);

        var light = Assert.Single(row["lights"]!.AsArray())!.AsArray();
        Assert.Equal((0, "Kept"), (light[1]!.GetValue<int>(), light[21]!.GetValue<string>()));
        Assert.Equal(UnlitRow, Ints(row["unlit"]!));
        Assert.Equal(AmbientRow, Ints(row["ambient"]!));
        var census = row["census"]!;
        Assert.Equal((3, 12L, 2L, 2, 1), (census["elements"]!.GetValue<int>(), census["poolVertices"]!.GetValue<long>(),
            census["litVertices"]!.GetValue<long>(), census["candidateElements"]!.GetValue<int>(),
            census["constantElements"]!.GetValue<int>()));
        var elements = Row(document, BosLevelSceneLightingNativeState.LightingElementsKind)["elements"]!.AsArray();
        var lit = elements[Lit.LitElement]!.AsArray();
        Assert.Equal(0, Assert.Single(lit[2]!.AsArray())!.GetValue<int>());
        Assert.Equal(0, lit[3]!.AsArray()[0]!.GetValue<int>());
        Assert.Null(lit[3]!.AsArray()[1]);
        Assert.Equal((4, 1, "Texels"), (lit[4]!.GetValue<int>(), lit[5]!.GetValue<int>(), lit[12]!.GetValue<string>()));
        var far = elements[Lit.FarElement]!.AsArray();
        Assert.Equal(("Palette", true), (far[12]!.GetValue<string>(), far[8]!.GetValue<bool>()));
        Assert.Equal(UnlitRow, Ints(far[9]!));
        Assert.Equal("VertexColors", elements[Lit.UntexturedElement]![12]!.GetValue<string>());
        var lighting = Diagnostic(document, BosLevelSceneDiagnostics.Lighting);
        Assert.StartsWith("Vertex lighting (" + BosLevelSceneFormat.VertexLightRuleId + ")", lighting,
            StringComparison.Ordinal);
        Assert.Contains("2 of 12 pool vertices lit in 2 of 3 element(s)", lighting, StringComparison.Ordinal);
        var bake = Diagnostic(document, BosLevelSceneDiagnostics.LightBake);
        Assert.Contains("1 textured element(s) of one vertex color", bake, StringComparison.Ordinal);
        Assert.Contains("1 lit element(s)", bake, StringComparison.Ordinal);
        Assert.Contains("1 untextured element(s)", bake, StringComparison.Ordinal);

        // ⛔ Control.
        Assert.Empty(far[2]!.AsArray());
    }

    /// <summary>
    ///     ⚑ An inspection read lights the same elements and binds the same images and materials without a pixel: the lit
    ///     element's image names its truecolor bake and carries no payload.
    ///     ⛔ Control: the conversion read's image carries the PNG.
    /// </summary>
    [Fact]
    public void Inspection_LightsWithoutBaking()
    {
        var inspection = Read(Lit.Files(), Lit.DataFilePath, ModelReadPurpose.Inspection).Document;
        var conversion = Read(Lit.Files(), Lit.DataFilePath).Document;

        Assert.Equal(conversion.Materials.Select(static m => (m.Name, m.Texture?.ImageIndex)),
            inspection.Materials.Select(static m => (m.Name, m.Texture?.ImageIndex)));
        var image = inspection.Images[MaterialOf(inspection, "element:0").Texture!.Value.ImageIndex].Source!;
        Assert.Null(image.Derivation!.Payload);
        Assert.Contains("\"lightBake\":\"texels\"", image.Derivation.DetailsJson, StringComparison.Ordinal);
        Assert.Equal(2L, Row(inspection, BosLevelSceneLightingNativeState.LightingKind)["census"]!["litVertices"]!
            .GetValue<long>());

        // ⛔ Control.
        var converted = conversion.Images[MaterialOf(conversion, "element:0").Texture!.Value.ImageIndex].Source!;
        Assert.NotNull(converted.Derivation!.Payload);
    }

    /// <summary>
    ///     ⚑ Under the long name DOCKS_1 the start-up light LIGHT_orange_large is constructed after the placements at (2343,
    ///     1254) and the ground there + 20 (this world has no ground, which the engine answers 0.0): z 20, kept, last.
    ///     ⛔ Control: the ordinary long name constructs only the lamp.
    /// </summary>
    [Fact]
    public void Docks1_ConstructsItsStartUpLight()
    {
        var row = Row(Read(Lit.Files("DOCKS_1"), Lit.DataFilePath).Document, BosLevelSceneLightingNativeState.LightingKind);

        var lights = row["lights"]!.AsArray();
        Assert.Equal(2, lights.Count);
        var start = lights[1]!.AsArray();
        Assert.True(start[6]!.GetValue<bool>());
        Assert.Equal((2343f, 1254f, 20f), (start[9]![0]!.GetValue<float>(), start[9]![1]!.GetValue<float>(),
            start[9]![2]!.GetValue<float>()));
        Assert.Equal("Kept", start[21]!.GetValue<string>());
        Assert.Equal(0f, row["startLight"]!["ground"]!.GetValue<float>());

        // ⛔ Control.
        Assert.Single(Row(Read(Lit.Files(), Lit.DataFilePath).Document, BosLevelSceneLightingNativeState.LightingKind)
            ["lights"]!.AsArray());
    }

    /// <summary>The color at a texel center (u, v) of the lit quad: triangle (0, 1, 2) for u + v &lt;= 16 mixes pool 0 by 1 - (u + v) / 16.</summary>
    private static int[] TexelColor(double u, double v)
    {
        var weight = Math.Max(0, 1 - (u + v) / 16);
        var color = new int[4];
        for (var c = 0; c < 4; c++)
        {
            color[c] = (int)Math.Floor(weight * Lamp[c] + (1 - weight) * Unlit[c] + 0.5);
        }

        return color;
    }

    /// <summary>Texel i's entry modulated by <paramref name="color" /> and darkened by its alpha (the plain rule).</summary>
    private static (int R, int G, int B) Plain(int texel, int[] color)
    {
        var stored = Swap34(texel);
        int[] channels = [stored, 255 - stored, stored ^ 0x5A];
        var alpha = Math.Min(255, (BosLevelSceneAlphaFixture.StoredAlpha(stored) * color[3]) >> 7);
        var result = new int[3];
        for (var c = 0; c < 3; c++)
        {
            var modulated = Math.Min(255, (channels[c] * color[c]) >> 7);
            result[c] = Math.Clamp(modulated + (int)Math.Floor(-modulated * alpha / 128.0), 0, 255);
        }

        return (result[0], result[1], result[2]);
    }

    /// <summary>Every logical entry under the plain rule with one color: the expected PLTE.</summary>
    private static byte[] Palette(int[] color)
    {
        var rgb = new byte[768];
        for (var i = 0; i < 256; i++)
        {
            var (r, g, b) = Plain(i, color);
            (rgb[3 * i], rgb[3 * i + 1], rgb[3 * i + 2]) = ((byte)r, (byte)g, (byte)b);
        }

        return rgb;
    }

    /// <summary>The fixture palette's stored colors in logical order, packed.</summary>
    private static uint[] Stored()
    {
        var colors = new uint[256];
        for (var i = 0; i < 256; i++)
        {
            var s = Swap34(i);
            colors[i] = (uint)(s | ((255 - s) << 8) | ((s ^ 0x5A) << 16) | (BosLevelSceneAlphaFixture.StoredAlpha(s) << 24));
        }

        return colors;
    }

    /// <summary>The logical index whose stored entry is <paramref name="stored" /> (the swap is its own inverse).</summary>
    private static int Logical(int stored)
    {
        return Swap34(stored);
    }

    private static int Swap34(int index)
    {
        return (index & ~0x18) | ((index & 0x08) << 1) | ((index & 0x10) >> 1);
    }

    /// <summary>sRGB bytes as linear values (the IEC 61966-2-1 transfer).</summary>
    private static Vector3 Linear(int r, int g, int b)
    {
        static float Channel(int value)
        {
            var c = value / 255d;
            return (float)(c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4));
        }

        return new Vector3(Channel(r), Channel(g), Channel(b));
    }

    private static int[] Ints(JsonNode node)
    {
        return node.AsArray().Select(static value => value!.GetValue<int>()).ToArray();
    }

    private static SceneMaterial MaterialOf(ModelDocument document, string node)
    {
        return document.Materials[Primitive(document, node).MaterialIndex!.Value];
    }

    private static ScenePrimitive Primitive(ModelDocument document, string node)
    {
        return document.Meshes[Node(document, node).MeshIndex!.Value].Primitives[0];
    }

    /// <summary>The production codec, recording each indexed PNG's PLTE and each truecolor PNG's pixels in call order.</summary>
    private sealed class BakeSpy : IBosLevelSceneTextureCodec
    {
        public List<(byte[] Rgb, byte[] Transparency)> Indexed { get; } = [];

        public List<(byte[] Pixels, bool Alpha, int Width, int Height)> Truecolor { get; } = [];

        public bool TryDecodeWorldTexture(BosWorldTextureChunk chunk, BosWorldTextureDescriptor descriptor,
            out BosWorldTextureImage image, out string error)
        {
            return BosLevelSceneTextureCodec.Instance.TryDecodeWorldTexture(chunk, descriptor, out image, out error);
        }

        public bool TryDecodeTexture(byte[] section, string name, out BosTexture texture, out string error)
        {
            return BosLevelSceneTextureCodec.Instance.TryDecodeTexture(section, name, out texture, out error);
        }

        public bool TryDecodeXboxTexture(byte[] section, string name, out BosXboxTexture texture, out string error)
        {
            return BosLevelSceneTextureCodec.Instance.TryDecodeXboxTexture(section, name, out texture, out error);
        }

        public byte[] EncodeIndexedPng(int width, int height, byte[] indices, byte[] paletteRgb, byte[] transparency)
        {
            if (width == 16 && height == 16 && paletteRgb.Length == 768 && indices.Length == 256 &&
                indices.Select(static (index, at) => index == at).All(static same => same))
            {
                Indexed.Add((paletteRgb, transparency));
            }

            return BosLevelSceneTextureCodec.Instance.EncodeIndexedPng(width, height, indices, paletteRgb, transparency);
        }

        public byte[] EncodeTruecolorPng(int width, int height, byte[] pixels, bool alpha)
        {
            Truecolor.Add((pixels, alpha, width, height));
            return BosLevelSceneTextureCodec.Instance.EncodeTruecolorPng(width, height, pixels, alpha);
        }
    }
}
