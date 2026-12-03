using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Worlds;
using Xunit;
using TableBlock = BethesdaMultitool.Tests.Core.Formats.Daggerfall.Daggerfall1995TableBytes.Block;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     The 1995 demos' catalog (DF95-REGION-TABLES) through <see cref="DaggerfallWorldSource" /> on a synthetic install
///     shaped like a 1995 demo: FALL.EXE beside an ARENA2 holding TEXT.RSC, the retail-sized overlays, no MAPS.BSA,
///     the standard tables of <see cref="Daggerfall1995TableBytes" /> (region 7, startMap 5, a 7 x 5 authored world),
///     Z.CFG beside ARENA2, loose RDB files for the dungeon's six names
///     (<see cref="DaggerfallWorldTestData.StartBlock" /> as N0000005.RDB,
///     <see cref="DaggerfallWorldTestData.OtherBlock" /> as the five others), and the meshes and sprites those blocks
///     name as <see cref="DaggerfallWorldTestData" /> writes them (ARCH3D.BSA holding 5090, ART_PAL.COL, TEXTURE.210
///     and TEXTURE.199). The catalog lists the world map, the region and its three locations with no view, and the
///     dungeon with both views; its level places every block, the block stored at (1, 2) at the cell (1, -2).
/// </summary>
public sealed class Daggerfall1995WorldCatalogTests
{
    private const string DungeonId = "daggerfall/location/7/1/dungeon";

    private const string MapsReason =
        "the install holds no MAPS.BSA; the region 7 tables place their 3 locations on a 7 x 5 map-pixel world, not " +
        "on this map";

    private static readonly string[] CatalogIds =
    [
        "daggerfall/world", "daggerfall/region/7", "daggerfall/location/7/0", "daggerfall/location/7/1", DungeonId,
        "daggerfall/location/7/2"
    ];

    private static readonly string[] Labels =
        ["Iliac Bay", "Region 7", "Testtown", "Location 2002", "Dungeon", "Location 2003"];

    private static readonly string[] OtherBlocks =
        ["N0000006.RDB", "N0000007.RDB", "B0000000.RDB", "W0000000.RDB", "L0000000.RDB"];

    private static readonly (int X, int Z)[] SceneCells = [(0, 0), (1, 0), (1, -2), (-1, 0), (0, 1), (2, 0)];

    /// <summary>
    ///     The catalog: groups World map and Regions; the world map (its detail naming the 7 x 5 world); region 7 with
    ///     no view and its reason; Testtown, Location 2002 and Location 2003 under it with no view (none of Testtown's
    ///     six RMB blocks ships: four distinct names; the others' one block); and under Location 2002 the dungeon with
    ///     both views, its detail naming FALL.EXE's Jagadha, its six blocks and its start N0000005.RDB. The world map's
    ///     locations layer carries the reason and no marker. Its level places all six blocks at the stored cells with z
    ///     negated: N0000007.RDB, stored (1, 2), at (1, -2) (the retail rule's cell would be (1, 2)). The model
    ///     both the 3D view and the top views draw reads (MAPDITEM.007 through the companions, the carried record);
    ///     the dungeon map's marker of slot 2 reads back grid (1, -2) and its stored grid 1, 2; the scene's geometry
    ///     names MAPDITEM.007 dungeon 0 and 6 of 6 slots resolved in loose RDB files.
    /// </summary>
    [Fact]
    public async Task TheCatalog_ListsTheRegionItsLocationsAndTheDungeon()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = Install();
        await using var source = DaggerfallWorldSource.Open(install.Root);

        var catalog = await source.LoadCatalogAsync(token);

        Assert.Equal([DaggerfallWorldIds.WorldGroup, DaggerfallWorldIds.RegionsGroup],
            catalog.Groups.Select(static group => group.Id));
        Assert.Equal(CatalogIds, catalog.Entries.Select(static entry => entry.Id));
        Assert.Equal(Labels, catalog.Entries.Select(static entry => entry.Label));
        var world = catalog.Entries[0];
        Assert.Equal("CLIMATE.PAK, POLITIC.PAK: no place on this map, " + MapsReason, world.Detail);
        Assert.Equal(WorldCapabilities.Map2D, world.Capabilities);
        var region = catalog.Entries[1];
        Assert.Equal(WorldCapabilities.None, region.Capabilities);
        Assert.Equal("its 3 locations sit on the 7 x 5 map-pixel world the tables were authored on, not on this " +
                     "install's world map", region.UnavailableReason);
        Assert.Equal("MAPTABLE.007: 3 locations, 1 with a dungeon, DREG 0x10000008; Z.CFG mapfile d: FALL.EXE reads " +
                     "MAPDITEM.007 only", region.Detail);
        var town = catalog.Entries[2];
        Assert.Equal(("daggerfall/region/7", WorldCapabilities.None), (town.ParentId, town.Capabilities));
        Assert.Equal("none of its 6 RMB blocks is in this install (4 distinct: TEMPAA00.RMB, THEFAA00.RMB, " +
                     "TVRNBA07.RMB, WEAPAM42.RMB)", town.UnavailableReason);
        Assert.Equal("Testtown: type 2, 2 x 3 RMB blocks, location id 2001, DLOC 0x11070000", town.Detail);
        Assert.Null(town.GridCell);
        Assert.Equal("its RMB block SHRIAA00.RMB is not in this install", catalog.Entries[3].UnavailableReason);
        var dungeon = catalog.Entries[4];
        Assert.Equal("daggerfall/location/7/1", dungeon.ParentId);
        Assert.Equal(WorldCapabilities.Map2D | WorldCapabilities.Scene3D, dungeon.Capabilities);
        Assert.Equal("Jagadha: 6 RDB blocks, start N0000005.RDB; FALL.EXE names it, MAPDITEM.007 stores no name",
            dungeon.Detail);
        Assert.Equal(6, dungeon.ContentCount);

        var map = await source.LoadWorldMapAsync(token);
        Assert.Empty(map.Document.Layers[3].Markers);
        Assert.Equal("Locations: none, " + MapsReason, map.Document.Layers[3].Label);

        var level = await source.LoadLevelAsync(DungeonId, token);
        Assert.NotNull(level);
        Assert.Equal(SceneCells, level.Cells);
        Assert.Equal(6, level.Blocks.Placed.Count);
        var stored = Assert.Single(level.Blocks.Placed, static placed => placed.Block.Name == "N0000007.RDB");
        Assert.Equal((1, -2), (stored.GridX, stored.GridZ));
        Assert.Equal("N0000005.RDB", level.StartSlot?.Name);
        Assert.Equal(("Jagadha", "MAPDITEM.007 dungeon 0", "loose RDB files"),
            (level.PlaceName, level.RecordSource, level.BlockSource));

        Assert.NotNull(await source.LoadModelAsync(DungeonId, token));
        var dungeonMap = await source.LoadMapAsync(dungeon, token);
        Assert.NotNull(dungeonMap);
        Assert.True(dungeonMap.ResolveElements()!.TryGetTarget(
            DaggerfallDungeonLegend.Element(DaggerfallDungeonLegend.Block, 2, 0), out var slotTwo));
        var block = dungeonMap.Describe!(slotTwo).Properties;
        Assert.Contains(Property("Block", "N0000007.RDB"), block);
        Assert.Contains(Property("Slot", "2, grid (1, -2), family 0, number 7"), block);
        Assert.Contains(Property("Stored grid (x, z)",
            "1, 2 (as MAPDITEM stores it; FALL.EXE 1995 offsets a block by -2048 z)"), block);
        var scene = await source.LoadSceneAsync(dungeon, token);
        Assert.NotNull(scene);
        var geometry = DaggerfallWorldInspection.DescribeSceneElement(dungeon, scene,
            DaggerfallDungeonLegend.GeometryElement);
        Assert.NotNull(geometry);
        Assert.Equal("Dungeon: Jagadha", geometry.DisplayName);
        Assert.Contains(Property("Dungeon record", "MAPDITEM.007 dungeon 0"), geometry.Properties);
        Assert.Contains(Property("Blocks", "6 of 6 slots resolve in loose RDB files"), geometry.Properties);
    }

    /// <summary>
    ///     The "A block" variant (a seventh block, word 0x1800 at (0, 1)): the dungeon is listed with no view and the
    ///     reason the retail pipeline cannot place an A block; the rest of the catalog is unchanged.
    /// </summary>
    [Fact]
    public async Task ADungeonWithAnABlock_IsListedWithNoView()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = Install(Daggerfall1995TableBytes.StandardDungeon(new TableBlock(0, 1, 0x1800)));
        await using var source = DaggerfallWorldSource.Open(install.Root);

        var catalog = await source.LoadCatalogAsync(token);

        Assert.Equal(CatalogIds, catalog.Entries.Select(static entry => entry.Id));
        var dungeon = catalog.Entries[4];
        Assert.Equal(WorldCapabilities.None, dungeon.Capabilities);
        Assert.Equal("slot 6 is an A block (letter index 3), which the retail letters NWLSBM name S, so the dungeon " +
                     "scene reader cannot place it", dungeon.UnavailableReason);
    }

    /// <summary>
    ///     Tables that do not read (a MAPTABLE one byte short) keep the world map alone, its locations layer naming the
    ///     tables present and the refusal; nothing else is listed.
    /// </summary>
    [Fact]
    public async Task RefusedTables_KeepTheWorldMapAlone()
    {
        var token = TestContext.Current.CancellationToken;
        var table = Daggerfall1995TableBytes.MapTable(Daggerfall1995TableBytes.StandardExteriors());
        using var install = Install(mapTable: table[..^1]);
        await using var source = DaggerfallWorldSource.Open(install.Root);

        var catalog = await source.LoadCatalogAsync(token);
        var map = await source.LoadWorldMapAsync(token);

        Assert.Equal(DaggerfallWorldIds.World, Assert.Single(catalog.Entries).Id);
        Assert.Equal("Locations: none, the install holds no MAPS.BSA; MAPDITEM.007, MAPINDEX.007, MAPPITEM.007, " +
                     "MAPTABLE.007 do not read: MAPTABLE.007 is 27 bytes; its count 3 needs 4 + 8 x 3 = 28",
            map.Document.Layers[3].Label);
    }

    /// <summary>Writes the install (see the type remarks), with a dungeon or MAPTABLE of the test's own.</summary>
    private static DaggerfallWorldTestData.Install Install(Daggerfall1995TableBytes.Dungeon? dungeon = null,
        byte[]? mapTable = null)
    {
        var install = new DaggerfallWorldTestData.Install();
        using var fixture = new ClassicContainerFixture();
        install.Write("ARENA2/ARCH3D.BSA", File.ReadAllBytes(fixture.WriteNumberedBsa(
            (5090, DaggerfallSceneTestSupport.SolidMesh()))));
        install.Write("ARENA2/ART_PAL.COL", DaggerfallSceneTestSupport.Palette());
        install.Write("ARENA2/TEXTURE.210", DaggerfallSceneTestSupport.Sprites(0, (2, 4)));
        install.Write("ARENA2/TEXTURE.199",
            DaggerfallSceneTestSupport.Sprites(0, Enumerable.Repeat((4, 4), 11).ToArray()));
        install.Write("ARENA2/TEXT.RSC", [0, 0]);
        install.Write("ARENA2/CLIMATE.PAK", DaggerfallWorldTestData.Pak(223));
        install.Write("ARENA2/POLITIC.PAK", DaggerfallWorldTestData.Pak(64));
        install.Write("FALL.EXE", "MZ"u8.ToArray());
        Daggerfall1995TableBytes.Write(install.Arena2, Daggerfall1995TableBytes.StandardConfig(), dungeon: dungeon,
            mapTable: mapTable);
        install.Write("ARENA2/N0000005.RDB", DaggerfallWorldTestData.StartBlock());
        foreach (var name in OtherBlocks)
        {
            install.Write("ARENA2/" + name, DaggerfallWorldTestData.OtherBlock());
        }

        return install;
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}
