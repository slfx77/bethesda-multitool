using System.IO.Compression;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins where the classic previews read companion archives from, on synthetic directory trees.
///     <para>
///         ⛔ Explore opens Daggerfall at <c>DF\DAGGER</c> and Battlespire at the directory holding
///         <c>GAMEDATA</c>, and the previews read the archives from that root, where neither game keeps
///         them, so every block and campaign level resolved nothing. The rule must read the profile's loose
///         root under an opened install root, keep an opened archive's own directory, and never walk above an
///         opened directory. The Bucket-B tests in <c>ClassicLevelPreviewSourceTests</c> run the same rule
///         against the real installs.
///     </para>
///     <para>
///         ⛔ Redguard's data root is found by walking UP to <c>WORLD.INI</c>, and from a Steam install opened at its
///         wrapper folder the opened directory is one level ABOVE the game, so the walk met nothing and every map
///         resolved no geometry. <see cref="ClassicCompanionDirectory.LooseFilePath" /> starts the walk at the map's
///         own file instead; <c>ClassicLevelPreviewSourceRedguardTests</c> runs it against the real install.
///     </para>
/// </summary>
public sealed class ClassicCompanionDirectoryTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-companion-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData(BethesdaGame.Daggerfall, "ARENA2")]
    [InlineData(BethesdaGame.Battlespire, "GAMEDATA")]
    public void AnOpenedInstallRootReadsArchivesFromTheProfilesLooseRoot(BethesdaGame game, string looseRoot)
    {
        var archives = Directory.CreateDirectory(Path.Combine(_root, looseRoot)).FullName;

        Assert.Equal(archives, ClassicCompanionDirectory.ArchiveDirectory(_root, GameProfiles.For(game)));

        // The opened directory itself is still what Redguard and Arena walk from.
        Assert.Equal(_root, ClassicCompanionDirectory.SourceDirectory(_root));
    }

    [Fact]
    public void AnInstallRootWithoutItsLooseRootKeepsTheRoot()
    {
        // No ARENA2 under the opened directory: fall back to it rather than name a directory that is not there.
        Assert.Equal(_root, ClassicCompanionDirectory.ArchiveDirectory(_root, GameProfiles.For(BethesdaGame.Daggerfall)));
    }

    [Theory]
    [InlineData(BethesdaGame.Redguard)]
    [InlineData(BethesdaGame.Arena)]
    public void AProfileWithNoLooseRootKeepsTheOpenedDirectory(BethesdaGame game)
    {
        // Redguard's 3dart and Arena's GLOBAL.BSA are found by walking from the opened directory, so a
        // subdirectory that happens to carry another game's loose-root name must not redirect them.
        Directory.CreateDirectory(Path.Combine(_root, "ARENA2"));
        Directory.CreateDirectory(Path.Combine(_root, "GAMEDATA"));

        Assert.Equal(_root, ClassicCompanionDirectory.ArchiveDirectory(_root, GameProfiles.For(game)));
    }

    [Fact]
    public void APlainFolderKeepsTheOpenedDirectory()
    {
        // A folder opened without a recognised game has no profile, so nothing names a loose root.
        Directory.CreateDirectory(Path.Combine(_root, "ARENA2"));

        Assert.Equal(_root, ClassicCompanionDirectory.ArchiveDirectory(_root, null));
    }

    [Fact]
    public void AnOpenedArchiveKeepsTheDirectoryItSitsIn()
    {
        // The archive route: BLOCKS.BSA opened on its own, ARCH3D.BSA beside it. The profile must not move the
        // lookup into a nested ARENA2, even when one exists.
        var arena2 = Directory.CreateDirectory(Path.Combine(_root, "ARENA2")).FullName;
        Directory.CreateDirectory(Path.Combine(arena2, "ARENA2"));
        var blocks = Path.Combine(arena2, "BLOCKS.BSA");
        File.WriteAllBytes(blocks, [0]);

        Assert.Equal(arena2, ClassicCompanionDirectory.ArchiveDirectory(blocks, GameProfiles.For(BethesdaGame.Daggerfall)));
        Assert.Equal(arena2, ClassicCompanionDirectory.SourceDirectory(blocks));
    }

    [Fact]
    public void TheSourceDirectoryOfAnOpenedDirectoryIsNeverItsParent()
    {
        // ⛔ Taking the parent of a DIRECTORY source walks above the install, which is how a Redguard root once
        // lost its 3dart.
        var redguard = Directory.CreateDirectory(Path.Combine(_root, "Redguard")).FullName;

        Assert.Equal(redguard, ClassicCompanionDirectory.SourceDirectory(redguard));
    }

    private static AssetNode? FindLeaf(AssetNode node, string name)
    {
        if (node.Kind != AssetNodeKind.Folder && node.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
        {
            return node;
        }

        foreach (var child in node.Children)
        {
            if (FindLeaf(child, name) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    [Fact]
    public void AMapUnderAnOpenedWrapperFolderNamesItsOwnFile_WhichReachesTheDataRoot()
    {
        // The Steam layout Explore opens as a plain folder: the wrapper holds the install one level DOWN.
        var wrapper = Directory.CreateDirectory(Path.Combine(_root, "The Elder Scrolls Adventures Redguard")).FullName;
        var install = Directory.CreateDirectory(Path.Combine(wrapper, "Redguard")).FullName;
        var maps = Directory.CreateDirectory(Path.Combine(install, "maps")).FullName;
        File.WriteAllBytes(Path.Combine(install, RedguardLevelLoader.RegistryFileName), [0]);
        var map = Path.Combine(maps, "ISLAND.RGM");
        File.WriteAllBytes(map, [1, 2, 3]);

        using var session = AssetBrowseSession.OpenFolder(wrapper);
        var node = FindLeaf(session.Root, "ISLAND.RGM");
        Assert.NotNull(node);
        Assert.Equal(@"Redguard\maps\ISLAND.RGM", node.VirtualPath);

        var file = ClassicCompanionDirectory.LooseFilePath(session, node);
        Assert.Equal(map, file);
        Assert.Equal(install, RedguardLevelLoader.FindDataRoot(file!));

        // ⛔ The control: the walk the preview made before, from the opened directory, never meets WORLD.INI here.
        var opened = ClassicCompanionDirectory.SourceDirectory(session.SourcePath);
        Assert.Equal(wrapper, opened);
        Assert.Null(RedguardLevelLoader.FindDataRoot(opened!));

        // A folder has no file of its own.
        Assert.Null(ClassicCompanionDirectory.LooseFilePath(session, session.Root));
    }

    [Fact]
    public void AnEntryReadOutOfAnArchiveHasNoFileOfItsOwn()
    {
        var archive = Path.Combine(_root, "maps.zip");
        using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create))
        using (var stream = zip.CreateEntry("maps/ISLAND.RGM").Open())
        {
            stream.Write("RGM"u8);
        }

        // A loose copy sits exactly where joining the archive's directory to the entry's path would point, so a rule
        // that joined paths instead of asking which layer holds the entry would hand it back.
        var decoy = Directory.CreateDirectory(Path.Combine(_root, "maps")).FullName;
        File.WriteAllBytes(Path.Combine(decoy, "ISLAND.RGM"), [4]);

        using var session = AssetBrowseSession.OpenArchive(archive);
        var node = FindLeaf(session.Root, "ISLAND.RGM");
        Assert.NotNull(node);

        Assert.Null(ClassicCompanionDirectory.LooseFilePath(session, node));
    }
}
