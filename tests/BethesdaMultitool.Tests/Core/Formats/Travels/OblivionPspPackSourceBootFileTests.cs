using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     How an install serves its boot file (<see cref="OblivionPspPackSource.ReadBootFile()" />): from a tree and from the
///     same tree written as an ISO image, by exact path (<c>PSP_GAME/SYSDIR/EBOOT.BIN</c>, else <c>BOOT.BIN</c>; never the
///     firmware updater's <c>UPDATE/EBOOT.BIN</c>), within a size bound; and a pack opened by itself has no install to ask.
/// </summary>
public sealed class OblivionPspPackSourceBootFileTests : IDisposable
{
    private static readonly byte[] Filler = [1, 2, 3, 4, 5];

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bmt-psp-boot-{Guid.NewGuid():N}");

    public OblivionPspPackSourceBootFileTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
            // Temp cleanup only.
        }
    }

    /// <summary>
    ///     A tree with EBOOT.BIN: read, named, the bytes as stored; the source names the pack's file as its host and the
    ///     pack's length. Catches a source that never reads the boot file (NoInstall) and one that reads another file.
    /// </summary>
    [Fact]
    public void ATreeWithEboot_ReadsIt()
    {
        var eboot = OblivionPspStringFixtures.Ascii("ELF eboot");
        var tree = Tree("eboot", OblivionPspStringFixtures.Install(Pack(), eboot: eboot));

        using var pack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, tree);

        Assert.NotNull(pack);
        var boot = pack.ReadBootFile();
        Assert.Equal(OblivionPspBootFileState.Read, boot.State);
        Assert.Equal("EBOOT.BIN", boot.Name);
        Assert.Equal(eboot, boot.Bytes);
        Assert.Equal((long)eboot.Length, boot.Length);
        var packFile = Path.GetFullPath(OblivionPspStringFixtures.PackFile(tree));
        Assert.Equal(packFile, pack.HostFilePath);
        Assert.Equal(new FileInfo(packFile).Length, pack.Length);
    }

    /// <summary>BOOT.BIN alone is read (the 2007-1-11 build's name); a reader that knows only EBOOT.BIN says Absent.</summary>
    [Fact]
    public void ATreeWithBootBinOnly_ReadsIt()
    {
        var bootBin = OblivionPspStringFixtures.Ascii("boot bin");
        var tree = Tree("bootbin", OblivionPspStringFixtures.Install(Pack(), bootBin: bootBin));

        using var pack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, tree);

        Assert.NotNull(pack);
        var boot = pack.ReadBootFile();
        Assert.Equal(OblivionPspBootFileState.Read, boot.State);
        Assert.Equal("BOOT.BIN", boot.Name);
        Assert.Equal(bootBin, boot.Bytes);
    }

    /// <summary>With both, EBOOT.BIN is read (a reader that prefers BOOT.BIN, or the last found, fails).</summary>
    [Fact]
    public void ATreeWithBoth_ReadsEboot()
    {
        var eboot = OblivionPspStringFixtures.Ascii("eboot");
        var tree = Tree("both", OblivionPspStringFixtures.Install(Pack(), eboot: eboot,
            bootBin: OblivionPspStringFixtures.Ascii("boot bin")));

        using var pack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, tree);

        Assert.NotNull(pack);
        var boot = pack.ReadBootFile();
        Assert.Equal("EBOOT.BIN", boot.Name);
        Assert.Equal(eboot, boot.Bytes);
    }

    /// <summary>
    ///     Only the firmware updater's UPDATE/EBOOT.BIN: Absent. A search by file name would read the updater.
    /// </summary>
    [Fact]
    public void ATreeWithOnlyTheUpdater_HasNoBootFile()
    {
        var tree = Tree("update", OblivionPspStringFixtures.Install(Pack(),
            updateEboot: OblivionPspStringFixtures.Ascii("updater")));

        using var pack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, tree);

        Assert.NotNull(pack);
        var boot = pack.ReadBootFile();
        Assert.Equal(OblivionPspBootFileState.Absent, boot.State);
        Assert.Null(boot.Name);
        Assert.Null(boot.Bytes);
    }

    /// <summary>
    ///     The bound, through the internal overload: with 64 a 65-byte file is TooLarge (its length kept, nothing read)
    ///     and a 64-byte file is read. An off-by-one at the bound fails one of the two.
    /// </summary>
    [Fact]
    public void ABootFileOverTheBound_IsNotRead()
    {
        var over = Tree("over", OblivionPspStringFixtures.Install(Pack(), eboot: new byte[65]));
        var fits = Tree("fits", OblivionPspStringFixtures.Install(Pack(), eboot: new byte[64]));

        using var overPack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, over);
        using var fitsPack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, fits);

        Assert.NotNull(overPack);
        Assert.NotNull(fitsPack);
        var tooLarge = overPack.ReadBootFile(64);
        Assert.Equal(OblivionPspBootFileState.TooLarge, tooLarge.State);
        Assert.Equal(65L, tooLarge.Length);
        Assert.Equal("EBOOT.BIN", tooLarge.Name);
        Assert.Null(tooLarge.Bytes);
        Assert.Equal(OblivionPspBootFileState.Read, fitsPack.ReadBootFile(64).State);
    }

    /// <summary>
    ///     The same trees as ISO images give the same states, names and bytes, through the image's own lookup (a
    ///     different read path from the tree's). A source that serves the boot file from a tree only says NoInstall for an
    ///     image.
    /// </summary>
    [Fact]
    public void AnImage_GivesTheTreesBootFile()
    {
        var eboot = OblivionPspStringFixtures.Ascii("eboot in image");
        var bootBin = OblivionPspStringFixtures.Ascii("boot bin in image");

        var both = Image("both", OblivionPspStringFixtures.Install(Pack(), eboot: eboot, bootBin: bootBin));
        var bootOnly = Image("bootonly", OblivionPspStringFixtures.Install(Pack(), bootBin: bootBin));
        var updater = Image("updater", OblivionPspStringFixtures.Install(Pack(),
            updateEboot: OblivionPspStringFixtures.Ascii("updater")));
        var large = Image("large", OblivionPspStringFixtures.Install(Pack(), eboot: new byte[65]));

        using (var pack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, both))
        {
            Assert.NotNull(pack);
            var boot = pack.ReadBootFile();
            Assert.Equal(OblivionPspBootFileState.Read, boot.State);
            Assert.Equal("EBOOT.BIN", boot.Name);
            Assert.Equal(eboot, boot.Bytes);
            Assert.Equal(Path.GetFullPath(both), pack.HostFilePath);
        }

        using (var pack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, bootOnly))
        {
            Assert.NotNull(pack);
            var boot = pack.ReadBootFile();
            Assert.Equal(OblivionPspBootFileState.Read, boot.State);
            Assert.Equal("BOOT.BIN", boot.Name);
            Assert.Equal(bootBin, boot.Bytes);
        }

        using (var pack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, updater))
        {
            Assert.NotNull(pack);
            Assert.Equal(OblivionPspBootFileState.Absent, pack.ReadBootFile().State);
        }

        using (var pack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, large))
        {
            Assert.NotNull(pack);
            var boot = pack.ReadBootFile(64);
            Assert.Equal(OblivionPspBootFileState.TooLarge, boot.State);
            Assert.Equal(65L, boot.Length);
            Assert.Null(boot.Bytes);
        }
    }

    /// <summary>
    ///     A pack opened by itself, even the one inside a tree, has no install around it: NoInstall. A source that looks
    ///     for the tree around the pack's file would read the boot file here.
    /// </summary>
    [Fact]
    public void APackOpenedByItself_HasNoInstall()
    {
        var tree = Tree("alone", OblivionPspStringFixtures.Install(Pack(), eboot: OblivionPspStringFixtures.Ascii("eboot")));

        using var pack = OblivionPspPackSource.OpenFile(OblivionPspStringFixtures.PackFile(tree));

        var boot = pack.ReadBootFile();
        Assert.Equal(OblivionPspBootFileState.NoInstall, boot.State);
        Assert.Null(boot.Bytes);
    }

    /// <summary>
    ///     OpenInstall on a GR.ARC file opens it as a pack, before the image route (which would mount the pack as an
    ///     archive, find no PSP_GAME/USRDIR/GR.ARC inside it and answer null); on a directory without a pack, and on a path
    ///     that does not exist, it answers null.
    /// </summary>
    [Fact]
    public void OpenInstall_OnAPackFile_OpensIt_AndAnswersNullWithoutAPack()
    {
        var tree = Tree("probe", OblivionPspStringFixtures.Install(Pack(), eboot: OblivionPspStringFixtures.Ascii("eboot")));
        var packFile = OblivionPspStringFixtures.PackFile(tree);
        var empty = Directory.CreateDirectory(Path.Combine(_root, "empty")).FullName;

        using var pack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, packFile);
        using var withoutPack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, empty);
        using var missing = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, Path.Combine(_root, "missing"));

        Assert.NotNull(pack);
        Assert.Equal(Path.GetFullPath(packFile), pack.HostFilePath);
        Assert.Equal(OblivionPspBootFileState.NoInstall, pack.ReadBootFile().State);
        Assert.Null(withoutPack);
        Assert.Null(missing);
    }

    /// <summary>A disposed source refuses to read the boot file, as it refuses to read the pack.</summary>
    [Fact]
    public void ADisposedSource_RefusesTheBootFile()
    {
        var tree = Tree("disposed", OblivionPspStringFixtures.Install(Pack(), eboot: OblivionPspStringFixtures.Ascii("eboot")));
        using var pack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, tree);
        Assert.NotNull(pack);

        pack.Dispose();

        Assert.Throws<ObjectDisposedException>(() => pack.ReadBootFile());
    }

    private static byte[] Pack()
    {
        return OblivionPspFixtures.Pack(("Filler", Filler));
    }

    private string Tree(string name, Dictionary<string, byte[]> files)
    {
        return OblivionPspStringFixtures.WriteTree(Path.Combine(_root, name), files);
    }

    private string Image(string name, Dictionary<string, byte[]> files)
    {
        var path = Path.Combine(_root, name + ".iso");
        File.WriteAllBytes(path, BosLevelSceneDiscFixture.Build(files));
        return path;
    }
}
