using BethesdaMultitool.Core.AssetBrowse;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the containers <see cref="AssetTreeBuilder.Build" /> marks by name in a folder's tree (the nodes the Open
///     archive button and a double-click open): disc and floppy images, ARENA.H1, and an InstallShield set's header
///     beside its volumes, which stay the archives they are at HEAD (each opens the same set).
/// </summary>
public sealed class AssetTreeBuilderContainerTests
{
    private static readonly string[] Archives =
    [
        "ARENA.H1",
        "data1.hdr",
        "data1.cab",
        "data2.cab",
        "Disk1.ima",
        "disc.chd",
        "disc.xiso",
        "engine32.cab",
        "game.cue",
        "game.iso"
    ];

    private static readonly string[] Plain =
    [
        "ARENA.1",
        "ARENA.H2",
        "ARENA.TDS",
        "data2.hdr",
        "1.hdr",
        "game.bin"
    ];

    /// <summary>
    ///     One folder holding an InstallShield set, its engine cabinet, disc images, a CUE with its track and the Arena
    ///     floppy installer's files: every container is an archive and every file is listed. Near misses: a set rule
    ///     that hides or demotes the volumes (data1.cab, data2.cab would be plain: the route through a volume that
    ///     works at HEAD is gone); a header rule on any .hdr (data2.hdr, 1.hdr would be archives).
    /// </summary>
    [Fact]
    public void Folder_MarksEveryContainer_AndKeepsTheOtherMembersPlain()
    {
        using var fs = new FakeGameFileSystem(Archives.Concat(Plain).Select(name => (name, 1L)).ToArray());

        var root = AssetTreeBuilder.Build(fs, "root");

        Assert.Equal(Archives.Length + Plain.Length, root.Children.Count);
        foreach (var name in Archives)
        {
            Assert.Equal(AssetNodeKind.Archive, Kind(root, name));
        }

        foreach (var name in Plain)
        {
            Assert.Equal(AssetNodeKind.Raw, Kind(root, name));
        }
    }

    /// <summary>Names are compared ignoring case: an upper-case header and image are containers too.</summary>
    [Fact]
    public void ContainerNames_IgnoreCase()
    {
        using var fs = new FakeGameFileSystem(("DATA1.HDR", 1), ("GAME.ISO", 1), ("arena.h1", 1));

        var root = AssetTreeBuilder.Build(fs, "root");

        Assert.Equal(AssetNodeKind.Archive, Kind(root, "DATA1.HDR"));
        Assert.Equal(AssetNodeKind.Archive, Kind(root, "GAME.ISO"));
        Assert.Equal(AssetNodeKind.Archive, Kind(root, "arena.h1"));
    }

    private static AssetNodeKind Kind(AssetNode folder, string name) =>
        Assert.Single(folder.Children, child => child.Name == name).Kind;
}
