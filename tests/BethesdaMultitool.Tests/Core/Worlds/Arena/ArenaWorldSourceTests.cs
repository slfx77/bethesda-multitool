using System.Numerics;
using BethesdaMultitool.Core.Worlds.Arena;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     The Arena world source over a synthetic install (<see cref="ArenaWorldTestData.CreateInstall" />, no executable, so
///     the city generator is unavailable): the catalog's groups, entries and identities, and the map, scene and model of an
///     entry, end to end through the library, the scene readers and the companions.
/// </summary>
public sealed class ArenaWorldSourceTests
{
    private static readonly string[] NumericLevelLabels = ["Upper", "Lower"];
    private static readonly string[] NumericLevelIds = ["arena/mif/12345678.MIF/L00", "arena/mif/12345678.MIF/L01"];

    /// <summary>The top view's background, premultiplied RGBA.</summary>
    private static readonly byte[] Background = [0, 0, 0, 0];

    /// <summary>FLOOR.IMG's texel (0, 63) = 64 through the fixture PAL.COL, opaque.</summary>
    private static readonly byte[] FloorNorthWest = [64, 191, 32, 255];

    /// <summary>FLOOR.IMG's texel (0, 0) = 1 through the fixture PAL.COL, opaque.</summary>
    private static readonly byte[] FloorNorthEast = [1, 254, 0, 255];

    /// <summary>
    ///     Maps group by file family (START, the numeric main-quest map, MAGE, the BSBD block, a non-map in Other, the chunk
    ///     with the wilderness); a map's entry opens its starting level and lists its levels as children only when it has
    ///     several; the loose MAGE1.MIF shadows the archived one (one level, not two); the CITYDATA locations are listed
    ///     with no view and the generator's reason, the random dungeons (which need no executable but a RANDOM1.MIF, loose or
    ///     archived, this install lacks) with that reason and their seed, and the Imperial province only with its city.
    /// </summary>
    [Fact]
    public async Task Catalog_GroupsMapsByFamily_AndListsLocationsWithoutAGenerator()
    {
        using var install = ArenaWorldTestData.CreateInstall();
        await using var source = ArenaWorldSource.Open(install.Root, 5);

        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal(5, catalog.SourceGeneration);
        Assert.NotNull(source.GeneratorUnavailableReason);
        Assert.Equal(
            new[] { ArenaWorldIds.MapsGroup, ArenaWorldIds.WorldGroup },
            catalog.RootGroups.Select(static group => group.Id));
        Assert.Equal(
            new[]
            {
                ArenaWorldFamilies.StartGroup, ArenaWorldFamilies.MainQuestGroup, ArenaWorldFamilies.InteriorsGroup,
                ArenaWorldFamilies.BlocksGroup, ArenaWorldFamilies.WildernessGroup, ArenaWorldFamilies.OtherGroup
            },
            catalog.GetSubgroups(ArenaWorldIds.MapsGroup).Select(static group => group.Id));

        var start = Entry(catalog, "arena/mif/START.MIF");
        Assert.Equal(WorldEntryKind.Interior, start.Kind);
        Assert.Equal(ArenaWorldFamilies.StartGroup, start.GroupId);
        Assert.True(start.HasMap2D && start.HasScene3D);
        Assert.Equal("arena/mif/START.MIF/L00", start.Coordinates?.WorldId);
        Assert.Empty(catalog.GetChildren(start.Id));

        var numeric = Entry(catalog, "arena/mif/12345678.MIF");
        Assert.Equal(ArenaWorldFamilies.MainQuestGroup, numeric.GroupId);
        Assert.Equal("12345678, 2 levels", numeric.Label);
        Assert.Null(numeric.ContentCount);
        Assert.Equal(NumericLevelLabels, catalog.GetChildren(numeric.Id).Select(static child => child.Label));
        Assert.Equal(NumericLevelIds,
            catalog.GetChildren(numeric.Id).Select(static child => child.Id));
        Assert.True(source.TryGetTarget(numeric.Id, out var numericTarget));
        Assert.Equal("arena/mif/12345678.MIF/L01", numericTarget.Document?.Id);

        var mage = Entry(catalog, "arena/mif/MAGE1.MIF");
        Assert.Equal(ArenaWorldFamilies.InteriorsGroup + ".mage", mage.GroupId);
        Assert.Empty(catalog.GetChildren(mage.Id));
        Assert.Contains("loose, shadowing GLOBAL.BSA", mage.Detail, StringComparison.Ordinal);

        var block = Entry(catalog, "arena/mif/BSBD01A.MIF");
        Assert.Equal(WorldEntryKind.Exterior, block.Kind);
        Assert.Equal(ArenaWorldFamilies.BlocksGroup + ".bsbd", block.GroupId);

        var odd = Entry(catalog, "arena/mif/ODD.MIF");
        Assert.Equal(WorldCapabilities.None, odd.Capabilities);
        Assert.Equal(ArenaWorldFamilies.OtherGroup, odd.GroupId);
        Assert.Equal("ODD.MIF", odd.Detail);
        Assert.False(string.IsNullOrWhiteSpace(odd.UnavailableReason));

        var chunk = Entry(catalog, "arena/rmd/WILD001.RMD");
        Assert.Equal(WorldEntryKind.Wilderness, chunk.Kind);
        Assert.Equal(ArenaWorldFamilies.WildernessGroup, chunk.GroupId);

        var town = Entry(catalog, "arena/location/0:9");
        Assert.Equal("Abcdef", town.Label);
        Assert.Equal(WorldCapabilities.None, town.Capabilities);
        Assert.Contains(source.GeneratorUnavailableReason, town.UnavailableReason, StringComparison.Ordinal);
        Assert.DoesNotContain(source.GeneratorUnavailableReason, town.Detail, StringComparison.Ordinal);
        Assert.Equal(WorldCapabilities.None, Entry(catalog, "arena/location/8:0").Capabilities);
        var random = Entry(catalog, "arena/location/3:40");
        Assert.Equal("Random dungeon 7 of 14", random.Label);
        Assert.Equal(WorldCapabilities.None, random.Capabilities);
        Assert.NotNull(source.RandomDungeonsUnavailableReason);
        Assert.Contains("RANDOM1.MIF", source.RandomDungeonsUnavailableReason, StringComparison.Ordinal);
        Assert.Equal(source.RandomDungeonsUnavailableReason, random.UnavailableReason);
        Assert.StartsWith("Random dungeon, seed 0xFFFFFF9F, 1 level(s)", random.Detail, StringComparison.Ordinal);
        Assert.True(source.TryGetTarget(random.Id, out var randomTarget));
        Assert.Null(randomTarget.Document);
        Assert.Equal(source.RandomDungeonsUnavailableReason, randomTarget.UnavailableReason);
        Assert.False(catalog.TryGetEntry("arena/location/8:40", out _));
        Assert.Equal(8 * 14, catalog.Entries.Count(static entry => entry.Label.StartsWith("Random dungeon",
            StringComparison.Ordinal)));
        Assert.Equal(9, catalog.GetSubgroups(ArenaWorldIds.WorldGroup).Count);
    }

    /// <summary>
    ///     Identities and order come from the names: an install written, and archived, in the reverse order yields the same
    ///     entries in the same order, and a second load of one install is the same catalog object.
    /// </summary>
    [Fact]
    public async Task Catalog_IdentitiesAndOrderComeFromTheNames()
    {
        using var forward = ArenaWorldTestData.CreateInstall();
        using var reversed = ArenaWorldTestData.CreateInstall(reverseWriteOrder: true);
        await using var first = ArenaWorldSource.Open(forward.Root);
        await using var second = ArenaWorldSource.Open(reversed.Root);
        var token = TestContext.Current.CancellationToken;

        var a = await first.LoadCatalogAsync(token);
        var b = await second.LoadCatalogAsync(token);

        Assert.Equal(a.Entries.Select(static entry => entry.Id), b.Entries.Select(static entry => entry.Id));
        Assert.Equal(a.Groups.Select(static group => group.Id), b.Groups.Select(static group => group.Id));
        Assert.Same(a, await first.LoadCatalogAsync(token));
    }

    /// <summary>
    ///     START.MIF end to end: its map puts the start marker at (512 - 192, 320) and paints the textured top view (slice
    ///     A3) at 64 pixels a voxel, in a padded 256 x 256 tile: the wall at the top right is a non-fog interior wall, so the background
    ///     (0, 0, 0, 0) shows there, and the floor of the voxel west of it (column 1, row 0) shows FLOOR.IMG (texel (x, y) =
    ///     1 + x + y through the fixture PAL.COL, entry i = (i, 255 - i, i / 2)) by the floor rule (col, row) = (py, 63 - px):
    ///     texel (0, 63) = 64 at its north-west pixel and texel (0, 0) = 1 at its north-east one. Near misses: the transposed
    ///     floor would show 1 and 64 there, and the texture averages of 2026-10-09 painted the wall's pixel (133, 122, 66).
    ///     Its scene starts at that point, 60 above the floor, in the same frame; and its model, read by the scene readers
    ///     with the .INF and images out of GLOBAL.BSA and PAL.COL beside it, is one textured scene named START.
    /// </summary>
    [Fact]
    public async Task StartMif_MapSceneAndModel_ShareTheStartPoint()
    {
        using var install = ArenaWorldTestData.CreateInstall();
        await using var source = ArenaWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var entry = Entry(catalog, "arena/mif/START.MIF");

        var map = await source.LoadMapAsync(entry, token);
        var scene = await source.LoadSceneAsync(entry, token);

        Assert.NotNull(map);
        Assert.NotNull(scene);
        var start = Assert.Single(map.Document.Layers.SelectMany(static layer => layer.Markers),
            static marker => marker.CategoryIndex == ArenaWorldLegend.Start);
        Assert.Equal(new MapPoint(320, 320), start.Position);
        var top = map.Document.Layers.Single(static layer => layer.Id == ArenaTopView.TopLayerId);
        Assert.Empty(top.Rasters);
        Assert.Equal(0, source.ModelReadCount);
        var tiles = top.TileSource;
        Assert.NotNull(tiles);
        var tile = await tiles.LoadTileAsync(
            new MapTileKey(ArenaTopView.LevelOf(64), 0, 0), token);
        Assert.NotNull(tile);
        var image = tile.Image;
        Assert.Equal((256, 256), (image.Width, image.Height));
        Assert.Equal(Background, image.Pixels.Slice(192 * 4, 4).ToArray());
        Assert.Equal(FloorNorthWest, image.Pixels.Slice(128 * 4, 4).ToArray());
        Assert.Equal(FloorNorthEast, image.Pixels.Slice(191 * 4, 4).ToArray());
        Assert.NotNull(map.TopView);
        Assert.Equal(1, source.ModelReadCount);
        Assert.Equal(MapTileSourceState.Ready, map.TopView.State);
        Assert.True(scene.Coordinates.HasSameFrame(map.Document.Coordinates));
        Assert.NotNull(scene.StartPose);
        Assert.Equal(new Vector3(320, 60, 320), scene.StartPose.Position);

        var model = await scene.Content!.LoadModelAsync(Assert.Single(scene.Instances).ModelKey, token);

        Assert.NotNull(model);
        Assert.Equal("START", Assert.Single(model.Scenes).Name);
        Assert.NotEmpty(model.Materials);
        Assert.NotEmpty(model.Images);
    }

    /// <summary>
    ///     One level of a two-level map is a model of that level alone (the scene readers' label STEM_Lnn, its own default
    ///     scene), the rule the per-level documents rely on; the chunk reads through the RMD reader; an unknown key and any
    ///     sprite key resolve to nothing.
    /// </summary>
    [Fact]
    public async Task Models_OneLevelOfAMultiLevelMap_AChunk_AndUnknownKeys()
    {
        using var install = ArenaWorldTestData.CreateInstall();
        await using var source = ArenaWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);

        var lower = await source.Content.LoadModelAsync("arena/mif/12345678.MIF/L01", token);
        var chunk = await source.Content.LoadModelAsync("arena/rmd/WILD001.RMD", token);

        Assert.NotNull(lower);
        Assert.Equal("12345678_L01", Assert.Single(lower.Scenes).Name);
        Assert.Equal(0, lower.DefaultSceneIndex);
        Assert.NotNull(chunk);
        Assert.Equal("WILD001", Assert.Single(chunk.Scenes).Name);
        Assert.Null(await source.Content.LoadModelAsync("arena/mif/NOPE.MIF/L00", token));
        Assert.Null(await source.Content.LoadSpriteAsync("anything", token));
    }

    /// <summary>
    ///     An entry with no view opens nothing; an entry of another generation, or one the catalog does not hold, is refused.
    /// </summary>
    [Fact]
    public async Task Loads_OpenNothingForListings_AndRefuseForeignEntries()
    {
        using var install = ArenaWorldTestData.CreateInstall();
        await using var source = ArenaWorldSource.Open(install.Root, 2);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        Assert.Null(await source.LoadMapAsync(Entry(catalog, "arena/mif/ODD.MIF"), token));
        Assert.Null(await source.LoadSceneAsync(Entry(catalog, "arena/location/0:40"), token));
        var start = Entry(catalog, "arena/mif/START.MIF");
        var stale = new WorldEntry(start.Id, start.Label, start.Kind, start.GroupId, start.Capabilities, 3);
        await Assert.ThrowsAsync<ArgumentException>(async () => await source.LoadMapAsync(stale, token));
        var foreign = new WorldEntry("arena/mif/ELSEWHERE.MIF", "ELSEWHERE", WorldEntryKind.Interior,
            ArenaWorldFamilies.OtherGroup, WorldCapabilities.Map2D, 2);
        await Assert.ThrowsAsync<ArgumentException>(async () => await source.LoadSceneAsync(foreign, token));
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }
}
