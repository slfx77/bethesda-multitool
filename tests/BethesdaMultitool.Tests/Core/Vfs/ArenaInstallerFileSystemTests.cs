using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Vfs;

/// <summary>
///     The Arena v1.04 installer mounts as the directory it installs (<see cref="ArenaInstallerFileSystem" />): every file
///     reads as <see cref="ArenaLevelLibrary" /> reads the installed directory, the loose files before GLOBAL.BSA.
/// </summary>
public sealed class ArenaInstallerFileSystemTests
{
    /// <summary>
    ///     Both the extracted first volume and Disk 1 list the installed directory's files and GLOBAL.BSA's entries at the
    ///     root, each name once, each read as the installed directory reads it. MAGE1.MIF is loose (one level) and archived
    ///     (two levels): the loose copy wins.
    /// </summary>
    /// <param name="image">Open Disk 1's image rather than ARENA.H1.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InstallerMountsItsDirectoryWithGlobalBsaUnderTheLooseFiles(bool image)
    {
        using var install = ArenaWorldTestData.CreateInstall();
        install.Write("TEMPLATE.DAT", Encoding.Latin1.GetBytes(ArenaDiscTestData.TemplateText));
        using var packed = new ArenaInstallerInstallFixture(install.Root);
        using var installed = ArenaLevelLibrary.Open(ArchiveReader.Opener, install.Root);
        using var global = new ArchiveFileSystem(Path.Combine(install.Root, ArenaLevelLibrary.GlobalArchiveName));
        var expected = Directory.EnumerateFiles(install.Root).Select(Path.GetFileName).OfType<string>()
            .Concat(global.EnumerateFiles().Select(static entry => entry.Path))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        using var files = GameFileSystem.OpenArchive(image ? packed.Image : packed.Anchor);

        var mount = Assert.IsType<ArenaInstallerFileSystem>(files);
        var listed = mount.EnumerateFiles().Select(static entry => entry.Path).ToList();
        Assert.Equal(listed.Count, listed.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.True(expected.SetEquals(listed), string.Join(", ", listed));
        foreach (var name in expected)
        {
            Assert.Equal(installed.ReadFile(name, out _), mount.TryReadAllBytes(name));
        }

        Assert.Equal(ArenaWorldTestData.Mage(levels: 1), mount.TryReadAllBytes("MAGE1.MIF"));
        Assert.Equal(mount.Label, mount.TryStat("PAL.COL")!.Source);
        Assert.EndsWith("!ARENA/GLOBAL.BSA", mount.TryStat("FLOOR.IMG")!.Source, StringComparison.OrdinalIgnoreCase);
        Assert.Null(mount.TryReadAllBytesBounded("PAL.COL", 10));
        Assert.Equal("PAL.COL", mount.TryReadAllBytesBounded("PAL.COL", 1 << 20)!.Entry.Path);
        Assert.Null(mount.TryStat(@"ARENA\PAL.COL"));
        var page = mount.EnumerateFilesBounded(null, 2);
        Assert.True(page.IsTruncated);
        Assert.Equal(2, page.Entries.Count);
    }

    /// <summary>An installer whose directory holds no GLOBAL.BSA keeps its plain listing, under the directory record.</summary>
    [Fact]
    public void InstallerWithoutGlobalBsaStaysThePlainArchive()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-arena-installer-plain-");
        try
        {
            var path = ArenaFloppyFixture.WriteImages(directory.FullName);
            using var files = GameFileSystem.OpenArchive(path);
            Assert.IsType<ArchiveFileSystem>(files);
            Assert.Contains(files.EnumerateFiles(), static entry => VfsPath.Comparer.Equals(entry.Path, @"ARENA\BIG.DAT"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>
    ///     Explore's session over Disk 1 decodes a GLOBAL.BSA image with the installed PAL.COL, as <c>sprite render</c>
    ///     decodes the same entry of the installed directory's GLOBAL.BSA with the PAL.COL beside it. Before the mount, the
    ///     installer's session listed GLOBAL.BSA only as an archive, with no FLOOR.IMG node to decode.
    /// </summary>
    [Fact]
    public void ExploreDecodesAnArchivedImageWithTheInstalledPalette()
    {
        using var install = ArenaWorldTestData.CreateInstall();
        install.Write("TEMPLATE.DAT", Encoding.Latin1.GetBytes(ArenaDiscTestData.TemplateText));
        using var packed = new ArenaInstallerInstallFixture(install.Root);
        var cli = SpriteRenderPipeline.Decode(Path.Combine(install.Root, ArenaLevelLibrary.GlobalArchiveName), "FLOOR.IMG");

        using var session = AssetBrowseSession.TryOpenGameArchive(packed.Image,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(session);
        Assert.Equal(BethesdaGame.Arena, session.Profile!.Game);
        var node = session.Root.Children.Single(static child =>
            child.Name.Equals("FLOOR.IMG", StringComparison.OrdinalIgnoreCase));
        var frames = AssetImageDecoding.TryDecodeFrames(session, node);
        Assert.NotNull(frames);
        Assert.Equal(cli.Frames.Count, frames.Count);
        for (var index = 0; index < frames.Count; index++)
        {
            Assert.Equal((cli.Frames[index].Texture.Width, cli.Frames[index].Texture.Height),
                (frames[index].Width, frames[index].Height));
            Assert.Equal(cli.Frames[index].Texture.Pixels, frames[index].Rgba);
        }
    }
}
