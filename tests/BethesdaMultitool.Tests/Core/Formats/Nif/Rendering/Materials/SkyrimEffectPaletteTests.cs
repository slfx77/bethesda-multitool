// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Materials;

/// <summary>Skyrim's effect surfaces keep a gray picture and take their colors, their opacity or both from a strip.</summary>
public sealed class SkyrimEffectPaletteTests
{
    private const string Strip = @"textures\effects\gradients\fire.dds";

    /// <summary>The strip replaces the color only with its flag set; the red of the base color is then the row and only the scale tints.</summary>
    /// <param name="flags">Shader Flags 1.</param>
    /// <param name="use">What the strip gives.</param>
    /// <param name="row">The expected row.</param>
    /// <param name="tint">The expected red tint.</param>
    [Theory]
    [InlineData(1u << 4, (int)EffectPaletteUse.Color, 0.5f, 2f)]
    [InlineData(1u << 5, (int)EffectPaletteUse.Opacity, 0.5f, 1f)]
    [InlineData(3u << 4, (int)(EffectPaletteUse.Color | EffectPaletteUse.Opacity), 0.5f, 2f)]
    public void TheStripReachesTheMesh(uint flags, int use, float row, float tint)
    {
        var mesh = Extract(new NifK4Effect { Flags1 = flags, GreyscaleTexture = Strip });
        Assert.Equal((Strip, (EffectPaletteUse)use), (mesh.GradientMapTexturePath, mesh.GradientMapUse));
        Assert.Equal((row, tint), (mesh.GradientMapV, mesh.EffectTint.R));
        var decoded = ReferenceSubmeshDecoder12.Decode(mesh, new ReferenceSubmeshDecodeOptions12(NifK4Effect.SourcePath, null));
        Assert.Equal((Strip, (EffectPaletteUse)use), (decoded.GradientMapTexturePath, decoded.GradientMapUse));
    }

    /// <summary>A strip without a flag, and a flag without a strip, leave the plain color rule.</summary>
    /// <param name="flags">Shader Flags 1.</param>
    /// <param name="strip">The stored strip path.</param>
    [Theory]
    [InlineData(0u, Strip)]
    [InlineData(3u << 4, "")]
    public void WithoutFlagOrStripTheBaseColorTints(uint flags, string strip)
    {
        var mesh = Extract(new NifK4Effect { Flags1 = flags, GreyscaleTexture = strip });
        Assert.Null(mesh.GradientMapTexturePath);
        Assert.Equal((1f, 0.5f, 2f), mesh.EffectTint);
    }

    /// <summary>An actor's part is read on another way and gets the same values, and its stored texture offset and scale.</summary>
    [Fact]
    public void AnActorsPartGetsTheSameValues()
    {
        var effect = new NifK4Effect
        {
            Flags1 = 7u << 4,
            GreyscaleTexture = Strip,
            UvOffset = (0.5f, 0f),
            UvScale = (2f, 1f)
        };
        var bytes = NifK5SkyrimSeFixtures.EffectScene(effect);
        var part = new RenderableSubmesh
        {
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
            Triangles = [0, 1, 2],
            UVs = [0f, 0f, 1f, 0f, 0f, 1f],
            ShaderMetadata = NifTextureResolver.ReadShaderMetadata(bytes, Assert.IsType<NifInfo>(NifParser.Parse(bytes)),
                [NifK5SkyrimSeFixtures.ShaderBlock])
        };
        SkyrimEffectLook.Apply(part);
        var placed = Extract(effect);
        Assert.Equal((placed.EffectTint, placed.MaterialAlpha, placed.EffectFalloff),
            (part.EffectTint, part.MaterialAlpha, part.EffectFalloff));
        Assert.NotNull(part.EffectFalloff);
        Assert.Equal((placed.GradientMapTexturePath, placed.GradientMapUse, placed.GradientMapV),
            (part.GradientMapTexturePath, part.GradientMapUse, part.GradientMapV));
        Assert.Equal([0.5f, 0f, 2.5f, 0f, 0.5f, 1f], part.UVs);
    }

    private static RenderableSubmesh Extract(NifK4Effect effect)
    {
        var bytes = NifK5SkyrimSeFixtures.EffectScene(effect);
        var model = NifGeometryExtractor.Extract(bytes, Assert.IsType<NifInfo>(NifParser.Parse(bytes)));
        return Assert.Single(Assert.IsType<NifRenderableModel>(model).Submeshes);
    }
}
