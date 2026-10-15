using System.Security.Cryptography;
using Xunit;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Proves, against the staged retail builds, that <see cref="BuildDataFixtures" /> serves the pinned bytes from the
///     builds' archives: the three SHA-256 pins the parity corpus and the neutral-scene retail tests carry (tincan01, the
///     Prospector Saloon neon lights, upperbody) from the Steam Final build, and the same Data-relative path from each
///     Xbox 360 build, whose different bytes are the control that the build named is the build read (tincan01 is a
///     different file in all three: 9,650 bytes on PC and 7,132 on both consoles, with three different digests,
///     measured 2026-10-14 by an independent Python BSA reader, receipts in
///     <c>TestOutput/sample-fixture-trees-20261014/receipts</c>). A path no archive holds reports every archive tried.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class BuildDataFixturesRetailTests
{
    /// <summary>Each pinned file read from its build's archives.</summary>
    /// <param name="dataDirectory">The build's Sample-relative <c>Data</c> directory.</param>
    /// <param name="relativePath">The path below it.</param>
    /// <param name="sha256">The pinned identity.</param>
    [Theory]
    [InlineData(BuildDataFixtures.NewVegasPcData, "meshes/clutter/junk/tincan01.nif",
        "E928406FDE567A4C933A0F9CB5344B7F5E9F70E66B76A2C65B45FC4E62D79BF1")]
    [InlineData(BuildDataFixtures.NewVegasPcData, "meshes/architecture/goodsprings/nv_prospectorsaloon-neon_lights.nif",
        "2DA30703F96B9C59F9135CA692F88D32B2DB94B4438E356805A4E59071A8BDED")]
    [InlineData(BuildDataFixtures.NewVegasPcData, "meshes/characters/_male/upperbody.nif",
        "65064044AAA4B2EE40D720921E633E57E25E4B9118E01B3F90F94CE83B73AC1A")]
    [InlineData(BuildDataFixtures.NewVegasX360July2010Data, "meshes/clutter/junk/tincan01.nif",
        "F728768FE969117AF990D58B3F4505F78592D96359F01A7F1A4A3B4C2317C753")]
    [InlineData(BuildDataFixtures.NewVegasX360FinalData, "meshes/clutter/junk/tincan01.nif",
        "1FAAE818C5BDA3F18FD0440C942FA331080B39BD9B100A2D55A59F399D4C2985")]
    public void PinnedFixture_ResolvesFromTheBuildsArchives(string dataDirectory, string relativePath, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();

        var fixture = BuildDataFixtures.TryRead(dataDirectory + "/" + relativePath, out var report);

        Assert.SkipWhen(fixture is null, report);
        Assert.True(fixture.FromArchive, fixture.Provenance);
        Assert.EndsWith("Fallout - Meshes.bsa", fixture.Source, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(sha256, Convert.ToHexString(SHA256.HashData(fixture.Data)));
        TestContext.Current.TestOutputHelper?.WriteLine($"{relativePath}: {fixture.Provenance}");
    }

    /// <summary>The control: a path no archive holds comes back null with the path and every archive named.</summary>
    [Fact]
    public void MissingEntry_ReportsThePathAndEveryArchiveTried()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var dataDirectory = BuildDataFixtures.DataDirectory(BuildDataFixtures.NewVegasPc);
        Assert.SkipWhen(dataDirectory is null, RealAssetPaths.SkipMessage(BuildDataFixtures.NewVegasPcData));
        const string missing = BuildDataFixtures.NewVegasPcData + "/meshes/clutter/junk/does-not-exist-anywhere.nif";

        var fixture = BuildDataFixtures.TryRead(missing, out var report);

        Assert.Null(fixture);
        Assert.Contains(missing, report, StringComparison.Ordinal);
        Assert.Contains("Fallout - Meshes.bsa", report, StringComparison.Ordinal);
        Assert.Contains("Update.bsa", report, StringComparison.Ordinal);
        Assert.Contains("LonesomeRoad - Main.bsa", report, StringComparison.Ordinal);
        Assert.Contains(dataDirectory, report, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The Xbox 360 builds' texture sources are their textures archives, which ship <c>.ddx</c>: the July 2010
    ///     archive carries <c>barracks01.ddx</c> and no <c>.dds</c> under that name, which is why no test may name the
    ///     DDX-to-DDS conversions the retired July extract held.
    /// </summary>
    [Fact]
    public void JulyTextures_AreTheArchivesDdx_NotAConvertedDds()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string barracks = BuildDataFixtures.NewVegasX360July2010Data + "/textures/architecture/barracks/barracks01";
        Assert.SkipWhen(BuildDataFixtures.DataDirectory(BuildDataFixtures.NewVegasX360July2010) is null,
            RealAssetPaths.SkipMessage(BuildDataFixtures.NewVegasX360July2010Data));

        var dds = BuildDataFixtures.TryRead(barracks + ".dds", out var ddsReport);
        var ddx = BuildDataFixtures.TryRead(barracks + ".ddx", out var ddxReport);
        var sources = BuildDataFixtures.TextureSources(BuildDataFixtures.NewVegasX360July2010, out var description);

        Assert.Null(dds);
        Assert.Contains("Fallout - Textures.bsa", ddsReport, StringComparison.Ordinal);
        Assert.True(ddx is not null, ddxReport);
        Assert.True(ddx.FromArchive, ddx.Provenance);
        Assert.NotEmpty(ddx.Data);
        Assert.Equal("Fallout - Textures.bsa", Path.GetFileName(Assert.Single(sources)));
        Assert.StartsWith("texture archives", description, StringComparison.Ordinal);
    }
}
