using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Materials;

/// <summary>
///     FO4-MATERIALS per-shape pins on the installed Fallout 4 archives (Bucket B), through the renderer's own route:
///     NifGeometryExtractor with a NifTextureResolver over Fallout4 - Materials.ba2. The values were reproduced on the
///     retail files by the design review (TestOutput/re-wave-20261029-newgen/FO4-MATERIALS/review/design/pins_r.py).
///     No master is loaded: the archives are read one NIF at a time.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class Fallout4MaterialPrecedenceRetailTests
{
    private static readonly string? DefaultDataDirectory =
        RealAssetPaths.SteamGameDirectory("Fallout 4", @"Data");

    /// <summary>
    ///     Mesh A (MetalRoof01.BGSM): the block clears the Specular bit (flags1 0x80400000) while the material turns it
    ///     on, so the shape draws specular with scale 1.1, smoothness 0.6, its roof _s map and the material's
    ///     environment at scale 0.5 with its own cube. Near miss: HEAD's NifSpecularPolicy keyed on the block bit and
    ///     drew no highlight.
    /// </summary>
    [Fact]
    public void MeshA_SpecularSwitchComesFromTheMaterial()
    {
        var shape = ExtractShape(@"meshes\architecture\buildings\bldgbrick2story1x2coma.nif", "MetalRoof01.BGSM");
        var resolved = Assert.IsType<Fallout4ResolvedLightingMaterial>(shape.Fallout4Material);

        Assert.Equal(0x80400000u, shape.ShaderMetadata!.ShaderFlags);
        Assert.Equal(0u, shape.ShaderMetadata!.ShaderFlags!.Value & 1u);
        Assert.True(resolved.SpecularEnabled);
        Assert.Equal(1.1f, resolved.SpecularScale, 5);
        Assert.Equal(0.6f, resolved.Smoothness, 5);
        Assert.Equal(0f, resolved.Backlight);
        Assert.True(resolved.EnvironmentEnabled);
        Assert.Equal(0.5f, resolved.EnvironmentScale, 5);
        Assert.Equal(@"shared\cubemaps\mipblur_defaultoutside1.dds", Norm(resolved.EnvironmentCubePath));
        Assert.Equal(@"architecture\buildings\roofmetal01_s.dds", Norm(shape.SpecularMapTexturePath));
    }

    /// <summary>
    ///     Mesh B (WoodPlywood01.BGSM): the material's whole set wins (FlatFlat_n and ResRoofPlywood01_s), environment
    ///     off. Near miss (block wins, design review FM-17): the block's own Default_n.dds and resroofplywood01_d_s.dds.
    ///     HEAD already took these two .bgsm slots, so this pin separates the read rule from block-wins, not from HEAD.
    /// </summary>
    [Fact]
    public void MeshB_TheMaterialsSetReplacesTheBlocks()
    {
        var shape = ExtractShape(@"meshes\architecture\buildings\housekit\housekgrndaddondeckkroofcor01.nif",
            "WoodPlywood01.BGSM");
        var resolved = Assert.IsType<Fallout4ResolvedLightingMaterial>(shape.Fallout4Material);
        var block = Assert.IsType<Fallout4LightingBlockFacts>(shape.ShaderMetadata!.Fallout4Lighting);

        Assert.Equal(@"shared\flatflat_n.dds", Norm(shape.NormalMapTexturePath));
        Assert.Equal(@"architecture\buildings\resroofplywood01_s.dds", Norm(shape.SpecularMapTexturePath));
        Assert.False(resolved.EnvironmentEnabled);
        Assert.Null(shape.EnvironmentMapTexturePath);
        Assert.EndsWith("default_n.dds", Norm(block.TextureSet[1]), StringComparison.Ordinal);
        Assert.EndsWith("resroofplywood01_d_s.dds", Norm(block.TextureSet[7]), StringComparison.Ordinal);
    }

    /// <summary>
    ///     treeblasted01 (mapleatlas01.bgsm) enables environment mapping with an empty string 4: the cube is
    ///     Fallout4.exe's EyeCubeMap.dds (C14 correction K3; design D5). Near miss: BMT's earlier mipblur default.
    /// </summary>
    [Fact]
    public void EmptyEnvironmentSlotTakesTheEyeCube()
    {
        var shape = ExtractShape(@"meshes\landscape\trees\treeblasted01.nif", "mapleatlas01.bgsm");

        Assert.Equal(@"shared\cubemaps\eyecubemap.dds", Norm(shape.EnvironmentMapTexturePath));
        Assert.Equal(Fallout4EngineTextureDefault.EyeCube, shape.Fallout4Material!.EngineDefaults[4]);
    }

    /// <summary>
    ///     hwsinglestr01 (concreteroadhw01.bgsm): its string 3, a cube path, stays the lookup slot (K8; design D8) and the
    ///     enabled environment takes EyeCubeMap.dds (design review FM-17). Near miss: HEAD reflected string 3.
    /// </summary>
    [Fact]
    public void GrayscaleStringNeverBecomesTheCube()
    {
        var shape = ExtractShape(@"meshes\landscape\roads\highwayoverpass\hwsinglestr01.nif", "concreteroadhw01.bgsm");
        var resolved = shape.Fallout4Material!;

        Assert.Equal(@"shared\cubemaps\eyecubemap.dds", Norm(shape.EnvironmentMapTexturePath));
        Assert.Equal(@"shared\cubemaps\mipblur_defaultoutside1_dielectric.dds", Norm(resolved.Slot(3)));
        Assert.NotEqual(Norm(resolved.Slot(3)), Norm(shape.EnvironmentMapTexturePath));
    }

    /// <summary>
    ///     rwbridgerive01_l0_lod (rwriverlod.bgsm): reference 4 takes the extra 1/255 (C24): threshold bits 0x3CC0C0AC
    ///     under GEQUAL (design D9), carried to byte consumers as GREATER 5 (review PB-2). Near miss: Greater against
    ///     4/255 passes byte 5.
    /// </summary>
    [Fact]
    public void ReferenceFourTakesTheExtraStep()
    {
        var shape = ExtractShape(@"meshes\lod\landscape\retainingwall\river\rwbridgerive01_l0_lod.nif",
            "rwriverlod.bgsm");
        var resolved = shape.Fallout4Material!;

        Assert.Equal((byte)4, resolved.Alpha.State!.Value.Threshold);
        Assert.True(shape.HasAlphaTest);
        Assert.Equal((byte)4, shape.AlphaTestFunction);
        Assert.Equal((byte)5, shape.AlphaTestThreshold);
        Assert.Equal(0x3CC0C0AC, BitConverter.SingleToInt32Bits(resolved.AlphaTestThreshold));
    }

    /// <summary>Original blank decal: violet default is bound, but authored zero alpha remains zero (R16-R17).</summary>
    [Fact]
    public void EmptyPowerArmorDecalKeepsZeroOpacity()
    {
        var shape = ExtractShape(@"meshes\actors\powerarmor\characterassets\mods\pa_t45_body.nif",
            "T60BodyDecal_Blank.BGSM");
        Assert.True(shape.Fallout4Material!.UsesDefaultDiffuse);
        Assert.Null(shape.DiffuseTexturePath);
        Assert.Equal(0f, shape.MaterialAlpha);
        Assert.True(shape.HasAlphaBlend);
        Assert.Equal((byte)6, shape.SrcBlendMode);
        Assert.Equal((byte)7, shape.DstBlendMode);
    }

    /// <summary>R16's missing BGSM retains its empty block set; this pins binding, not whether the game submits it.</summary>
    [Fact]
    public void EmptyChurchBlockTakesDefaultRatherThanNamedImageFailure()
    {
        var shape = ExtractShape(@"meshes\architecture\buildings\church\churchmainatowera01.nif",
            "BldStreaks01.BGSM");
        Assert.True(shape.Fallout4Material!.UsesDefaultDiffuse);
        Assert.False(shape.Fallout4Material.HasMaterial);
        Assert.Null(shape.DiffuseTexturePath);
        Assert.Equal(1f, shape.MaterialAlpha);
    }

    private static RenderableSubmesh ExtractShape(string nifPath, string materialFileName)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var dataDirectory = Environment.GetEnvironmentVariable("FALLOUT4_DATA_DIR") ?? DefaultDataDirectory;
        Assert.SkipWhen(dataDirectory is null,
            "Fallout 4 Data directory not found (set FALLOUT4_DATA_DIR to run this pin).");
        var meshesPath = Path.Combine(dataDirectory, "Fallout4 - Meshes.ba2");
        var materialsPath = Path.Combine(dataDirectory, "Fallout4 - Materials.ba2");
        Assert.SkipUnless(File.Exists(meshesPath) && File.Exists(materialsPath),
            "Fallout 4 meshes/materials BA2s not installed (set FALLOUT4_DATA_DIR to run this pin).");

        using var meshes = ArchiveReader.Open(meshesPath);
        using var resolver = new NifTextureResolver(materialsPath);
        var data = Assert.IsType<byte[]>(meshes.ReadFile(nifPath));
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(data));
        var model = Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(
            data, nif, resolver, skipSkinning: true, treatRootsAsIdentity: true));
        return model.Submeshes.First(submesh =>
            submesh.ShaderMetadata?.MaterialPath?.EndsWith(materialFileName, StringComparison.OrdinalIgnoreCase) == true);
    }

    private static string Norm(string? path)
    {
        var normalized = (path ?? "").Replace('/', '\\').ToLowerInvariant();
        return normalized.StartsWith(@"textures\", StringComparison.Ordinal) ? normalized[9..] : normalized;
    }
}
