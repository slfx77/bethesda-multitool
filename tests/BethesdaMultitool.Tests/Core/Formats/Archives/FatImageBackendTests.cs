using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.DiscImage;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Archives;

/// <summary>
///     The floppy archive adapter over Shared's FAT12 reader and BMT's recognition gate, on an image written byte by
///     byte (<see cref="FloppyImageBuilder" />): a volume label, a deleted record and a long-name slot that list
///     nothing, README.TXT (5 bytes, cluster 2), BIG.BIN (1,000 bytes in clusters 5 then 3: a chain that runs
///     backward), EMPTY.DAT (0 bytes, no cluster) and SUB (cluster 6) holding C.DAT (600 bytes, clusters 7 and 8).
///     Every expected byte is a payload the test placed, so the checks hold against independent values.
/// </summary>
public sealed class FatImageBackendTests : IDisposable
{
    /// <summary>The files in the reader's authored order, joined with '/' as every backend joins folders.</summary>
    private static readonly string[] ExpectedPaths = ["README.TXT", "BIG.BIN", "EMPTY.DAT", "SUB/C.DAT"];

    private static readonly string[] ExpectedFolders = ["", "", "", "SUB"];

    private static readonly string[] ExpectedExtensions = [".txt", ".bin", ".dat", ".dat"];

    private static readonly long[] ExpectedSizes = [5, 1_000, 0, 600];

    private static readonly byte[] Readme = "HELLO"u8.ToArray();

    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("bmt-floppy-");

    public void Dispose()
    {
        _directory.Delete(true);
    }

    /// <summary>
    ///     A plain floppy lists its files under their DOS short names, folders joined with '/', extensions in lower
    ///     case, and none of the records that are no file. Near misses: listing the label, the deleted record or the
    ///     long-name slot (an extra path), a directory listed as an entry, a backslash join.
    /// </summary>
    [Fact]
    public void TryOpen_PlainFloppy_ListsItsFilesByShortName()
    {
        using var backend = FatImageBackend.TryOpen(WriteFixture("plain.ima"));

        var floppy = Assert.IsType<FatImageBackend>(backend);
        Assert.Equal("FAT12 floppy image", floppy.FormatName);
        Assert.Equal("DOS", floppy.PlatformLabel);
        Assert.Equal(4, floppy.TotalFiles);
        Assert.Empty(floppy.ArenaSetNotFound);
        var entries = floppy.ListFiles();
        Assert.Equal(ExpectedPaths, entries.Select(entry => entry.FullPath));
        Assert.Equal(ExpectedFolders, entries.Select(entry => entry.FolderPath));
        Assert.Equal(ExpectedExtensions, entries.Select(entry => entry.Extension));
        Assert.Equal(ExpectedSizes, entries.Select(entry => entry.Size));
        Assert.Equal(ExpectedPaths, floppy.EnumerateFilePaths());
    }

    /// <summary>
    ///     Extraction returns exactly the declared bytes, read across the chain in chain order. Near misses: a read
    ///     that stops at the first cluster (512 of BIG.BIN's 1,000 bytes), one that returns the cluster slack
    ///     (1,024), one that reads clusters 5 and 6 contiguously instead of following the FAT to cluster 3.
    /// </summary>
    [Fact]
    public void Extract_ReturnsExactlyTheDeclaredBytes()
    {
        using var backend = FatImageBackend.TryOpen(WriteFixture("extract.ima"));
        Assert.NotNull(backend);
        var entries = backend.ListFiles();

        Assert.Equal(Readme, backend.Extract(entries[0]));
        Assert.Equal(Pattern(1_000, 13, 1), backend.Extract(entries[1]));
        Assert.Empty(backend.Extract(entries[2]));
        Assert.Equal(Pattern(600, 29, 7), backend.Extract(entries[3]));
    }

    /// <summary>
    ///     The probe chain reaches the floppy step: <c>archive list</c>, <c>find</c> and Explore all open through
    ///     ArchiveReader. Near miss: a .ima falling through to the chain's last word ("does not open as any archive or
    ///     disc image this app reads").
    /// </summary>
    [Fact]
    public void ArchiveReader_OpensAFloppyThroughTheProbeChain()
    {
        using var handle = ArchiveReader.Open(WriteFixture("chain.IMA"));

        Assert.Equal("FAT12 floppy image", handle.FormatName);
        Assert.Equal(4, handle.TotalFiles);
        Assert.Equal(Pattern(600, 29, 7), handle.ReadFile("SUB/C.DAT"));
    }

    /// <summary>
    ///     The backend owns the image: disposing it closes the reader's handle, so the file opens exclusively and an
    ///     extraction afterwards is refused. Near miss: a backend that leaves the image open (the exclusive open fails
    ///     on Windows).
    /// </summary>
    [Fact]
    public void Dispose_ClosesTheImage()
    {
        var path = WriteFixture("owned.ima");
        using var backend = FatImageBackend.TryOpen(path);
        Assert.NotNull(backend);
        var entry = backend.ListFiles()[0];
        backend.Dispose();

        using var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.Equal(1_474_560L, exclusive.Length);
        Assert.Throws<ObjectDisposedException>(() => backend.Extract(entry));
    }

    /// <summary>
    ///     The gate is exact before the reader is asked: a .img of a floppy length (Arena's and Daggerfall's picture
    ///     extension) and a .ima one byte longer than a standard floppy are never tried. Near misses: a gate on the
    ///     content alone, or on "about a floppy's size".
    /// </summary>
    [Fact]
    public void Gate_RefusesTheWrongExtensionAndTheWrongLength()
    {
        var picture = WriteFixture("TITLE.IMG");
        var longer = Path.Combine(_directory.FullName, "longer.ima");
        File.WriteAllBytes(longer, [.. Fixture().Bytes, 0x00]);

        using var asPicture = FatImageBackend.TryOpen(picture);
        using var asLonger = FatImageBackend.TryOpen(longer);

        Assert.False(FloppyImage.IsCandidate(picture));
        Assert.Null(asPicture);
        Assert.False(FloppyImage.IsCandidate(longer));
        Assert.Null(asLonger);
        Assert.True(FloppyImage.IsCandidate(WriteFixture("upper.IMA")));
    }

    /// <summary>
    ///     A .ima of a floppy's length that is no FAT12 volume (its boot signature broken) is "not a floppy": the step
    ///     returns null without throwing, and the chain goes on to the next step (here its last word, which names the
    ///     file in one sentence; the BSA fallback's "Invalid BSA magic" is gone from this path). Near misses: the
    ///     reader's InvalidDataException escaping the floppy step (its message would name FAT12); the old fallback's
    ///     message. A catch wider than InvalidDataException is LockedImage_ReportsTheIoError's.
    /// </summary>
    [Fact]
    public void NotFat12_FallsToTheNextProbeStep()
    {
        var fixture = Fixture();
        fixture.Bytes[510] = 0x00;
        var path = fixture.WriteTo(Path.Combine(_directory.FullName, "broken.ima"));

        using var asFloppy = FatImageBackend.TryOpen(path);

        Assert.True(FloppyImage.IsCandidate(path));
        Assert.Null(asFloppy);
        var error = Assert.Throws<InvalidDataException>(() =>
        {
            using var handle = ArchiveReader.Open(path);
        });
        Assert.Equal("'broken.ima' does not open as any archive or disc image this app reads.", error.Message);
    }

    /// <summary>
    ///     An I/O error on the chosen file is reported, not taken for "not a floppy": with the image held open by
    ///     another program (the test's own FileShare.None handle), the gate still passes (it reads only the length,
    ///     FloppyImage.IsCandidate: FileInfo.Exists and Length) and the reader's File.OpenRead fails with the sharing
    ///     violation, which the floppy step lets through. Near miss: a catch of IOException or a bare catch in
    ///     FloppyImage.TryOpen, which would return null and let the chain's last word report something else. Windows
    ///     only.
    /// </summary>
    [Fact]
    public void LockedImage_ReportsTheIoError()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "File sharing locks are a Windows behavior.");
        var path = WriteFixture("locked.ima");
        using var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        Assert.True(FloppyImage.IsCandidate(path));
        Assert.Throws<IOException>(() =>
        {
            using var opened = FatImageBackend.TryOpen(path);
        });
    }

    /// <summary>
    ///     Each of the five standard floppy lengths is tried, and neither neighbor by one byte is. Near miss: a typo in
    ///     any one length (the other tests use 1,474,560 bytes only). The content is zeros: only the gate is asked.
    /// </summary>
    /// <param name="length">A standard formatted floppy size in bytes.</param>
    [Theory]
    [InlineData(368_640)]
    [InlineData(737_280)]
    [InlineData(1_228_800)]
    [InlineData(1_474_560)]
    [InlineData(2_949_120)]
    public void Gate_TriesEachStandardLength_AndNotItsNeighbors(int length)
    {
        Assert.True(FloppyImage.IsCandidate(Sized("exact.ima", length)));
        Assert.False(FloppyImage.IsCandidate(Sized("shorter.ima", length - 1)));
        Assert.False(FloppyImage.IsCandidate(Sized("longer.ima", length + 1)));
    }

    private string Sized(string name, int length)
    {
        var path = Path.Combine(_directory.FullName, name);
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        file.SetLength(length);
        return path;
    }

    private string WriteFixture(string name)
    {
        return Fixture().WriteTo(Path.Combine(_directory.FullName, name));
    }

    private static FloppyImageBuilder Fixture()
    {
        var image = new FloppyImageBuilder();
        image.RootNonFile("FLOPPY", 0x08);
        image.RootFile("README.TXT", Readme, 2);
        image.RootDeleted("GONE.TXT", 40, 100);
        image.RootNonFile("LONGNAME", 0x0F);
        image.RootFile("BIG.BIN", Pattern(1_000, 13, 1), 5, 3);
        image.RootFile("EMPTY.DAT", []);
        image.RootDirectory("SUB", 6);
        image.FileIn(6, "C.DAT", Pattern(600, 29, 7), 7, 8);
        return image;
    }

    /// <summary>Byte i is (i x step + start) mod 256: known without any reader.</summary>
    private static byte[] Pattern(int length, int step, int start)
    {
        var bytes = new byte[length];
        for (var i = 0; i < length; i++)
        {
            bytes[i] = (byte)((i * step + start) & 0xFF);
        }

        return bytes;
    }
}
