// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifMaterialFixtures;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Materials;

/// <summary>FO4-MATERIALS R12-R15: literal original RGBA8 default, with independent empty/missing and alpha controls.</summary>
public sealed class Fallout4DefaultDiffuseTests
{
    [Fact]
    public void OriginalDefaultUsesRgbaLinearRatherThanBgraOrEncoded128()
    {
        Assert.Equal(new Vector3(128f / 255f, 0f, 1f), Fallout4MaterialPrecedence.DefaultDiffuseLinear);
        Assert.Equal(new byte[] { 188, 0, 255, 255 }, Fallout4MaterialPrecedence.DefaultDiffusePreviewPixel());
        Assert.NotEqual(new Vector3(1f, 0f, 128f / 255f), Fallout4MaterialPrecedence.DefaultDiffuseLinear);
        Assert.NotEqual((byte)128, Fallout4MaterialPrecedence.DefaultDiffusePreviewPixel()[0]);
    }

    [Fact]
    public void OnlyEmptyResolvedSlotZeroTakesTheDiffuseDefault()
    {
        Assert.True(Surface().UsesDefaultDiffuse);
        Assert.False(Surface(@"textures\missing.dds").UsesDefaultDiffuse);
        var wrongKind = Surface() with { EngineDefaults = [Fallout4EngineTextureDefault.Normal] };
        Assert.False(wrongKind.UsesDefaultDiffuse);
        var file = Assert.IsType<BgsmMaterial>(BgsmMaterial.Parse(NifK6MaterialFiles.Bgsm(
            new NifK6MaterialHeader(), ["", "", "", "", "", "", "", "", ""])));
        var replaced = Fallout4MaterialPrecedence.Resolve(new Fallout4LightingBlockFacts
            { TextureSet = [@"textures\block.dds"] }, file);
        Assert.True(replaced.UsesDefaultDiffuse);
        Assert.Null(replaced.Slot(0));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(0.5f)]
    [InlineData(1f)]
    public void ExportUsesLinearDefaultAndPreservesAuthoredOpacity(float opacity)
    {
        var shape = Shape(opacity);
        Assert.Equal(new Vector4(128f / 255f, 0f, 1f, opacity),
            NpcGlbTintColorEncoder.BuildBaseColor(shape, false));
        Assert.Equal(new Vector4(1f, 1f, 1f, opacity),
            NpcGlbTintColorEncoder.BuildBaseColor(shape, true));
        shape.DiffuseTexturePath = @"textures\not-installed.dds";
        Assert.Equal(new Vector4(1f, 1f, 1f, opacity),
            NpcGlbTintColorEncoder.BuildBaseColor(shape, false));
        shape.DiffuseTexturePath = null;
        shape.Fallout4Material = null;
        Assert.Equal(new Vector4(1f, 1f, 1f, opacity),
            NpcGlbTintColorEncoder.BuildBaseColor(shape, false));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CpuPreviewDrawsVioletWithOrWithoutUvs(bool withUvs)
    {
        var shape = Shape(1f, withUvs);
        var image = Render(shape);
        var visible = Enumerable.Range(0, image.Pixels.Length / 4)
            .Where(i => image.Pixels[i * 4 + 3] == 255).ToArray();
        Assert.NotEmpty(visible);
        Assert.All(visible, i =>
        {
            Assert.Equal((byte)0, image.Pixels[i * 4 + 1]);
            Assert.True(image.Pixels[i * 4] > 0);
            Assert.True(image.Pixels[i * 4 + 2] > image.Pixels[i * 4]);
        });
    }

    [Theory]
    [InlineData(0f, 0, 0)]
    [InlineData(0.5f, 126, 128)]
    [InlineData(1f, 255, 255)]
    public void CpuPreviewKeepsZeroHalfAndFullMaterialOpacity(float opacity, int minAlpha, int maxAlpha)
    {
        var image = Render(Shape(opacity));
        var alpha = Enumerable.Range(0, image.Pixels.Length / 4).Max(i => image.Pixels[i * 4 + 3]);
        Assert.InRange((int)alpha, minAlpha, maxAlpha);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(0.5f)]
    [InlineData(1f)]
    public void ModelReaderUsesLinearDefaultForEmptyBlockSlot(float opacity)
    {
        var shader = new NifK6Lighting { Slots = ["", "", "", "", "", "", "", "", "", ""], Alpha = opacity };
        var source = Assert.IsType<SceneMaterialSource>(MaterialOf(Read(NifK6Fallout4Fixtures.Scene(shader: shader)).Document).Source);
        Assert.Equal(new Vector4(128f / 255f, 0f, 1f, opacity), source.BaseColor);
        var named = shader with { Slots = [@"textures\missing.dds", "", "", "", "", "", "", "", "", ""] };
        var control = Assert.IsType<SceneMaterialSource>(MaterialOf(Read(NifK6Fallout4Fixtures.Scene(shader: named)).Document).Source);
        Assert.Equal(new Vector4(1f, 1f, 1f, opacity), control.BaseColor);
    }

    [Fact]
    public async Task EmptyBgsmSlotReplacesNamedBlockDiffuseWithoutLosingAlpha()
    {
        var bytes = NifK6Fallout4Fixtures.Scene(shader: new NifK6Lighting
            { Name = NifK6MaterialFiles.LightingPath, Alpha = 0.75f });
        var file = NifK6MaterialFiles.Bgsm(new NifK6MaterialHeader { Alpha = 0.25f },
            ["", "", "", "", "", "", "", "", ""]);
        await using var companions = Companions(("materials/k6/shape.bgsm", file));
        var source = Assert.IsType<SceneMaterialSource>(MaterialOf(ReadWith(bytes, companions.ResolveAsync).Document).Source);
        Assert.Equal(new Vector4(128f / 255f, 0f, 1f, 0.25f), source.BaseColor);
        var withoutFile = Assert.IsType<SceneMaterialSource>(MaterialOf(Read(bytes).Document).Source);
        Assert.Equal(new Vector4(1f, 1f, 1f, 0.75f), withoutFile.BaseColor);
    }

    private static Fallout4ResolvedLightingMaterial Surface(string? path = null) =>
        Fallout4MaterialPrecedence.Resolve(new Fallout4LightingBlockFacts { TextureSet = [path] }, null);

    private static RenderableSubmesh Shape(float alpha, bool withUvs = false) => new()
    {
        Positions = [0f, 0f, 0f, 16f, 0f, 0f, 0f, 16f, 0f],
        Triangles = [0, 1, 2],
        UVs = withUvs ? [0f, 0f, 1f, 0f, 0f, 1f] : null,
        IsDoubleSided = true,
        HasAlphaBlend = true,
        SrcBlendMode = 6,
        DstBlendMode = 7,
        MaterialAlpha = alpha,
        Fallout4Material = Surface(),
        SpecularColor = (0f, 0f, 0f)
    };

    private static SpriteResult Render(RenderableSubmesh shape)
    {
        var model = new NifRenderableModel();
        model.Submeshes.Add(shape);
        model.ExpandBounds(shape.Positions);
        return Assert.IsType<SpriteResult>(NifSpriteRenderer.Render(model, fixedSize: 32));
    }
}
