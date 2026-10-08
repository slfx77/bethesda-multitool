using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins what a tree leaf keeps from its VFS entry for the Details view: the source label of the layer that supplies
///     it, and the last write time only where the source states one. A loose listing states it from the FileInfo it
///     already reads; an archive entry has none, so its Date modified cell is empty and sorts last.
/// </summary>
public sealed class AssetNodeSourceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bmt-node-source-" + Guid.NewGuid().ToString("N"));

    /// <summary>Removes the loose fixture directories.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    /// <summary>A loose file keeps its root as source and its exact write time in UTC; synthesized folders keep neither.</summary>
    [Fact]
    public void Build_KeepsALooseFilesSourceAndWriteTime()
    {
        var stamp = new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc);
        var data = Write(@"Data\textures\a.dds", stamp);
        using var loose = new LooseFileSystem(data);

        var root = AssetTreeBuilder.Build(loose, "Data");
        var folder = Assert.Single(root.Children);
        var leaf = Assert.Single(folder.Children);

        Assert.Equal(Path.GetFullPath(data), leaf.Source);
        Assert.Equal(stamp, leaf.LastWriteTimeUtc);
        Assert.Equal(DateTimeKind.Utc, leaf.LastWriteTimeUtc!.Value.Kind);
        Assert.Equal(string.Empty, folder.Source);
        Assert.Null(folder.LastWriteTimeUtc);
        Assert.Equal(string.Empty, root.Source);
        Assert.Null(root.LastWriteTimeUtc);
        // A stat states the same time as the listing it complements.
        Assert.Equal(stamp, loose.TryStat(@"textures\a.dds")!.LastWriteTimeUtc);
    }

    /// <summary>An archive entry keeps the archive's label but states no write time.</summary>
    [Fact]
    public void Build_AnArchiveEntryHasASourceButNoWriteTime()
    {
        using var archive = new FakeGameFileSystem(("WALL.IMG", 10));

        var leaf = Assert.Single(AssetTreeBuilder.Build(archive, "GLOBAL.BSA").Children);

        Assert.Equal("fake", leaf.Source);
        Assert.Null(leaf.LastWriteTimeUtc);
    }

    /// <summary>In a layered source each file names the layer whose copy wins, with that copy's own write time.</summary>
    [Fact]
    public void Build_ALayeredSourceNamesTheWinningLayer()
    {
        var upperStamp = new DateTime(2010, 10, 19, 0, 0, 0, DateTimeKind.Utc);
        var lowerStamp = new DateTime(2008, 10, 28, 0, 0, 0, DateTimeKind.Utc);
        var upper = Write(@"upper\shared.txt", upperStamp);
        var lower = Write(@"lower\shared.txt", lowerStamp);
        Write(@"lower\only.txt", lowerStamp);
        using var layered = new LayeredGameFileSystem([new LooseFileSystem(upper), new LooseFileSystem(lower)]);

        var leaves = AssetTreeBuilder.Build(layered, "install").Children.ToDictionary(node => node.Name);

        Assert.Equal(Path.GetFullPath(upper), leaves["shared.txt"].Source);
        Assert.Equal(upperStamp, leaves["shared.txt"].LastWriteTimeUtc);
        Assert.Equal(Path.GetFullPath(lower), leaves["only.txt"].Source);
        Assert.Equal(lowerStamp, leaves["only.txt"].LastWriteTimeUtc);
    }

    /// <summary>Writes a small file with a chosen write time and returns the top directory under the fixture root.</summary>
    private string Write(string relative, DateTime lastWriteUtc)
    {
        var path = Path.Combine(_root, relative.Replace('\\', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[3]);
        File.SetLastWriteTimeUtc(path, lastWriteUtc);
        return Path.Combine(_root, relative.Split('\\')[0]);
    }
}
