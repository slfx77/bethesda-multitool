using System.Globalization;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.DiscImage;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Archives;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the two redump partition bases the corpus gained on 2026-10-14: XGD3
///     (<c>0x02080000</c>, the Skyrim Xbox 360 disc) and XGD1 (<c>0x18300000</c>, the two Morrowind Xbox discs).
///     <c>XdvdfsRetailTests</c> covers base 0 (Brotherhood of Steel) and XGD2 (New Vegas).
///     <para>
///         The oracle is each build tree under <c>Sample/Builds</c>, extracted from the same disc by a tool that is
///         not this reader: the Skyrim tree by CorpusTool's private XDVDFS extractor (this reader could not mount the
///         disc), the Morrowind trees verified by the intake against independently read ISO extents. The Skyrim
///         pins (the descriptor, four tables of 2,048 bytes whose 51 entries take 143 + 1,011 + 387 + 26 bytes and
///         whose 6,625 other bytes are all 0xFF, 48 files of 4,042,069,439 bytes) come from an independent Python
///         walk of the tables read with chdman (TestOutput/g7-reader-fixes-20261014/receipts), not from this reader.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class XdvdfsRedumpBaseRetailTests
{
    private const string SkyrimBuild = "The Elder Scrolls V - Skyrim (2011-9-27, X360 - Final)";

    private static string RequireSkyrimDisc()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var disc = RealAssetPaths.DiscMedia(SkyrimBuild, "Elder Scrolls V, The - Skyrim (USA, Europe).iso");
        Assert.SkipWhen(disc is null, RealAssetPaths.SkipMessage("The Skyrim Xbox 360 disc image"));
        return disc;
    }

    private static string RequireBuildTree(string relative)
    {
        var tree = RealAssetPaths.SampleDirectory(Path.Combine("Builds", relative));
        Assert.SkipWhen(tree is null, RealAssetPaths.SkipMessage($"The build tree {relative}"));
        return tree;
    }

    /// <summary>Every file under <paramref name="root" />, keyed by its forward-slashed relative path.</summary>
    private static Dictionary<string, long> TreeFiles(string root, StringComparer comparer)
    {
        var files = new Dictionary<string, long>(comparer);
        foreach (var path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            files.Add(Path.GetRelativePath(root, path).Replace('\\', '/'), new FileInfo(path).Length);
        }

        return files;
    }

    [Fact]
    public void TheSkyrimXbox360DiscMountsAtTheXgd3PartitionBase()
    {
        var disc = RequireSkyrimDisc();
        using var reader = ArchiveReader.Open(disc);

        Assert.Equal("XDVDFS (Xbox disc, partition at 0x2080000)", reader.FormatName);
        Assert.Equal(48, reader.TotalFiles);
        Assert.Equal(4_042_069_439L, reader.ListFiles().Sum(e => e.Size));

        using var stream = DiscImageStreams.Open(disc);
        var volume = XdvdfsVolume.Read(stream);

        Assert.Equal(0x02080000L, volume.PartitionOffset);
        Assert.Equal(918_736u, volume.RootSector);
        Assert.Equal(2048u, volume.RootSize);
        Assert.Equal(4, volume.DirectoryCount);
        string[] directories = ["$SystemUpdate", "Data", "Data/Video"];
        Assert.Equal(directories, volume.Directories.Order(StringComparer.Ordinal));
        Assert.Equal(8_192L, volume.DirectoryTableBytes);
        Assert.Equal(1_567L, volume.DirectoryEntryBytes);
        Assert.Equal(6_625L, volume.DirectoryFillerBytes);

        // Root table = depth 0: root -> Data -> Data/Video is the deepest chain.
        Assert.Equal(2, volume.MaxTableDepth);
        Assert.Equal(
            "2011-09-27 16:32:53",
            volume.CreatedUtc!.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
    }

    /// <summary>
    ///     The file count, every path and every size against the build tree the private extractor wrote, and one
    ///     payload byte for byte: <c>Skyrim.ini</c>, 1,125 bytes at partition sector 2,836,368.
    /// </summary>
    [Fact]
    public void EverySkyrimDiscEntryMatchesTheBuildTree()
    {
        var disc = RequireSkyrimDisc();
        var tree = RequireBuildTree(Path.Combine(SkyrimBuild, "extracted"));
        var expected = TreeFiles(tree, StringComparer.Ordinal);

        using var reader = ArchiveReader.Open(disc);
        var listed = reader.ListFiles();
        Assert.Equal(expected.Count, listed.Count);
        foreach (var entry in listed)
        {
            Assert.True(expected.TryGetValue(entry.FullPath, out var size), $"'{entry.FullPath}' is not in the build tree.");
            Assert.Equal(size, entry.Size);
        }

        var ini = listed.Single(e => e.FullPath == "Skyrim.ini");
        Assert.Equal(0x02080000L + 2_836_368L * XdvdfsVolume.SectorSize, ini.Offset);
        Assert.Equal(File.ReadAllBytes(Path.Combine(tree, "Skyrim.ini")), reader.Extract(ini));
    }

    /// <summary>
    ///     What the disc showed before the XGD3 base: an ISO9660 descriptor at sector 16 (volume <c>CD_ROM</c>)
    ///     whose 112-byte root at sector 24 holds one file, README.TXT (135 bytes at sector 23). It is real, not a
    ///     stub, which is why the XDVDFS probe must run first: ISO9660 succeeds on this disc and shows none of it.
    /// </summary>
    [Fact]
    public void TheIso9660ReaderSeesOnlyTheReadmeOnTheSkyrimDisc()
    {
        var disc = RequireSkyrimDisc();
        using var stream = DiscImageStreams.Open(disc);
        using var source = new IsoSectorSource(stream);

        Assert.True(Iso9660FileSystem.HasVolumeDescriptor(source));
        Assert.Equal("CD_ROM", Iso9660FileSystem.ReadVolumeId(source));
        var listed = Iso9660FileSystem.ReadFileList(source);
        var readme = Assert.Single(listed);
        Assert.Equal("README.TXT", readme.Name);
    }

    /// <summary>
    ///     The XGD1 base on both Morrowind Xbox discs: the descriptor (read with chdman at
    ///     <c>0x18300000 + 0x10000</c>, both copies of the magic) and the file census against the build tree. Paths
    ///     are compared ignoring case, because only the counts, sizes and contents were verified by the intake, not
    ///     the spelling.
    /// </summary>
    [Theory]
    [InlineData("The Elder Scrolls III - Morrowind (2002-5-18, Xbox - Final)",
        "Elder Scrolls III, The - Morrowind (USA).iso", 1_388_102u, 3_528u, "2002-05-18 02:49:04", 6_002,
        857_209_144L)]
    [InlineData("The Elder Scrolls III - Morrowind - Game of the Year Edition (2003-10-21, Xbox - Final)",
        "Elder Scrolls III, The - Morrowind - Game of the Year Edition (USA).iso", 1_479_308u, 6_144u,
        "2003-10-21 02:59:58", 7_307, 1_007_390_386L)]
    public void TheMorrowindXboxDiscsMountAtTheXgd1PartitionBase(
        string build, string image, uint rootSector, uint rootSize, string created, int files, long payload)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var disc = RealAssetPaths.DiscMedia(build, image);
        Assert.SkipWhen(disc is null, RealAssetPaths.SkipMessage(build));
        var expected = TreeFiles(RequireBuildTree(build), StringComparer.OrdinalIgnoreCase);

        using var reader = ArchiveReader.Open(disc);
        Assert.Equal("XDVDFS (Xbox disc, partition at 0x18300000)", reader.FormatName);
        var listed = reader.ListFiles();
        Assert.Equal(files, listed.Count);
        Assert.Equal(expected.Count, listed.Count);
        Assert.Equal(payload, listed.Sum(e => e.Size));
        foreach (var entry in listed)
        {
            Assert.True(expected.TryGetValue(entry.FullPath, out var size), $"'{entry.FullPath}' is not in the build tree.");
            Assert.Equal(size, entry.Size);
        }

        using var stream = DiscImageStreams.Open(disc);
        var volume = XdvdfsVolume.Read(stream);
        Assert.Equal(0x18300000L, volume.PartitionOffset);
        Assert.Equal(rootSector, volume.RootSector);
        Assert.Equal(rootSize, volume.RootSize);
        Assert.Equal(created,
            volume.CreatedUtc!.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
    }
}
