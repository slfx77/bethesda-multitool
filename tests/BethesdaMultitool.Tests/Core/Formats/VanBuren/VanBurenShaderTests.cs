using BethesdaMultitool.Core.Formats.VanBuren;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.VanBuren;

/// <summary>
///     What a level's shader names say about its light map, over every name the build's scenes and models use. The rows
///     are those of F3.exe's own table, read there on December 15, 2026.
/// </summary>
public sealed class VanBurenShaderTests
{
    /// <summary>
    ///     <c>_LM</c> multiplies by the light map, <c>SK_</c> leaves the vertex color out and <c>_2X</c> doubles.
    ///     ⚠ Near misses: <c>BASE_LM</c> has a light map and still takes the vertex color, and <c>BASE_LM_2X</c>
    ///     doubles in both of its stages.
    /// </summary>
    [Theory]
    [InlineData("BASE_2X", false, false, 2)]
    [InlineData("BASE_VERTEX_ALPHA_2X", false, false, 2)]
    [InlineData("BASE_LM", true, false, 1)]
    [InlineData("BASE_LM_2X", true, false, 4)]
    [InlineData("BASE_LM_VERTEX_ALPHA_2X", true, false, 4)]
    [InlineData("SK_BASE_LM_2X", true, true, 2)]
    [InlineData("SK_BASE_LM_VERTEX_ALPHA_2X", true, true, 2)]
    [InlineData("SK_BASE_LM_IMAGE_VERTEX_ALPHA_2X", true, true, 2)]
    [InlineData("NO_TEXTURE", false, false, 1)]
    [InlineData("INVISIBLE", false, false, 1)]
    public void Of_ReadsTheLightMapFromTheName(string name, bool lightMapped, bool bakedAlone, int scale)
    {
        var shader = VanBurenShader.Of(name);

        Assert.Equal((lightMapped, bakedAlone, scale), (shader.LightMapped, shader.BakedAlone, shader.Scale));
        Assert.Equal(name != "INVISIBLE", shader.Drawn);
    }
}
