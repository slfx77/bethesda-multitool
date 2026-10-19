using BethesdaMultitool.Core.Formats.Bsa.Index;
using Slfx77.Multitool.Core.Maps;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): the Arena v1.07 CD, as the CHD the corpus stores under <c>../Media</c> (read
///     natively), is the install its unpacked build is (<c>Sample/Builds/The Elder Scrolls - Arena (1994-10-18, PC -
///     Final)</c>, the image extracted): the disc probe names Arena, and the records, the world catalog and START.MIF's
///     map, scene and model are the build tree's, line for line (<see cref="ArenaDiscParity" />, the data root a token).
/// </summary>
/// <remarks>
///     The disc carries a second Arena-format archive, <c>DEMOS\DELTAV\GLOBAL.BSA</c> (the DeltaV demo's), and two folders
///     of loose files (<c>SPEECH</c>, <c>DEMOS</c>) beside the data at its root, so a reader that searched the image by name
///     or walked it recursively would differ from the tree, which is read top level only. Every figure is compared, none
///     is pinned. Generated-city coverage also requires the CD's CITYDATA.65 route to open and compares the
///     resulting city planes with the extracted tree.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaDiscInstallRetailTests
{
    private const string Build = "The Elder Scrolls - Arena (1994-10-18, PC - Final)";
    private const string Image = "Elder Scrolls, The - Chapter One - Arena (USA).chd";

    /// <summary>The disc probe names Arena from the CD's entries.</summary>
    [Fact]
    public void CdImage_IsArena()
    {
        var (disc, _) = Require();

        Assert.Equal(BethesdaGame.Arena, ClassicSourceProbe.TryDetectDiscImage(disc)?.Game);
    }

    /// <summary>The records synthesized from the CD are the build tree's, and there are .INF, template and location ones.</summary>
    [Fact]
    public void CdImage_RecordsAreTheBuildTrees()
    {
        var (disc, tree) = Require();
        var token = TestContext.Current.CancellationToken;
        var fromTree = new RecordCollection();
        var fromDisc = new RecordCollection();

        ArenaRecordSource.Populate(tree, fromTree, token);
        ArenaRecordSource.Populate(disc, fromDisc, token);

        Assert.Equal(ArenaDiscParity.RecordLines(fromTree), ArenaDiscParity.RecordLines(fromDisc));
        foreach (var type in new[]
                 {
                     ArenaRecordSource.InfRecordType, ArenaRecordSource.TemplateRecordType,
                     ArenaRecordSource.LocationRecordType
                 })
        {
            Assert.Contains(fromDisc.GenericRecords, record => record.RecordType == type);
        }
    }

    /// <summary>The world catalog from the CD is the build tree's, and so is the generator's reason.</summary>
    [Fact]
    public async Task CdImage_CatalogIsTheBuildTrees()
    {
        var (disc, tree) = Require();
        var token = TestContext.Current.CancellationToken;
        await using var fromTree = ArenaWorldSource.Open(tree);
        await using var fromDisc = ArenaWorldSource.Open(disc);

        var treeCatalog = await fromTree.LoadCatalogAsync(token);
        var discCatalog = await fromDisc.LoadCatalogAsync(token);

        Assert.Equal(ArenaDiscParity.CatalogLines(treeCatalog, fromTree.DataRoot),
            ArenaDiscParity.CatalogLines(discCatalog, fromDisc.DataRoot));
        Assert.Equal(ArenaDiscParity.Root(fromTree.GeneratorUnavailableReason, fromTree.DataRoot),
            ArenaDiscParity.Root(fromDisc.GeneratorUnavailableReason, fromDisc.DataRoot));
        Assert.True(discCatalog.TryGetEntry("arena/mif/START.MIF", out _));
    }

    /// <summary>START.MIF's map, scene and model from the CD are the build tree's.</summary>
    [Fact]
    public async Task CdImage_StartMifIsTheBuildTrees()
    {
        var (disc, tree) = Require();
        var token = TestContext.Current.CancellationToken;
        await using var fromTree = ArenaWorldSource.Open(tree);
        await using var fromDisc = ArenaWorldSource.Open(disc);
        var treeEntry = Entry(await fromTree.LoadCatalogAsync(token), "arena/mif/START.MIF");
        var discEntry = Entry(await fromDisc.LoadCatalogAsync(token), "arena/mif/START.MIF");

        var treeMap = await fromTree.LoadMapAsync(treeEntry, token);
        var discMap = await fromDisc.LoadMapAsync(discEntry, token);
        var treeScene = await fromTree.LoadSceneAsync(treeEntry, token);
        var discScene = await fromDisc.LoadSceneAsync(discEntry, token);

        Assert.NotNull(treeMap);
        Assert.NotNull(discMap);
        Assert.NotNull(treeScene);
        Assert.NotNull(discScene);
        Assert.Equal(ArenaDiscParity.MapLines(treeMap), ArenaDiscParity.MapLines(discMap));
        var treeTiles = treeMap.TopView;
        Assert.NotNull(treeTiles);
        var discTiles = discMap.TopView;
        Assert.NotNull(discTiles);
        Assert.Equal(treeTiles.Levels.Count, discTiles.Levels.Count);
        // Compare the complete 64-pixel-per-voxel texture level; its extent must include multiple tiles.
        var levelIndex = ArenaTopView.LevelOf(64);
        var level = treeTiles.Levels[levelIndex];
        Assert.True(level.ColumnCount > 1 && level.RowCount > 1);
        var occupied = 0;
        for (var row = 0; row < level.RowCount; row++)
        {
            for (var column = 0; column < level.ColumnCount; column++)
            {
                var tileKey = new MapTileKey(levelIndex, column, row);
                var expected = await treeTiles.LoadTileAsync(tileKey, token);
                var actual = await discTiles.LoadTileAsync(tileKey, token);
                Assert.Equal(expected is null, actual is null);
                if (expected is null)
                {
                    continue;
                }

                occupied++;
                Assert.NotNull(actual);
                Assert.Equal(expected.Bounds, actual.Bounds);
                Assert.Equal(expected.Image.Pixels.ToArray(), actual.Image.Pixels.ToArray());
            }
        }

        Assert.True(occupied > 1);
        Assert.Equal(ArenaDiscParity.SceneLines(treeScene), ArenaDiscParity.SceneLines(discScene));
        var key = Assert.Single(discScene.Instances).ModelKey;
        var treeModel = await treeScene.Content!.LoadModelAsync(key, token);
        var discModel = await discScene.Content!.LoadModelAsync(key, token);
        Assert.NotNull(treeModel);
        Assert.NotNull(discModel);
        Assert.NotEmpty(discModel.Images);
        Assert.Equal(ArenaDiscParity.ModelLines(treeModel), ArenaDiscParity.ModelLines(discModel));
    }

    /// <summary>The CD's CITYDATA.65 route generates the same city planes as its extracted tree.</summary>
    [Fact]
    public void CdImage_GeneratedCityIsTheBuildTrees()
    {
        var (disc, tree) = Require();
        using var fromTree = ArenaWorldGenerator.Open(ArchiveReader.Opener, tree);
        using var fromDisc = ArenaWorldGenerator.Open(ArchiveReader.Opener, disc);
        Assert.Equal("CITYDATA.65", fromTree.Cities.CityData.Name);
        Assert.Equal("CITYDATA.65", fromDisc.Cities.CityData.Name);

        var treeLocation = fromTree.FindLocation("0:3");
        Assert.NotNull(treeLocation);
        var treeCity = fromTree.GenerateCity(treeLocation).ToLevel();
        var discLocation = fromDisc.FindLocation("0:3");
        Assert.NotNull(discLocation);
        var discCity = fromDisc.GenerateCity(discLocation).ToLevel();

        Assert.Equal(treeCity.Name, discCity.Name);
        Assert.Equal(treeCity.InfName, discCity.InfName);
        Assert.Equal(treeCity.Planes.Width, discCity.Planes.Width);
        Assert.Equal(treeCity.Planes.Depth, discCity.Planes.Depth);
        Assert.NotEmpty(discCity.Planes.Floor);
        Assert.NotEmpty(discCity.Planes.Map1);
        Assert.Equal(treeCity.Planes.Floor, discCity.Planes.Floor);
        Assert.Equal(treeCity.Planes.Map1, discCity.Planes.Map1);
        Assert.Equal(treeCity.Planes.Map2, discCity.Planes.Map2);
    }

    private static (string Disc, string Tree) Require()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var disc = RealAssetPaths.DiscMedia(Build, Image);
        Assert.SkipWhen(disc is null, RealAssetPaths.SkipMessage("Arena v1.07 CD image"));
        var tree = RealAssetPaths.SampleDirectory(@"Builds\" + Build);
        Assert.SkipWhen(tree is null, RealAssetPaths.SkipMessage("Arena 1994-10-18 CD build"));
        return (disc, tree);
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }
}
