using System.Security.Cryptography;
using Xunit;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Proves, against the staged retail builds, that <see cref="UnpackedBuildFixtures" /> serves the same bytes from
///     the archives that the unpacked tree held: the three SHA-256 pins the parity corpus and the neutral-scene
///     retail tests carry (tincan01, the Prospector Saloon neon lights, upperbody) reproduce from the Steam Final
///     build's <c>Fallout - Meshes.bsa</c> (measured 2026-09-29 and 2026-10-02), and a path no archive holds reports
///     every archive it tried.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class UnpackedBuildFixturesRetailTests
{
    private const string PcData = "Unpacked_Builds/PC_Final_Unpacked/Data";

    /// <summary>Each pinned file read from the archives alone, and the loose-first read agreeing byte for byte.</summary>
    /// <param name="relativePath">The path below the PC Final Data directory.</param>
    /// <param name="sha256">The pinned identity.</param>
    [Theory]
    [InlineData("meshes/clutter/junk/tincan01.nif",
        "E928406FDE567A4C933A0F9CB5344B7F5E9F70E66B76A2C65B45FC4E62D79BF1")]
    [InlineData("meshes/architecture/goodsprings/nv_prospectorsaloon-neon_lights.nif",
        "2DA30703F96B9C59F9135CA692F88D32B2DB94B4438E356805A4E59071A8BDED")]
    [InlineData("meshes/characters/_male/upperbody.nif",
        "65064044AAA4B2EE40D720921E633E57E25E4B9118E01B3F90F94CE83B73AC1A")]
    public void PinnedFixture_ResolvesIdenticallyFromTheArchives(string relativePath, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = PcData + "/" + relativePath;

        var archived = UnpackedBuildFixtures.TryReadFromArchives(path, out var report);
        Assert.SkipWhen(archived is null, report);
        Assert.True(archived!.FromArchive, archived.Provenance);
        Assert.EndsWith("Fallout - Meshes.bsa", archived.Source, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(sha256, Convert.ToHexString(SHA256.HashData(archived.Data)));

        // The loose-first read lands on whichever copy exists; its bytes must be the archive's either way.
        var resolved = UnpackedBuildFixtures.Read(path);
        Assert.Equal(archived.Data, resolved.Data);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{relativePath}: archive {archived.Provenance}; loose-first {resolved.Provenance}");
    }

    /// <summary>The control: a path no archive holds comes back null with the path and every archive named.</summary>
    [Fact]
    public void MissingEntry_ReportsThePathAndEveryArchiveTried()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var archiveData = UnpackedBuildFixtures.ArchiveDataDirectory(UnpackedBuildFixtures.PcFinal);
        Assert.SkipWhen(archiveData is null,
            RealAssetPaths.SkipMessage(UnpackedBuildFixtures.PcFinal.ArchiveDataDirectory));
        const string missing = PcData + "/meshes/clutter/junk/does-not-exist-anywhere.nif";

        var fixture = UnpackedBuildFixtures.TryRead(missing, out var report);

        Assert.Null(fixture);
        Assert.Contains(missing, report, StringComparison.Ordinal);
        Assert.Contains("Fallout - Meshes.bsa", report, StringComparison.Ordinal);
        Assert.Contains("Update.bsa", report, StringComparison.Ordinal);
        Assert.Contains("LonesomeRoad - Main.bsa", report, StringComparison.Ordinal);
        Assert.Contains(archiveData!, report, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The class-(b) row: the July tree's loose textures are DDX to DDS conversions, so once the loose copy is
    ///     gone the resolver must say the archive cannot stand in rather than serve the <c>.ddx</c> under the
    ///     <c>.dds</c> name.
    /// </summary>
    [Fact]
    public void JulyConvertedTexture_IsReportedAsHavingNoArchiveStandIn()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string julyDds =
            "Unpacked_Builds/360_July_Unpacked/FalloutNV/Data/textures/architecture/barracks/barracks01.dds";
        Assert.SkipWhen(UnpackedBuildFixtures.ArchiveDataDirectory(UnpackedBuildFixtures.July2010) is null,
            RealAssetPaths.SkipMessage(UnpackedBuildFixtures.July2010.ArchiveDataDirectory));

        var archived = UnpackedBuildFixtures.TryReadFromArchives(julyDds, out var report);

        Assert.Null(archived);
        Assert.Contains(".ddx", report, StringComparison.Ordinal);
        Assert.Contains("Fallout - Textures.bsa", report, StringComparison.Ordinal);

        // And the .ddx itself is there, which is what makes the note true rather than a guess.
        var ddx = UnpackedBuildFixtures.TryReadFromArchives(julyDds[..^4] + ".ddx", out var ddxReport);
        Assert.True(ddx is not null, ddxReport);
        Assert.NotEmpty(ddx!.Data);
    }
}
