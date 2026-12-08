using System.Numerics;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Materials;

/// <summary>
///     DESIGN-2 test (l): FalloutHairMaterialPolicy selects the FO3/FNV hair permutation from the shape's own shader
///     block, as BSShaderPPLightingProperty::ClarifyShader does (nif_shader_parity_decompiled_xbox360.txt:1095-1133).
/// </summary>
public sealed class FalloutHairMaterialPolicyTests
{
    [Fact]
    public void Eyebrow_ResolvesItsLayerAndTheSpecularProgram()
    {
        var hair = Assert.NotNull(FalloutHairMaterialPolicy.Resolve(FalloutHairTestData.Nif(),
            FalloutHairTestData.Metadata()));

        Assert.Equal(FalloutHairTestData.Layer, hair.LayerTexturePath);
        Assert.True(hair.Specular);
        Assert.Equal(-8f, FalloutHairMaterialPolicy.ResolveTextureState(hair));
    }

    [Fact]
    public void SpecularBitClear_SelectsSm3002AndAnEmptySlotStaysNull()
    {
        var plain = Assert.NotNull(FalloutHairMaterialPolicy.Resolve(FalloutHairTestData.Nif(),
            FalloutHairTestData.Metadata(FalloutHairTestData.NoSpecularShaderFlags, layer: null)));

        Assert.Null(plain.LayerTexturePath);
        Assert.False(plain.Specular);
        Assert.Equal(-7f, FalloutHairMaterialPolicy.ResolveTextureState(plain));
        Assert.Null(Assert.NotNull(FalloutHairMaterialPolicy.Resolve(FalloutHairTestData.Nif(),
            FalloutHairTestData.Metadata(layer: " "))).LayerTexturePath);
    }

    [Fact]
    public void Lighting30Property_TakesTheSameHairBranch()
    {
        Assert.NotNull(FalloutHairMaterialPolicy.Resolve(FalloutHairTestData.Nif(),
            FalloutHairTestData.Metadata(propertyType: "Lighting30ShaderProperty")));
        Assert.Null(FalloutHairMaterialPolicy.Resolve(FalloutHairTestData.Nif(),
            FalloutHairTestData.Metadata(propertyType: "BSShaderNoLightingProperty")));
        Assert.Null(FalloutHairMaterialPolicy.Resolve(FalloutHairTestData.Nif(), null));
    }

    /// <summary>
    ///     Read facts (DESIGN-2 B2): flags2 bit 1 and flags1 bit 14 set shader type 1 and return before the Hair test
    ///     (nif_shader_parity_decompiled_xbox360.txt:1104-1108).
    /// </summary>
    [Theory]
    [InlineData(FalloutHairTestData.EyebrowShaderFlags, 0x3u)]
    [InlineData(FalloutHairTestData.EyebrowShaderFlags | 0x4000u, FalloutHairTestData.EyebrowShaderFlags2)]
    public void EarlierClarifyShaderExits_ResolveNull(uint shaderFlags, uint shaderFlags2)
    {
        Assert.Null(FalloutHairMaterialPolicy.Resolve(FalloutHairTestData.Nif(),
            FalloutHairTestData.Metadata(shaderFlags, shaderFlags2)));
    }

    /// <summary>
    ///     Checks the H1 STATED ASSUMPTION, not a read fact (DESIGN-2 OPEN 12): a Hair shape that also carries flags1
    ///     bit 11 is excluded, although with the Lighting30 switch cRam832b3703 set that branch builds the same hair
    ///     object (1110-1116); the PC default of the switch is unread.
    /// </summary>
    [Fact]
    public void Bit11WithHair_ResolvesNullUnderTheStatedAssumption()
    {
        Assert.Null(FalloutHairMaterialPolicy.Resolve(FalloutHairTestData.Nif(),
            FalloutHairTestData.Metadata(FalloutHairTestData.EyebrowShaderFlags | 0x800u)));
    }

    /// <summary>The BsVersion gate: an Oblivion-era (11) or Skyrim-era (83) header never resolves FO3/FNV hair.</summary>
    [Theory]
    [InlineData(11u)]
    [InlineData(26u)]
    [InlineData(35u)]
    [InlineData(83u)]
    public void OtherGames_ResolveNull(uint bsVersion)
    {
        Assert.Null(FalloutHairMaterialPolicy.Resolve(FalloutHairTestData.Nif(bsVersion),
            FalloutHairTestData.Metadata()));
    }

    [Fact]
    public void HairCleared_ResolvesNull()
    {
        Assert.Null(FalloutHairMaterialPolicy.Resolve(FalloutHairTestData.Nif(),
            FalloutHairTestData.Metadata(FalloutHairTestData.NonHairShaderFlags)));
    }

    /// <summary>
    ///     The frozen chain holds the material's tag; residency demotes -8 to -7 outside it, so a cached -8 draws as
    ///     SM3002 while the AnisoMap is not resident (DESIGN-2 H3), and every other tag passes unchanged.
    /// </summary>
    [Fact]
    public void AnisoResidency_DemotesOnlyTheSpecularTag()
    {
        Assert.Equal(-7f, FalloutHairMaterialPolicy.ApplyAnisoResidency(-8f, false));
        Assert.Equal(-8f, FalloutHairMaterialPolicy.ApplyAnisoResidency(-8f, true));
        Assert.Equal(-7f, FalloutHairMaterialPolicy.ApplyAnisoResidency(-7f, true));
        Assert.Equal(-7f, FalloutHairMaterialPolicy.ApplyAnisoResidency(-7f, false));
        Assert.Equal(-1f, FalloutHairMaterialPolicy.ApplyAnisoResidency(-1f, false));
        Assert.Equal(-4f, FalloutHairMaterialPolicy.ApplyAnisoResidency(-4f, false));
        Assert.Equal(0.5f, FalloutHairMaterialPolicy.ApplyAnisoResidency(0.5f, false));
    }

    /// <summary>
    ///     DESIGN-2 OPEN 3: the classic specular-LOD fade stands for the SM3003 lobe's LightData[1].w, so a -8 draw
    ///     takes it although NifSpecularPolicy leaves its Specular.w at 0, and a distant one fades below 1. Near
    ///     misses: a -7 draw (SM3002, or SM3003 demoted without its AnisoMap) and a non-hair draw with Specular.w 0
    ///     keep 1.
    /// </summary>
    [Fact]
    public void SpecularTag_TakesTheClassicSpecularLodFade()
    {
        var profile = ClassicSpecularLodProfile.ForGame(BethesdaGame.FalloutNewVegas);
        var hair = new Vector4(0f, 0f, 0f, FalloutHairMaterialPolicy.SpecularTextureState);
        var plain = new Vector4(0f, 0f, 0f, FalloutHairMaterialPolicy.TextureState);
        var ordinary = new Vector4(0f, 0f, 0f, -1f);
        // A radius-10 bound seen from 660 units: a surface distance of 650, halfway through the 500 to 800 fade.
        var camera = new Vector3(660f, 0f, 0f);

        Assert.True(FalloutHairMaterialPolicy.TakesSpecularLodFade(Vector4.Zero, hair));
        Assert.False(FalloutHairMaterialPolicy.TakesSpecularLodFade(Vector4.Zero, plain));
        Assert.False(FalloutHairMaterialPolicy.TakesSpecularLodFade(Vector4.Zero, ordinary));
        Assert.True(FalloutHairMaterialPolicy.TakesSpecularLodFade(new Vector4(1f, 1f, 1f, 38f), ordinary));

        Assert.Equal(0.5f, ClassicSpecularLodFade.Compute(in profile, Vector3.Zero, 10f, Matrix4x4.Identity, camera,
            specularEligible: FalloutHairMaterialPolicy.TakesSpecularLodFade(Vector4.Zero, hair)), 5);
        Assert.Equal(1f, ClassicSpecularLodFade.Compute(in profile, Vector3.Zero, 10f, Matrix4x4.Identity, camera,
            specularEligible: FalloutHairMaterialPolicy.TakesSpecularLodFade(Vector4.Zero, plain)));
    }

    /// <summary>The AnisoMap path Fallout3.exe builds (fo3_decomp2.txt:1624-1625, 1794-1797).</summary>
    [Fact]
    public void AnisoPath_IsTheEffectsTexture()
    {
        Assert.Equal(@"textures\effects\aniso.dds", FalloutHairMaterialPolicy.AnisoTexturePath);
    }

    /// <summary>
    ///     Retail shapes: FNV eyebrowf.nif, eyebrowm.nif and hairmessy03.nif and FO3 eyebrowf.nif carry Hair and Specular
    ///     and resolve their slot-2 _hl LayerMap through extraction.
    /// </summary>
    [Theory]
    [Trait("Category", BucketBTestGuard.Category)]
    [InlineData("Fallout New Vegas", @"meshes\characters\hair\eyebrowf.nif", @"textures\characters\hair\Eyebrow_hl.dds")]
    [InlineData("Fallout New Vegas", @"meshes\characters\hair\eyebrowm.nif", @"textures\characters\hair\Eyebrow_hl.dds")]
    [InlineData("Fallout New Vegas", @"meshes\characters\hair\hairmessy03.nif",
        @"textures\characters\hair\HairMessy03_hl.dds")]
    [InlineData("Fallout 3 goty", @"meshes\characters\hair\eyebrowf.nif", @"textures\characters\hair\Eyebrow_hl.dds")]
    public void RetailHairAndEyebrows_ResolveTheirLayerAndSpecular(string game, string meshPath, string layer)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var bsaPath = RealAssetPaths.SteamGameFile(game, @"Data\Fallout - Meshes.bsa");
        Assert.SkipWhen(bsaPath is null, RealAssetPaths.SkipMessage(game + " Fallout - Meshes.bsa"));

        using var extractor = new BsaExtractor(bsaPath);
        var file = extractor.Archive.FindFile(meshPath);
        Assert.NotNull(file);
        var data = extractor.ExtractFile(file);
        var nif = NifParser.Parse(data);
        Assert.NotNull(nif);
        var model = NifGeometryExtractor.Extract(data, nif, skipSkinning: true);
        Assert.NotNull(model);

        var shapes = model.Submeshes
            .Where(static sub => sub.ShaderMetadata?.PropertyType == "BSShaderPPLightingProperty")
            .ToArray();
        Assert.NotEmpty(shapes);
        Assert.All(shapes, sub =>
        {
            Assert.Equal(0x40000u, sub.ShaderMetadata!.ShaderFlags!.Value & 0x40000u);
            var hair = Assert.NotNull(sub.FalloutHair);
            Assert.Equal(layer, hair.LayerTexturePath, ignoreCase: true);
            Assert.True(hair.Specular);
            Assert.Equal(hair, FalloutHairMaterialPolicy.Resolve(nif, sub.ShaderMetadata));
        });
    }
}
