using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Vfs;

/// <summary>
///     The packed-file rule (<see cref="ClassicPackedArchive" />) over a synthetic ARENA2 whose PACKED.DAT holds
///     ARCH3D.BSA and DAGGER.SND, as the Daggerfall 1.0 CD's does: the container beside the missing loose file is found
///     by the archive's name, a loose file always wins, and the entry is decoded and opened in memory.
/// </summary>
public sealed class ClassicPackedArchiveTests : IDisposable
{
    private static readonly byte[] Arch3D = DaggerfallSoundFileTests.Archive((451, [0x11, 0x12]), (7, [0xAA]));

    private static readonly byte[] Sounds = DaggerfallSoundFileTests.Archive((19, [0x80, 0x80, 0x80]), (7, [0x55]));

    private static readonly string[] Arch3DNames = ["451", "7"];

    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-classic-packed-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>
    ///     A PACKED.DAT holding both files, as the CD's: the 1.0 CD's container lists them under ARENA2/.
    /// </summary>
    internal static byte[] PackedDat()
    {
        return DaggerfallPackedArchiveTests.BuildContainer("ARENA2", [("ARCH3D.BSA", Arch3D), ("DAGGER.SND", Sounds)]);
    }

    /// <summary>
    ///     The archive's name (any case) finds the container beside where the loose file would be; the source names the
    ///     entry as the container lists it, and its label ends in the archive's own file name. A name no profile packs,
    ///     and a name with a directory in it, find nothing.
    /// </summary>
    [Fact]
    public void Find_NamesTheContainerBesideTheMissingFile()
    {
        var directory = Arena2();

        var source = ClassicPackedArchive.Find(directory, "arch3d.bsa");

        Assert.NotNull(source);
        Assert.Equal(Path.Combine(directory, "PACKED.DAT"), source.ContainerPath);
        Assert.Equal("ARENA2/ARCH3D.BSA", source.EntryPath);
        Assert.Equal(source.ContainerPath + "|ARENA2/ARCH3D.BSA", source.Label);
        Assert.Equal("ARCH3D.BSA", Path.GetFileName(source.Label));
        Assert.Null(ClassicPackedArchive.Find(directory, "BLOCKS.BSA"));
        Assert.Null(ClassicPackedArchive.Find(directory, @"ARENA2\ARCH3D.BSA"));
    }

    /// <summary>
    ///     A loose ARCH3D.BSA wins over the packed one, while DAGGER.SND, still only packed, is served from the
    ///     container. Near miss: serving the packed copy over the 1997 re-press's loose file.
    /// </summary>
    [Fact]
    public void Find_LooseFileWins()
    {
        var directory = Arena2();
        File.WriteAllBytes(Path.Combine(directory, "ARCH3D.BSA"), Arch3D);

        Assert.Null(ClassicPackedArchive.Find(directory, "ARCH3D.BSA"));
        Assert.NotNull(ClassicPackedArchive.Find(directory, "DAGGER.SND"));
    }

    /// <summary>
    ///     The entry's bytes are the file the container was built from, byte for byte; a PACKED.DAT that no archive
    ///     reader opens (three junk bytes) is still found as the container, and holds nothing.
    /// </summary>
    [Fact]
    public void TryRead_ReturnsTheEntryBytes_AndNothingForJunk()
    {
        var directory = Arena2();
        var junk = Path.Combine(_folder, "junk");
        Directory.CreateDirectory(junk);
        File.WriteAllBytes(Path.Combine(junk, "PACKED.DAT"), [0x56, 0x49, 0x44]);

        Assert.Equal(Sounds, ClassicPackedArchive.TryRead(ClassicPackedArchive.Find(directory, "DAGGER.SND")!));
        var junkSource = ClassicPackedArchive.Find(junk, "DAGGER.SND");
        Assert.NotNull(junkSource);
        Assert.Null(ClassicPackedArchive.TryRead(junkSource));
    }

    /// <summary>
    ///     A null read names its cause, one text per cause: a container no archive reader opens (three junk bytes)
    ///     gives "no archive reader opens it", a container that opens without the entry gives "it holds no
    ///     DAGGER.SND", and a read gives none. Describe puts the container's path before it. Near miss: one text for
    ///     both causes (the package as first staged said "it holds no DAGGER.SND" of a container it never opened).
    /// </summary>
    [Fact]
    public void TryRead_NamesTheCauseOfANull()
    {
        var junk = Path.Combine(_folder, "junk");
        Directory.CreateDirectory(junk);
        File.WriteAllBytes(Path.Combine(junk, "PACKED.DAT"), [0x56, 0x49, 0x44]);
        var archOnly = Path.Combine(_folder, "arch-only");
        Directory.CreateDirectory(archOnly);
        File.WriteAllBytes(Path.Combine(archOnly, "PACKED.DAT"),
            DaggerfallPackedArchiveTests.BuildContainer("ARENA2", [("ARCH3D.BSA", Arch3D)]));
        var junkSource = ClassicPackedArchive.Find(junk, "DAGGER.SND")!;
        var archOnlySource = ClassicPackedArchive.Find(archOnly, "DAGGER.SND")!;

        Assert.Null(ClassicPackedArchive.TryRead(junkSource, out var unread));
        Assert.Equal("no archive reader opens it", unread);
        Assert.Equal(junkSource.ContainerPath + " does not read: no archive reader opens it",
            ClassicPackedArchive.Describe(junkSource, unread!));
        Assert.Null(ClassicPackedArchive.TryRead(archOnlySource, out var absent));
        Assert.Equal("it holds no DAGGER.SND", absent);
        Assert.Equal(Arch3D, ClassicPackedArchive.TryRead(ClassicPackedArchive.Find(archOnly, "ARCH3D.BSA")!,
            out var none));
        Assert.Null(none);
    }

    /// <summary>The packed ARCH3D.BSA opens in memory as the numbered XnGine BSA it is, its records by id.</summary>
    [Fact]
    public void TryOpen_OpensTheEntryInMemory()
    {
        var directory = Arena2();

        using var reader = ClassicPackedArchive.TryOpen(ClassicPackedArchive.Find(directory, "ARCH3D.BSA")!);

        Assert.NotNull(reader);
        Assert.Equal("BSA (XnGine, numbered)", reader.FormatName);
        Assert.Equal(Arch3DNames, reader.ListFiles().Select(static entry => entry.FullPath));
    }

    private string Arena2()
    {
        var directory = Path.Combine(_folder, "ARENA2");
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(Path.Combine(directory, "PACKED.DAT"), PackedDat());
        return directory;
    }
}
