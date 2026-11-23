using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.DiscImage;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks of the eight retail TES Arena v1.04 floppy images under <c>../Media</c>
///     against the files extracted from them under <c>Sample/Builds/…/Disks</c>. Counts are predictions from the
///     design's read of the images (OPEN-ANY design/scripts/oa_fat12.out.txt): 43 files in all (9 on Disk 1, 2 on each
///     of Disks 2 to 7, 22 on Disk 8; the design's summary says 51, the lines of that listing with its eight per-image
///     header lines counted), each byte-identical to its extracted copy; Disk 1 opens as the installer's 106 files,
///     each equal to the same entry read through the path route (ARENA.H1 among the extracted disks).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaFloppySetRetailTests
{
    private static readonly string[] Disk2Files = ["ARENA.H2", "ARENA.2"];

    private static string RequireImage(int disk)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var image = RealAssetPaths.Classics.ArenaFloppyImage(disk);
        Assert.SkipWhen(image is null, RealAssetPaths.SkipMessage($"Arena v1.04 floppy image, disk {disk}"));
        return image;
    }

    private static string RequireDisks()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var disks = RealAssetPaths.Classics.ArenaFloppyDisks();
        Assert.SkipWhen(disks is null, RealAssetPaths.SkipMessage("Arena v1.04 extracted floppy disks"));
        return disks;
    }

    /// <summary>
    ///     Disk 1's image opens through the probe chain as the installer: 106 files, the release's 11,093,746 bytes,
    ///     every entry byte-equal to the path route's. Near miss: the floppy route reading a volume from the wrong
    ///     image (the block walk would fail and Disk 1 would list as a 9-file floppy).
    /// </summary>
    [Fact]
    public void Disk1_OpensAsTheInstaller_EqualToThePathRoute()
    {
        var disk1 = RequireImage(1);
        var anchor = RealAssetPaths.Classics.ArenaFloppyInstallerAnchor();
        Assert.SkipWhen(anchor is null, RealAssetPaths.SkipMessage("Arena v1.04 floppy ARENA.H1"));

        using var floppy = ArchiveReader.Open(disk1);
        using var loose = ArchiveReader.Open(anchor);

        Assert.Equal("Install Utility (Arena)", floppy.FormatName);
        Assert.Equal(106, floppy.TotalFiles);
        Assert.Equal(11_093_746, floppy.ContainerSizeBytes);
        foreach (var entry in floppy.ListFiles())
        {
            var same = loose.FindEntry(entry.FullPath);
            Assert.NotNull(same);
            Assert.Equal(loose.Extract(same), floppy.Extract(entry));
        }
    }

    /// <summary>
    ///     Every image read as a plain floppy (Shared's reader through BMT's gate) lists the files of its extracted
    ///     folder, each byte-identical: 43 in all. Near miss: the gate refusing a retail image, or a short read.
    /// </summary>
    [Fact]
    public void EveryImage_ListsItsDisksFilesByteForByte()
    {
        var disks = RequireDisks();
        var total = 0;
        for (var disk = 1; disk <= 8; disk++)
        {
            var path = RequireImage(disk);
            var folder = Path.Combine(disks, Path.GetFileNameWithoutExtension(path));
            using var image = FloppyImage.TryOpen(path, TestContext.Current.CancellationToken);
            Assert.NotNull(image);
            Assert.Equal(Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Length, image.Entries.Count);
            foreach (var entry in image.Entries)
            {
                var extracted = Path.Combine(folder, entry.FullName.Replace('/', Path.DirectorySeparatorChar));
                Assert.Equal(File.ReadAllBytes(extracted),
                    FloppyImage.ReadEntry(image, entry, TestContext.Current.CancellationToken));
                total++;
            }
        }

        Assert.Equal(43, total);
    }

    /// <summary>
    ///     Disk 2 alone is a plain floppy of its two volumes, and the resolver names Disk 1 as Arena on the PC. Near
    ///     miss: a volume file taken for the anchor of a release.
    /// </summary>
    [Fact]
    public void Disk2IsAPlainFloppy_Disk1IsArena()
    {
        var disk1 = RequireImage(1);
        var disk2 = RequireImage(2);

        using (var handle = ArchiveReader.Open(disk2))
        {
            Assert.Equal("FAT12 floppy image", handle.FormatName);
            Assert.Equal(Disk2Files, handle.ListFiles().Select(entry => entry.FullPath));
        }

        var resolution = GameSourceResolver.ResolveDiscImage(disk1, TestContext.Current.CancellationToken);
        Assert.Equal(GameSourceKind.DiscInstall, resolution.Kind);
        Assert.Equal(BethesdaGame.Arena, resolution.Game);
        Assert.Equal(GameSourcePlatform.Pc, resolution.Platform);
    }
}
