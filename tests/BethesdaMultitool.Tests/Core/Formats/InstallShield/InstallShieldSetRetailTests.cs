using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.InstallShield;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the InstallShield 6 and 9 sets the PC disc builds hold loose at their
///     roots. Every pinned value was read independently of BMT: the counts and sizes by the design's Python census
///     of the cabinets, the hashes from the Steam builds' (and the Fallout 3 build's <c>Game\</c>) copies of the same
///     files. No test writes under <c>Sample/Builds</c>; nothing is extracted to disk.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class InstallShieldSetRetailTests
{
    private const string Morrowind2002 = "The Elder Scrolls III - Morrowind (2002-4-26, PC - Final)";
    private const string Oblivion2006 = "The Elder Scrolls IV - Oblivion (2006-5-4, PC - Final)";
    private const string Fallout3Dvd = "Fallout 3 (2008-9-26, PC - Final)";
    private const string OblivionGoty =
        "The Elder Scrolls IV - Oblivion - Game of the Year Edition (2007-8-21, PC - Final)";

    /// <summary>The first 16 bytes of the Oblivion textures BSA, as the Steam copy holds them.</summary>
    private static readonly byte[] TexturesBsaHead = Convert.FromHexString("42534100670000002400000007070000");

    /// <summary>Its last 16 bytes, as the Steam copy holds them.</summary>
    private static readonly byte[] TexturesBsaTail = Convert.FromHexString("f7f03d7c0fdfc3fffff17f0273081ca2");

    [Theory]
    [InlineData(Morrowind2002, "InstallShield 6 CAB", 5952, 5918)]
    [InlineData("The Elder Scrolls III - Morrowind (2003-9-10, PC - Final)", "InstallShield 6 CAB", 5952, 5918)]
    [InlineData("The Elder Scrolls III - Morrowind (2004-8-11, PC - Final)", "InstallShield 6 CAB", 5952, 5918)]
    [InlineData("The Elder Scrolls III - Tribunal (2002-10-30, PC - Final)", "InstallShield 6 CAB", 786, 771)]
    [InlineData("The Elder Scrolls III - Tribunal (2003-9-12, PC - Final)", "InstallShield 6 CAB", 786, 771)]
    [InlineData("The Elder Scrolls III - Bloodmoon (2003-5-1, PC - Final)", "InstallShield 6 CAB", 559, 546)]
    [InlineData(Oblivion2006, "InstallShield 9 CAB", 111, 72)]
    [InlineData("The Elder Scrolls IV - Shivering Isles (2007-3-5, PC - Final)", "InstallShield 9 CAB", 49, 29)]
    [InlineData(OblivionGoty + @"\Disc 1", "InstallShield 9 CAB", 111, 72)]
    [InlineData(OblivionGoty + @"\Disc 2", "InstallShield 9 CAB", 51, 31)]
    [InlineData(Fallout3Dvd, "InstallShield 9 CAB", 148, 123)]
    [InlineData("The Elder Scrolls Construction Set (2002-4-18, PC - Final)", "InstallShield 6 CAB", 37, 6)]
    [InlineData("The Elder Scrolls Construction Set (2002-9-9, PC - Final)", "InstallShield 6 CAB", 37, 6)]
    public void EverySetListsItsInstallTree(string build, string formatName, int live, int install)
    {
        using var handle = ArchiveReader.Open(RequireSet(build));

        Assert.Equal(formatName, handle.FormatName);
        Assert.Equal(live, handle.TotalFiles);
        Assert.Equal(install, handle.ListFiles().Count(static e =>
            !e.FullPath.StartsWith("_InstallShield/", StringComparison.Ordinal)));
    }

    [Fact]
    public void Morrowind2002_HeaderAndMasters()
    {
        using var handle = ArchiveReader.Open(RequireSet(Morrowind2002));

        Assert.Equal(423_683_517L, handle.ContainerSizeBytes);
        Assert.Equal(79_821_084L, RequireEntry(handle, "Data Files/Morrowind.esm").Size);
        Assert.Equal(310_417_476L, RequireEntry(handle, "Data Files/Morrowind.bsa").Size);
    }

    [Fact]
    public void Morrowind2002_SplashMatchesTheSteamCopy()
    {
        using var handle = ArchiveReader.Open(RequireSet(Morrowind2002));
        var entry = RequireEntry(handle, "Data Files/Splash/Splash_Bonelord.tga");

        var bytes = handle.Extract(entry);

        Assert.Equal(3_145_772, bytes.Length);
        Assert.Equal("063eab88ad302203182ac3444aa1130a", Md5Hex(bytes));
    }

    [Fact]
    public void Oblivion2006_EightVolumes()
    {
        using var handle = ArchiveReader.Open(RequireSet(Oblivion2006));

        Assert.Equal(4_419_640_095L, handle.ContainerSizeBytes);
        Assert.Equal(1_217_817_848L, RequireEntry(handle, "Data/Oblivion - Textures - Compressed.bsa").Size);
    }

    [Fact]
    public void Oblivion2006_ASplitVideoMatchesTheSteamCopy()
    {
        using var handle = ArchiveReader.Open(RequireSet(Oblivion2006));
        var entry = RequireEntry(handle, "Data/Video/CreditsMenu.bik");

        var bytes = handle.Extract(entry);

        Assert.Equal(22_859_528, bytes.Length);
        Assert.Equal(
            "87d37bdd998727a9dff75ffce7603a3d54992bea9ae57ed3be5aeb9e45e3cf31",
            Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }

    [Fact]
    public void Oblivion2006_SeeksAcrossThreeVolumes()
    {
        using var handle = ArchiveReader.Open(RequireSet(Oblivion2006));
        var entry = RequireEntry(handle, "Data/Oblivion - Textures - Compressed.bsa");

        using var stream = handle.Backend.OpenRead(entry);
        var head = new byte[16];
        stream.ReadExactly(head);
        Assert.Equal(TexturesBsaHead, head);

        // 37,164 x 32,768: the start of the last chunk, which data5.cab holds.
        stream.Seek(1_217_789_952, SeekOrigin.Begin);
        var tail = new byte[27_896];
        stream.ReadExactly(tail);
        Assert.Equal(0, stream.Read(head));
        Assert.Equal("74f092db802fdf5e88c8034651aa0dbd", Md5Hex(tail));
        Assert.Equal(TexturesBsaTail, tail[^16..]);
    }

    [Fact]
    public void Fallout3Dvd_OffsetsPastFourGigabytes()
    {
        using var handle = ArchiveReader.Open(RequireSet(Fallout3Dvd));
        var entry = RequireEntry(handle, "Data/Shaders/shaderpackage002.sdp");
        var loose = RealAssetPaths.SampleFile($@"Builds\{Fallout3Dvd}\Game\Data\Shaders\shaderpackage002.sdp");
        Assert.SkipWhen(loose is null, RealAssetPaths.SkipMessage("The Fallout 3 DVD's Game\\ copy"));

        Assert.Equal(4_525_258_815L, entry.Offset);
        var bytes = handle.Extract(entry);

        Assert.Equal(1_001_568, bytes.Length);
        Assert.Equal("57f0a7238edbd912bcda196672d52870", Md5Hex(bytes));
        Assert.Equal(File.ReadAllBytes(loose), bytes);
    }

    private static string RequireSet(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.SampleFile($@"Builds\{build}\data1.hdr");
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(build));
        return path;
    }

    private static string Md5Hex(byte[] bytes)
    {
        return Convert.ToHexStringLower(InstallShieldSetFixture.Md5Of(bytes));
    }

    private static ArchiveEntry RequireEntry(ArchiveHandle handle, string path)
    {
        var entry = handle.FindEntry(path);
        Assert.True(entry is not null, $"'{path}' is not listed.");
        return entry;
    }
}
