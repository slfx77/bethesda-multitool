using BethesdaMultitool.Core.WorldData.ObjectLod;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using BethesdaMultitool.Tests.Core.WorldData.ObjectLod;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainClipmap;

/// <summary>
///     The grids' two inputs for <c>render world-terrain --view perspective</c> (FO76-GROUND-CLI design D2), found from
///     the plugin's folder as <c>world lod --terrain</c> finds them, over synthetic folders only: the hand-built GNRL
///     archives of <see cref="ObjectLodArchiveIndexTests.WriteArchives" /> (the <c>.lod</c> (0, 0, 64, 4, 32) of
///     TestWorld in the first) and a placeholder terrain file (the locator never opens it). No game data.
/// </summary>
public sealed class TerrainClipmapCaptureSourcesTests
{
    // The locator never opens the terrain file: four bytes stand in for it.
    private static readonly byte[] _placeholderTerrainBytes = [1, 2, 3, 4];

    /// <summary>
    ///     A world with no EditorID has no grids, whatever the folder holds. Near miss: a locator that searches the
    ///     archives for an empty name.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Locate_AWorldWithoutAnEditorIdIsAbsent(string? editorId)
    {
        using var sources = TerrainClipmapCaptureSources.Locate(
            Path.Combine(Path.GetTempPath(), "bmt-grids-" + Guid.NewGuid().ToString("N"), "SeventySix.esm"),
            editorId, TestContext.Current.CancellationToken);

        Assert.False(sources.IsFound);
        Assert.Equal("the worldspace has no EditorID", sources.Absence);
        Assert.Null(sources.Index);
        Assert.Null(sources.BtdPath);
    }

    /// <summary>
    ///     A folder without mesh archives has no <c>.lod</c>: the index's own absence text, naming the entry. Near
    ///     miss: a found result with no index, or a fallback to the near ground (no absence).
    /// </summary>
    [Fact]
    public void Locate_AFolderWithoutArchivesNamesTheMissingLod()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-grids-");
        try
        {
            using var sources = TerrainClipmapCaptureSources.Locate(
                Path.Combine(directory.FullName, "SeventySix.esm"), "TestWorld",
                TestContext.Current.CancellationToken);

            Assert.False(sources.IsFound);
            Assert.Equal(@"no mesh archive holds lodsettings\TestWorld.lod", sources.Absence);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>
    ///     With the archives but no <c>Terrain\TestWorld.btd</c> the absence names the loose path in the Data folder
    ///     of the <c>.lod</c>'s archive; once the file exists both inputs are found, the grid is the first archive's
    ///     (0, 0, 64, 4, 32), and another world of the same folder still has no <c>.lod</c>. Near misses: a terrain
    ///     path under another folder, the second archive's <c>.lod</c> (-5, -5, 32, 4, 32), and a found result for a
    ///     world the archives do not hold.
    /// </summary>
    [Fact]
    public void Locate_FindsTheLodAndTheLooseTerrainFileBesideTheArchives()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-grids-");
        try
        {
            ObjectLodArchiveIndexTests.WriteArchives(directory.FullName);
            var plugin = Path.Combine(directory.FullName, "SeventySix.esm");
            var terrain = Path.Combine(directory.FullName, "Terrain", "TestWorld.btd");
            using (var missing = TerrainClipmapCaptureSources.Locate(plugin, "TestWorld",
                       TestContext.Current.CancellationToken))
            {
                Assert.False(missing.IsFound);
                Assert.Equal("no terrain file " + terrain, missing.Absence);
                Assert.Null(missing.Index);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(terrain)!);
            File.WriteAllBytes(terrain, _placeholderTerrainBytes);
            using (var found = TerrainClipmapCaptureSources.Locate(plugin, "TestWorld",
                       TestContext.Current.CancellationToken))
            {
                Assert.True(found.IsFound);
                Assert.Null(found.Absence);
                Assert.Equal(terrain, found.BtdPath);
                Assert.Equal(new ObjectLodSettings(0, 0, 64, 4, 32), found.Index.Settings);
            }

            using (var other = TerrainClipmapCaptureSources.Locate(plugin, "NukaWorld",
                       TestContext.Current.CancellationToken))
            {
                Assert.False(other.IsFound);
                Assert.Equal(@"no mesh archive holds lodsettings\NukaWorld.lod", other.Absence);
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
