using System.Numerics;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Materials;

/// <summary>Installed Skyrim LE effect regressions for the named snow and fire assets.</summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class SkyrimEffectRetailTests
{
    private static readonly string? ArchivePath = RealAssetPaths.SteamGameFile("Skyrim", @"Data\Skyrim - Meshes.bsa");

    private static readonly float[] ExpectedBlowingSnowMaterialAlphas = [0.6f, 0.4f, 0.4f, 0.6f];

    public SkyrimEffectRetailTests()
    {
        BucketBTestGuard.SkipUnlessEnabled();
    }

    [Theory]
    [InlineData(@"meshes\actors\draugr\character assets\fxmagicdraugrdarkening.nif")]
    [InlineData(@"meshes\actors\dog\character assets\fxmg07dogdarkening.nif")]
    public void DarkeningEffectsBindTheAuthoredBlack(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        var part = Assert.Single(Extract(relativePath).Submeshes, sub => sub.SourceBlockIndex == 2);
        var metadata = Assert.IsType<NifShaderTextureMetadata>(part.ShaderMetadata);
        Assert.True(metadata.HasOriginalSkyrimPlainEffectTint);
        Assert.Equal((0f, 0f, 0f, .85f), metadata.EffectBaseColor);
        var decoded = ReferenceSubmeshDecoder12.Decode(part, new(part.DiffuseTexturePath, part.NormalMapTexturePath));
        Assert.True(decoded.EffectTintSpecified);
        Assert.Equal(Vector3.Zero, decoded.EffectTint);
    }

    [Fact]
    public void BlowingSnow_ComposesInlineEffectOpacityWithMaterialAlpha()
    {
        var model = Extract(@"meshes\effects\fxambsnowblowingplane.nif");

        Assert.Equal(4, model.Submeshes.Count);
        Assert.Equal(ExpectedBlowingSnowMaterialAlphas,
            model.Submeshes.Select(static sub => sub.MaterialAlpha).ToArray());
        Assert.All(model.Submeshes, static sub =>
        {
            Assert.Equal("BSEffectShaderProperty", sub.ShaderMetadata?.PropertyType);
            Assert.Equal(sub.ShaderMetadata?.EffectBaseColor?.A, sub.MaterialAlpha);
            Assert.True(sub.IsEmissive); // TESV's effect-lighting static remains disabled.
        });
    }

    [Theory]
    [InlineData(@"meshes\traps\oillamptrap\oillampprojectile.nif", 1, "LampBase01", 1f, false)]
    [InlineData(@"meshes\traps\largetrap180\largetrap01dwe180.nif", 24, "EditorMarker", 0.7000003f, true)]
    public void EffectWithoutAlphaProperty_UsesAuthoredOpacityAtFullSceneFade(
        string path, int block, string sourceName, float opacity, bool blends)
    {
        SkyrimEffectBlendRetailFixture.AssertEffect(ReadMesh(path), 83, block, sourceName, opacity, blends);
    }

    [Fact]
    public void FireFlameCards_RetainAlwaysFaceCenterMode()
    {
        var model = Extract(@"meshes\effects\fxfirewithembers01.nif");
        var flameCards = model.Submeshes
            .Where(static sub => sub.IsBillboard)
            .ToArray();

        Assert.Equal(4, flameCards.Length);
        Assert.All(flameCards, static sub =>
            Assert.Equal(NifBillboardMode.AlwaysFaceCenter, sub.BillboardMode));
        // FIRE-1 is TES4-only: Skyrim's effect cards take neither the lighting-mode-0 route nor a node frame.
        Assert.All(flameCards, static sub =>
        {
            Assert.Equal(NifLegacyEmissiveSource.None, sub.LegacyEmissiveSource);
            Assert.Null(sub.BillboardNodeFrame);
        });
        Assert.Contains(flameCards,
            static sub => sub.ShapeName?.StartsWith("L2_Flames", StringComparison.Ordinal) == true);
        Assert.Contains(flameCards,
            static sub => sub.ShapeName?.StartsWith("Flames", StringComparison.Ordinal) == true);
        Assert.Contains(flameCards, static sub => sub.ShapeName?.StartsWith("glow", StringComparison.Ordinal) == true);
    }

    private static byte[] ReadMesh(string assetPath)
    {
        var archivePath = Environment.GetEnvironmentVariable("SKYRIM_MESHES_BSA") ?? ArchivePath;
        Assert.SkipWhen(!File.Exists(archivePath),
            "Skyrim LE Meshes BSA not installed (set SKYRIM_MESHES_BSA to run this probe)");

        using var archive = ArchiveReader.Open(archivePath);
        return Assert.IsType<byte[]>(archive.ReadFile(assetPath));
    }

    private static NifRenderableModel Extract(string assetPath)
    {
        var data = ReadMesh(assetPath);
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(data));
        return Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(
            data, nif, bindPoseOnly: false, skipSkinning: true,
            treatRootsAsIdentity: true, collectBillboards: true));
    }
}