using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     The Arena Install Utility release read from floppy images: a three-volume synthetic release
///     (<see cref="ArenaFloppyFixture" />) as images and as loose files. Disk 1's image opens as the installer when the
///     set is complete, and as a plain floppy naming what no image holds when it is not; any other disk is a plain
///     floppy. The images are named in the reverse of disk order and Disk 2 carries a decoy ARENA.TDS, so a set
///     assembled in name order, or a total size taken from the wrong image, fails here.
/// </summary>
public sealed class ArenaFloppySetTests : IDisposable
{
    private static readonly string[] Disk1OwnFiles = ["ARENA.H1", "ARENA.1", "ARENA.TDS", "README.TXT"];

    private static readonly string[] Disk2OwnFiles = ["ARENA.H2", "ARENA.2", "ARENA.TDS"];

    private static readonly string[] SecondVolume = ["ARENA.H2", "ARENA.2"];

    private static readonly string[] ThirdVolume = ["ARENA.H3", "ARENA.3"];

    private static readonly string[] TotalSizeOnly = ["ARENA.TDS"];

    private static readonly byte[] OneZeroByte = [0x00];

    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("bmt-arena-floppy-");

    public void Dispose()
    {
        _directory.Delete(true);
    }

    /// <summary>
    ///     A complete set opens from Disk 1 as the installer: three files under ARENA/, the release's own size, and the
    ///     bytes placed in the volumes. Near misses: volumes taken in name order (ONE.DAT and TWO.DAT would list first,
    ///     without their folder); ARENA.TDS from the first image in name order (the decoy 9,999 fails the sum).
    /// </summary>
    [Fact]
    public void CompleteSet_Disk1OpensAsTheInstaller()
    {
        using var backend = FatImageBackend.TryOpen(ArenaFloppyFixture.WriteImages(_directory.FullName));

        var installer = Assert.IsType<ArenaInstallerBackend>(backend);
        Assert.Equal("Install Utility (Arena)", installer.FormatName);
        Assert.Equal(ArenaFloppyFixture.ContainerSize, installer.ContainerSizeBytes);
        var entries = installer.ListFiles();
        Assert.Equal(ArenaFloppyFixture.InstalledPaths, entries.Select(entry => entry.FullPath));
        Assert.Equal(ArenaFloppyFixture.BigPayload(), installer.Extract(entries[0]));
        Assert.Equal(OneZeroByte, installer.Extract(entries[1]));
        Assert.Equal(OneZeroByte, installer.Extract(entries[2]));
    }

    /// <summary>
    ///     The floppy route and the path route (the same volumes as loose files, opened by ARENA.H1) give the same
    ///     archive: the same entries with the same paths, sizes, offsets and compressed flags, the same bytes, the same
    ///     release size. The inputs are independent of the code, so agreement is meaningful; each side is also pinned
    ///     to the placed bytes above. Near miss: a TryReadVolumes split that read the parts in another order or
    ///     dropped one.
    /// </summary>
    [Fact]
    public void CompleteSet_AgreesWithThePathRoute()
    {
        var images = Directory.CreateDirectory(Path.Combine(_directory.FullName, "images")).FullName;
        var loose = Directory.CreateDirectory(Path.Combine(_directory.FullName, "loose")).FullName;
        using var fromImages = ArchiveReader.Open(ArenaFloppyFixture.WriteImages(images));
        using var fromFiles = ArchiveReader.Open(ArenaFloppyFixture.WriteLooseFiles(loose));

        Assert.Equal(fromFiles.FormatName, fromImages.FormatName);
        Assert.Equal(fromFiles.ContainerSizeBytes, fromImages.ContainerSizeBytes);
        var expected = fromFiles.ListFiles();
        var actual = fromImages.ListFiles();
        Assert.Equal(ArenaFloppyFixture.InstalledPaths, expected.Select(entry => entry.FullPath));
        Assert.Equal(expected.Count, actual.Count);
        for (var i = 0; i < expected.Count; i++)
        {
            Assert.Equal(expected[i].FullPath, actual[i].FullPath);
            Assert.Equal(expected[i].Size, actual[i].Size);
            Assert.Equal(expected[i].Offset, actual[i].Offset);
            Assert.Equal(expected[i].Compressed, actual[i].Compressed);
            Assert.Equal(fromFiles.Extract(expected[i]), fromImages.Extract(actual[i]));
        }
    }

    /// <summary>
    ///     With Disk 2 missing, Disk 1 lists its own files and names the volume no image holds, though Disk 3 is
    ///     there. Near miss: a set that skips a missing volume and reads on (ARENA.H3 would follow ARENA.H1).
    /// </summary>
    [Fact]
    public void MiddleDiskMissing_Disk1ListsItsOwnFilesAndNamesTheVolume()
    {
        using var backend = FatImageBackend.TryOpen(ArenaFloppyFixture.WriteImages(_directory.FullName, 2));

        var floppy = Assert.IsType<FatImageBackend>(backend);
        Assert.Equal(Disk1OwnFiles, floppy.ListFiles().Select(entry => entry.FullPath));
        Assert.Equal(SecondVolume, floppy.ArenaSetNotFound);
        Assert.False(floppy.ArenaSetUnreadable);
    }

    /// <summary>With the last disk missing, the third volume is named. Near miss: always naming volume 2.</summary>
    [Fact]
    public void LastDiskMissing_NamesTheThirdVolume()
    {
        using var backend = FatImageBackend.TryOpen(ArenaFloppyFixture.WriteImages(_directory.FullName, 3));

        var floppy = Assert.IsType<FatImageBackend>(backend);
        Assert.Equal(ThirdVolume, floppy.ArenaSetNotFound);
        Assert.False(floppy.ArenaSetUnreadable);
    }

    /// <summary>Disk 1 alone is a plain floppy that names the second volume.</summary>
    [Fact]
    public void Disk1Alone_IsAPlainFloppyNamingTheSecondVolume()
    {
        using var backend = FatImageBackend.TryOpen(ArenaFloppyFixture.WriteImages(_directory.FullName, 2, 3));

        var floppy = Assert.IsType<FatImageBackend>(backend);
        Assert.Equal(Disk1OwnFiles, floppy.ListFiles().Select(entry => entry.FullPath));
        Assert.Equal(SecondVolume, floppy.ArenaSetNotFound);
    }

    /// <summary>
    ///     Another disk of the set opened directly lists its own files and names nothing: it anchors no release. Near
    ///     miss: any floppy holding an ARENA volume taken for an anchor.
    /// </summary>
    [Fact]
    public void OtherDisk_IsAPlainFloppy()
    {
        ArenaFloppyFixture.WriteImages(_directory.FullName);
        using var backend = FatImageBackend.TryOpen(ArenaFloppyFixture.ImagePath(_directory.FullName, 2));

        var floppy = Assert.IsType<FatImageBackend>(backend);
        Assert.Equal(Disk2OwnFiles, floppy.ListFiles().Select(entry => entry.FullPath));
        Assert.Empty(floppy.ArenaSetNotFound);
    }

    /// <summary>
    ///     A complete set whose data does not parse (Disk 2's block declares 64 bytes where 4 follow) names no volume:
    ///     the images could not be read as the installer. Near miss: the old rule, which named the next volume number
    ///     (ARENA.H4, ARENA.4), held by no image and not the cause.
    /// </summary>
    [Fact]
    public void DamagedDataVolume_IsUnreadable_AndNamesNothing()
    {
        var disk1 = ArenaFloppyFixture.WriteImages(_directory.FullName);
        ArenaFloppyFixture.DamageDataVolume(_directory.FullName, 2);
        using var backend = FatImageBackend.TryOpen(disk1);

        var floppy = Assert.IsType<FatImageBackend>(backend);
        Assert.Empty(floppy.ArenaSetNotFound);
        Assert.True(floppy.ArenaSetUnreadable);
        Assert.Equal(Disk1OwnFiles, floppy.ListFiles().Select(entry => entry.FullPath));
    }

    /// <summary>
    ///     Every volume present and no ARENA.TDS on any image: ARENA.TDS alone is named. Near miss: the old rule,
    ///     which named ARENA.H4, ARENA.4 and ARENA.TDS.
    /// </summary>
    [Fact]
    public void NoTotalSize_NamesArenaTdsAlone()
    {
        using var backend = FatImageBackend.TryOpen(
            ArenaFloppyFixture.WriteImagesWithoutTotalSize(_directory.FullName));

        var floppy = Assert.IsType<FatImageBackend>(backend);
        Assert.Equal(TotalSizeOnly, floppy.ArenaSetNotFound);
        Assert.False(floppy.ArenaSetUnreadable);
    }

    /// <summary>
    ///     Disk 2 held open by another program (here the test's own handle, FileShare.None) while the set is read:
    ///     the set is unreadable and no volume is named, since the image that could not be opened may hold it. Near
    ///     miss: the old rule, "no floppy image beside it holds ARENA.H2, ARENA.2", untrue here. Windows only (a
    ///     sharing violation).
    /// </summary>
    [Fact]
    public void SiblingHeldOpen_IsUnreadable_AndNamesNothing()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "File sharing locks are a Windows behavior.");
        var disk1 = ArenaFloppyFixture.WriteImages(_directory.FullName);
        using (new FileStream(ArenaFloppyFixture.ImagePath(_directory.FullName, 2), FileMode.Open, FileAccess.Read,
                   FileShare.None))
        {
            using var backend = FatImageBackend.TryOpen(disk1);

            var floppy = Assert.IsType<FatImageBackend>(backend);
            Assert.Empty(floppy.ArenaSetNotFound);
            Assert.True(floppy.ArenaSetUnreadable);
        }
    }

    /// <summary>
    ///     After an INCOMPLETE set (Disk 2 missing) and an UNREADABLE one (Disk 2 damaged), no image beside Disk 1
    ///     stays open while Disk 1's backend is alive, and Disk 1 itself closes with the backend. Near miss: a
    ///     sibling left open on the failure paths (an exclusive open fails on Windows).
    /// </summary>
    /// <param name="damaged">True for the unreadable set, false for the incomplete one.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedSet_LeavesNoSiblingOpen(bool damaged)
    {
        var disk1 = damaged
            ? ArenaFloppyFixture.WriteImages(_directory.FullName)
            : ArenaFloppyFixture.WriteImages(_directory.FullName, 2);
        if (damaged)
        {
            ArenaFloppyFixture.DamageDataVolume(_directory.FullName, 2);
        }

        var backend = FatImageBackend.TryOpen(disk1);
        try
        {
            Assert.IsType<FatImageBackend>(backend);
            int[] siblings = damaged ? [2, 3] : [3];
            foreach (var disk in siblings)
            {
                using var sibling = new FileStream(ArenaFloppyFixture.ImagePath(_directory.FullName, disk),
                    FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                Assert.Equal(1_474_560L, sibling.Length);
            }
        }
        finally
        {
            backend?.Dispose();
        }

        using var anchor = new FileStream(disk1, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.Equal(1_474_560L, anchor.Length);
    }

    /// <summary>
    ///     Once the installer is open, no image stays open: the installer holds arrays only. Near miss: the anchor or a
    ///     sibling image left open (an exclusive open fails on Windows).
    /// </summary>
    [Fact]
    public void CompleteSet_LeavesNoImageOpen()
    {
        using var backend = FatImageBackend.TryOpen(ArenaFloppyFixture.WriteImages(_directory.FullName));
        Assert.IsType<ArenaInstallerBackend>(backend);

        for (var disk = 1; disk <= 3; disk++)
        {
            using var exclusive = new FileStream(ArenaFloppyFixture.ImagePath(_directory.FullName, disk),
                FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            Assert.Equal(1_474_560L, exclusive.Length);
        }
    }
}
