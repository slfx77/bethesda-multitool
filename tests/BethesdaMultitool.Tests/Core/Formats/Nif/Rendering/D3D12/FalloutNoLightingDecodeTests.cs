using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     The decoded submesh carries the FO3/FNV <c>BSShaderNoLightingProperty</c> identity the world renderer keys the
///     per-family fog toggles on (FNV-SKYFX, ClassicFogRule). It comes from the shape's shader metadata, which the
///     extractor sets on every NIF shape and the cloner copies, never from the emissive route: an animated emissive
///     controller and TES4 lighting mode 0 also set IsEmissive (review D7).
/// </summary>
public sealed class FalloutNoLightingDecodeTests
{
    [Theory]
    [InlineData("BSShaderNoLightingProperty", true, true)]
    [InlineData("BSShaderNoLightingProperty", false, true)]
    [InlineData("BSShaderPPLightingProperty", true, false)] // an emissive-controller shape: emissive, not NoLighting
    [InlineData("BSShaderPPLightingProperty", false, false)]
    [InlineData("BSEffectShaderProperty", true, false)]
    public void Decode_CarriesThePropertyIdentityNotTheEmissiveRoute(
        string propertyType, bool isEmissive, bool expected)
    {
        var source = CreateSource(new NifShaderTextureMetadata { PropertyType = propertyType }, isEmissive);

        var decoded = ReferenceSubmeshDecoder12.Decode(source,
            new ReferenceSubmeshDecodeOptions12(source.DiffuseTexturePath, source.NormalMapTexturePath));

        Assert.Equal(expected, decoded.IsNoLightingShader);
        // Near miss: deriving the family from IsEmissive misfiles the emissive PPLighting shape.
        if (isEmissive && !expected)
        {
            Assert.NotEqual(decoded.IsEmissive, decoded.IsNoLightingShader);
        }
    }

    [Fact]
    public void Decode_WithoutShaderMetadata_IsNotNoLighting()
    {
        var source = CreateSource(null, isEmissive: true);

        var decoded = ReferenceSubmeshDecoder12.Decode(source,
            new ReferenceSubmeshDecodeOptions12(source.DiffuseTexturePath, source.NormalMapTexturePath));

        Assert.False(decoded.IsNoLightingShader);
    }

    [Fact]
    public void DeepClone_KeepsTheIdentityThroughTheShaderMetadata()
    {
        var source = CreateSource(new NifShaderTextureMetadata { PropertyType = "BSShaderNoLightingProperty" }, false);

        var decoded = ReferenceSubmeshDecoder12.Decode(RenderableSubmeshCloner.DeepClone(source),
            new ReferenceSubmeshDecodeOptions12(source.DiffuseTexturePath, source.NormalMapTexturePath));

        Assert.True(decoded.IsNoLightingShader);
    }

    private static RenderableSubmesh CreateSource(NifShaderTextureMetadata? metadata, bool isEmissive)
    {
        return new RenderableSubmesh
        {
            ShapeName = "part",
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
            Triangles = [0, 1, 2],
            Normals = [0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f],
            UVs = [0f, 0f, 1f, 0f, 0f, 1f],
            DiffuseTexturePath = "textures/test.dds",
            ShaderMetadata = metadata,
            IsEmissive = isEmissive,
            HasAlphaBlend = true,
            SrcBlendMode = 6,
            DstBlendMode = 0,
            MaterialAlpha = 1f
        };
    }
}
