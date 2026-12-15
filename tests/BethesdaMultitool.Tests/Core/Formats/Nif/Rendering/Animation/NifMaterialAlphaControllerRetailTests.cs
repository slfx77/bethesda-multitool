using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Animation;

/// <summary>
///     Playing fades on New Vegas models. The expected values come from a separate Python reader and Hermite sampler
///     over the same archive (2026-12-15), not from this code.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class NifMaterialAlphaControllerRetailTests
{
    private const string MeshesBsaRelative =
        @"Sample\Builds\Fallout - New Vegas (2022-5-24, Steam - Final)\Data\Fallout - Meshes.bsa";

    public NifMaterialAlphaControllerRetailTests()
    {
        BucketBTestGuard.SkipUnlessEnabled();
    }

    /// <summary>Fades that no sequence drives: they were not played before.</summary>
    [Theory]
    [InlineData(@"meshes\armor\teslapowerarmor\fxtesla.nif", 6, 4, 0f, 1f, 0f)]
    [InlineData(@"meshes\armor\teslapowerarmor\fxtesla.nif", 6, 55, 0.3f, 0.75f, 0.3f)]
    [InlineData(@"meshes\weapons\1handpistol\10mmpistollasersight.nif", 1, 68, 0.35f, 0.35f, 0.65f)]
    // Plays once and holds its last key, as the game does after the first second.
    [InlineData(@"meshes\architecture\strip\topswindows.nif", 1, 5, 1f, 0f, 0f)]
    public void AFadeOutsideASequencePlays(
        string path, int count, int material, float atHalf, float atOnePointThree, float atTwoPointSeven)
    {
        AssertFade(path, count, material, atHalf, atOnePointThree, atTwoPointSeven);
    }

    /// <summary>Fades with quadratic keys: between two keys they leave the straight line.</summary>
    [Theory]
    [InlineData(@"meshes\architecture\freeside\freesidewelcomesign.nif", 3, 95, 0.6296f, 1f, 0.7915f)]
    [InlineData(@"meshes\architecture\freeside\freesidewelcomesign.nif", 3, 109, 0.5146f, 1f, 0.5171f)]
    [InlineData(@"meshes\effects\nv\fxscorchnv.nif", 1, 18, 0.875f, 0.9904f, 0.8995f)]
    public void AFadeFollowsItsCurve(
        string path, int count, int material, float atHalf, float atOnePointThree, float atTwoPointSeven)
    {
        AssertFade(path, count, material, atHalf, atOnePointThree, atTwoPointSeven);
    }

    [Theory]
    [InlineData(@"meshes\armor\teslapowerarmor\fxtesla.nif")]
    [InlineData(@"meshes\architecture\freeside\freesidewelcomesign.nif")]
    public void TheModelAloneFadesAsOnTheMap(string path)
    {
        var (data, nif) = Read(path);
        var map = NifGeometryExtractor.Extract(data, nif, treatRootsAsIdentity: true, collectBillboards: true);
        Assert.NotNull(map);
        var placed = map.Submeshes.Where(static submesh => submesh.MaterialAlphaController is not null)
            .GroupBy(static submesh => submesh.SourceBlockIndex)
            .ToDictionary(static group => group.Key, static group => group.First().MaterialAlphaController!);
        var alone = NifExportExtractor.Extract(data, nif, collectBillboards: true).MeshParts
            .Select(static part => part.Submesh)
            .Where(static submesh => submesh.MaterialAlphaController is not null).ToArray();

        Assert.NotEmpty(alone);
        foreach (var submesh in alone)
        {
            var fade = Assert.Contains(submesh.SourceBlockIndex, (IDictionary<int, NifMaterialAlphaController>)placed);
            Assert.Equal(fade.Sample(1.3f), submesh.MaterialAlphaController!.Sample(1.3f));
        }
    }

    private static void AssertFade(
        string path, int count, int material, float atHalf, float atOnePointThree, float atTwoPointSeven)
    {
        var (data, nif) = Read(path);
        var fades = NifMaterialAlphaControllerCollector.Collect(data, nif);
        Assert.Equal(count, fades.Count);
        var fade = fades[material];
        // The expected values were written down with four decimals; one step of the last one is the limit.
        Assert.Equal(atHalf, fade.ResolveTargetAlpha(0.5f, true), 0.0001f);
        Assert.Equal(atOnePointThree, fade.ResolveTargetAlpha(1.3f, true), 0.0001f);
        Assert.Equal(atTwoPointSeven, fade.ResolveTargetAlpha(2.7f, true), 0.0001f);
    }

    private static (byte[] Data, NifInfo Nif) Read(string path)
    {
        var archive = SampleFileFixture.FindSamplePath(MeshesBsaRelative);
        Assert.SkipWhen(archive is null, "FNV PC final meshes BSA not available");
        using var meshes = MeshArchiveSet.Open(archive, null, false);
        Assert.True(meshes.TryExtractFile(path, out var data, out _));
        return (data, Assert.IsType<NifInfo>(NifParser.Parse(data)));
    }
}
