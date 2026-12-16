using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Inspection;

/// <summary>Which Fallout 4 surfaces use the alpha of their corners as opacity.</summary>
public sealed class Fallout4CornerAlphaTests
{
    /// <summary>The first flag word of the beard of a companion: no Vertex_Alpha bit, though the mesh stores a fade.</summary>
    private const uint BeardFlags1 = 0x8C440003u;

    private const uint VertexAlphaFlag1 = 0x8u;
    private const uint TreeAnimationFlag2 = 1u << 29;

    [Theory]
    [InlineData(BeardFlags1)]
    [InlineData(BeardFlags1 | VertexAlphaFlag1)]
    [InlineData(0u)]
    public void Fallout4UsesTheCornerAlphaWhateverTheFlagSays(uint flags1)
    {
        Assert.True(NifVertexColorPolicy.UsesAlphaForOpacity(Surface(flags1, 0x002000A1u, null)));
        Assert.True(NifVertexColorPolicy.UsesAlphaForOpacity(
            Surface(flags1, 0x002000A1u, @"Materials\Actors\Character\FacialHair\Beard_1bit.BGSM")));
    }

    [Fact]
    public void Fallout4TreesKeepTheirCornerAlphaForTheWind()
    {
        Assert.False(NifVertexColorPolicy.UsesAlphaForOpacity(Surface(VertexAlphaFlag1, TreeAnimationFlag2, null)));
        Assert.False(NifVertexColorPolicy.UsesAlphaForOpacity(Surface(VertexAlphaFlag1, 0u, null), true));
    }

    [Theory]
    [InlineData(@"Materials\Landscape\Grass\ForestGrass01.BGSM")]
    [InlineData("materials/landscape/grass/beachgrass01.bgsm")]
    [InlineData(@"C:\Projects\Fallout4\Build\PC\Data\materials\Landscape\Grass\DriedGrass01.BGSM")]
    public void Fallout4PlacedGrassIsNotFadedByItsCorners(string material)
    {
        Assert.False(NifVertexColorPolicy.UsesAlphaForOpacity(Surface(0x80400201u, 0x31u, material)));
        Assert.False(NifVertexColorPolicy.UsesAlphaForOpacity(Surface(0x80400209u, 0x31u, material)));
    }

    [Fact]
    public void Fallout4LichenOnARockFadesThoughItsMaterialLiesAmongTheGrass()
    {
        Assert.True(NifVertexColorPolicy.UsesAlphaForOpacity(
            Surface(0x8C400201u, 0x21u, @"Materials\Landscape\Grass\Lichen_NF01.BGSM")));
    }

    [Fact]
    public void OtherGamesFollowTheFlag()
    {
        Assert.False(NifVertexColorPolicy.UsesAlphaForOpacity(new NifShaderTextureMetadata
        {
            PropertyType = "BSLightingShaderProperty",
            ShaderFlags = BeardFlags1
        }));
        Assert.True(NifVertexColorPolicy.UsesAlphaForOpacity(new NifShaderTextureMetadata
        {
            PropertyType = "BSLightingShaderProperty",
            ShaderFlags = BeardFlags1 | VertexAlphaFlag1
        }));
    }

    private static NifShaderTextureMetadata Surface(uint flags1, uint flags2, string? material)
    {
        return new NifShaderTextureMetadata
        {
            PropertyType = "BSLightingShaderProperty",
            ShaderFlags = flags1,
            ShaderFlags2 = flags2,
            Fallout4Lighting = new Fallout4LightingBlockFacts
            {
                MaterialName = material,
                Flags1 = flags1,
                Flags2 = flags2
            }
        };
    }
}
