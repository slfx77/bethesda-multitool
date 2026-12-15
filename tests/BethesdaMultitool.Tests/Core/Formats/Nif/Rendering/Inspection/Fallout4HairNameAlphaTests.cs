// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Inspection;

/// <summary>A texture name with "hair" in it decides nothing for a shape with a Fallout 4 lighting block.</summary>
public sealed class Fallout4HairNameAlphaTests
{
    /// <summary>The blend and test of the stored heads: stubble, a hairline, a hair strand.</summary>
    /// <param name="blend">Whether the shape's alpha property blends.</param>
    /// <param name="test">Whether it tests.</param>
    /// <param name="threshold">Its threshold.</param>
    /// <param name="expected">The name of the draw class it must get.</param>
    [Theory]
    [InlineData(true, true, 0, nameof(NifAlphaRenderMode.Blend))]
    [InlineData(true, false, 90, nameof(NifAlphaRenderMode.Blend))]
    [InlineData(false, true, 90, nameof(NifAlphaRenderMode.Cutout))]
    public void AFallout4ShapeBlendsAndTestsAsItSays(bool blend, bool test, byte threshold, string expected)
    {
        var state = NifAlphaClassifier.Classify(Shape(blend, test, threshold, fallout4: true), null);

        Assert.Equal(expected, state.RenderMode.ToString());
        Assert.Equal(blend, state.HasAlphaBlend);
        Assert.Equal(test, state.HasAlphaTest);
        Assert.Equal(threshold, state.AlphaTestThreshold);
    }

    /// <summary>The older games keep the coverage rule for blended hair.</summary>
    [Fact]
    public void TheSameShapeOfAnOlderGameKeepsItsCoverage()
    {
        var state = NifAlphaClassifier.Classify(Shape(blend: true, test: true, 0, fallout4: false), null);
        Assert.Equal(NifAlphaRenderMode.AlphaToCoverage, state.RenderMode);
    }

    private static RenderableSubmesh Shape(bool blend, bool test, byte threshold, bool fallout4) => new()
    {
        Positions = [0, 0, 0, 1, 0, 0, 0, 1, 0],
        Triangles = [0, 1, 2],
        ShapeName = "Beard01",
        DiffuseTexturePath = @"textures\actors\character\hair\hairshaved04_d.dds",
        HasAlphaBlend = blend,
        HasAlphaTest = test,
        AlphaTestThreshold = threshold,
        ShaderMetadata = fallout4
            ? new NifShaderTextureMetadata { Fallout4Lighting = new Fallout4LightingBlockFacts() }
            : null
    };
}
