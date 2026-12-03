using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     DF95-REGION-TABLES on the two 1995 Daggerfall demos (opt-in, RUN_BUCKET_B=1), each resolved through
///     <see cref="RealAssetPaths.SampleDirectory" />: the region 58 tables read as the format read and its verification
///     measured them (TestOutput/format-census-20261202/reads/df-1995-map-tables: READ.md, verify/VERIFY.md rows and
///     controls, verify/v_tables.txt, read_layout_both.txt), the read's controls fail on the real files, both demos
///     ship the same four tables, and the catalog lists region 58, its six locations and the dungeon Jagadha, whose
///     twelve slots resolve to the five loose RDB files and are placed with their rows laid toward -Z.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Daggerfall1995RegionTablesRetailTests
{
    private const string Prefix = @"Builds\The Elder Scrolls II - Daggerfall (";

    private const string October = "1995-10, PC - Demo)";

    private const string November = @"1995-11-9, PC - Demo)\Game";

    private static readonly string[] RegionFiles =
        ["MAPTABLE.058", "MAPINDEX.058", "MAPPITEM.058", "MAPDITEM.058", "MAPITEMS.058"];

    private static readonly int[] TableX = [0xB800, 0xB800, 0x1B800, 0x2A000, 0x32800, 0x33800];

    private static readonly int[] TableZ = [0x13800, 0x34800, 0x2B800, 0x11800, 0x22000, 0x3B800];

    private static readonly int[] Widths = [1, 1, 1, 4, 3, 1];

    private static readonly int[] Heights = [1, 1, 1, 5, 4, 1];

    private static readonly int[] Types = [5, 7, 10, 0, 1, 6];

    private static readonly int[] Keys = [26, 31, 43, 56, 71, 75];

    private static readonly int[] KeyedEntries = [5, 1, 2, 4, 0, 3];

    private static readonly int[] RecordOffsets = [24, 275, 422, 647, 2879, 4255];

    private static readonly int[] LocationIds = [1005, 1001, 1002, 1006, 1004, 1000];

    private static readonly string[] Names = ["", "", "", "Westtale", "Warborne", ""];

    private static readonly int[] Buildings = [5, 1, 4, 79, 47, 5];

    private static readonly (int Column, int Row)[] Pixels = [(1, 7), (1, 3), (3, 4), (5, 7), (6, 5), (6, 2)];

    private static readonly string[] JagadhaNames =
    [
        "B0000000.RDB", "B0000000.RDB", "B0000000.RDB", "N0000000.RDB", "N0000001.RDB", "B0000000.RDB",
        "B0000000.RDB", "N0000002.RDB", "N0000003.RDB", "B0000000.RDB", "B0000000.RDB", "B0000000.RDB"
    ];

    private static readonly (int X, int Z)[] StoredCells =
        [(-1, 0), (-1, 1), (0, -1), (0, 0), (0, 1), (0, 2), (1, -1), (1, 0), (1, 1), (1, 2), (2, 0), (2, 1)];

    private static readonly (int X, int Z)[] SceneCells =
        [(-1, 0), (-1, -1), (0, 1), (0, 0), (0, -1), (0, -2), (1, 1), (1, 0), (1, -1), (1, -2), (2, 0), (2, -1)];

    private static readonly string[] ShippedRdb =
        ["B0000000.RDB", "N0000000.RDB", "N0000001.RDB", "N0000002.RDB", "N0000003.RDB"];

    private static readonly string[] CatalogIds =
    [
        "daggerfall/world", "daggerfall/region/58", "daggerfall/location/58/0", "daggerfall/location/58/1",
        "daggerfall/location/58/2", "daggerfall/location/58/2/dungeon", "daggerfall/location/58/3",
        "daggerfall/location/58/4", "daggerfall/location/58/5"
    ];

    /// <summary>
    ///     The tables as measured: sizes 52, 52, 4,506, 186 and MAPITEMS 0 (VERIFY 1); Z.CFG region 58, startMap 0,
    ///     mapfile d (VERIFY 11); MAPTABLE's X, Z, W, H, type and bit 25 (v_tables.txt; VERIFY 24 to 29); the MAPINDEX
    ///     keys and lists (VERIFY 35) and the 10 x 10 world with the six pixels (VERIFY 38); the MAPPITEM records at
    ///     offsets 0 to 4,231 (VERIFY 41), their ids, names, sizes, types and building counts (141 in all), each
    ///     header's X, Z, W, H and type equal to MAPTABLE's and +27 to its index (VERIFY 55, 58, 61, 62, 66, 69); 36
    ///     RMB slots, 15 distinct names, none shipped, Westtale's slot 13 TEMPAA00.RMB (VERIFY 79, 80;
    ///     read_layout_both.txt); the MAPDITEM entry (0, 1, 1002), its header id 1003 at X 0x1B800 and Z 0x2B800, u16
    ///     +39 = 1 and +41 = 1002, the dungeon header's +3 = 12 (VERIFY 85 to 88, correction 59b), and the twelve names
    ///     in table order, whose distinct set is the five RDB files the demo ships (VERIFY 96).
    /// </summary>
    /// <param name="build">The demo's install root under Sample.</param>
    [Theory]
    [InlineData(October)]
    [InlineData(November)]
    public void Tables_ReadAsMeasured(string build)
    {
        var arena2 = Arena2(build);
        Assert.Equal([52L, 52L, 4506L, 186L, 0L],
            RegionFiles.Select(name => new FileInfo(Path.Combine(arena2, name)).Length));

        var tables = Open(arena2);

        Assert.Equal(new Daggerfall1995Config(58, 0, 'd'), tables.Config);
        var exteriors = tables.Exteriors;
        Assert.Equal(TableX, exteriors.Select(static exterior => exterior.Table.X));
        Assert.Equal(TableZ, exteriors.Select(static exterior => exterior.Table.Z));
        Assert.Equal(Widths, exteriors.Select(static exterior => exterior.Table.BlocksWide));
        Assert.Equal(Heights, exteriors.Select(static exterior => exterior.Table.BlocksHigh));
        Assert.Equal(Types, exteriors.Select(static exterior => exterior.Table.LocationType));
        Assert.All(exteriors, static exterior => Assert.True(exterior.Table.Bit25));
        Assert.Equal(Keys, tables.MapIndex.Select(static record => record.Key));
        Assert.Equal(KeyedEntries, tables.MapIndex.Select(static record => (int)Assert.Single(record.TableIndices)));
        Assert.Equal((10, 10), tables.AuthoredWorld);
        Assert.Equal(Pixels, exteriors.Select(exterior => tables.AuthoredPixel(exterior)!.Value));

        Assert.Equal(RecordOffsets, exteriors.Select(static exterior => exterior.RecordOffset));
        Assert.Equal(LocationIds, exteriors.Select(static exterior => (int)exterior.Header.LocationId));
        Assert.Equal(Names, exteriors.Select(static exterior => exterior.Header.Name));
        Assert.Equal(Buildings, exteriors.Select(static exterior => exterior.Buildings.Count));
        Assert.Equal(141, exteriors.Sum(static exterior => exterior.Buildings.Count));
        Assert.All(exteriors, static exterior =>
        {
            Assert.Equal(exterior.Table.X, exterior.Header.X);
            Assert.Equal(exterior.Table.Z, exterior.Header.Z);
            Assert.Equal(exterior.Table.BlocksWide, exterior.Header.Width);
            Assert.Equal(exterior.Table.BlocksHigh, exterior.Header.Height);
            Assert.Equal(exterior.Table.LocationType, exterior.Header.LocationType);
            Assert.Equal(exterior.TableIndex, exterior.Header.TableIndex);
            Assert.Equal(0, exterior.DoorCount);
        });
        Assert.Equal(0x00442B28u, exteriors[0].Header.Word104);
        var slots = exteriors.SelectMany(static exterior => exterior.RmbBlocks).ToList();
        Assert.Equal(36, slots.Count);
        Assert.All(slots, static slot => Assert.NotNull(slot.Name));
        var distinct = slots.Select(static slot => slot.Name!).Distinct(StringComparer.Ordinal).ToList();
        Assert.Equal(15, distinct.Count);
        Assert.All(distinct, name => Assert.False(File.Exists(Path.Combine(arena2, name)), name));
        Assert.Equal("TEMPAA00.RMB", exteriors[3].RmbBlocks[13].Name);

        var dungeon = Assert.Single(tables.Dungeons);
        Assert.Equal((0u, (ushort)1, (ushort)1002),
            (dungeon.OffsetWord, dungeon.TableWord4, dungeon.ExteriorLocationId));
        Assert.Equal(((ushort)1003, 0x1B800, 0x2B800, (ushort)1, (ushort)1002),
            (dungeon.Header.LocationId, dungeon.Header.X, dungeon.Header.Z, dungeon.Header.Word39,
                dungeon.Header.Word41));
        Assert.Equal(12, dungeon.DungeonHeader.Span[3]);
        Assert.Equal((12, 174), (dungeon.RecordOffset, dungeon.RecordBytes.Length));
        Assert.Equal(JagadhaNames, dungeon.Blocks.Select(static block => block.Name.Name));
        Assert.Equal(StoredCells, dungeon.Blocks.Select(static block => ((int)block.X, (int)block.Z)));
        Assert.Equal(ShippedRdb, JagadhaNames.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
        Assert.All(ShippedRdb, name => Assert.True(File.Exists(Path.Combine(arena2, name)), name));
        Assert.Same(dungeon, tables.DungeonUnder(2));
    }

    /// <summary>
    ///     The read's controls on the real files, each a wrong reading that must fail: MAPTABLE's count read big-endian
    ///     is 100,663,296, which does not tile 52 bytes (C1); the RDB letter taken at shift 10 or 12 asks a file the
    ///     demo does not ship (C14); the key without its north-south flip agrees on 0 of 6 (C8); retail's NWLSBM namer
    ///     over the stored words asks N0000000.RDB four times, two distinct names rather than five; retail's RMB namer
    ///     names Westtale's slot 13 (template 14, C 0x0F) TEMPAAP0.RMB, not TEMPAA00.RMB (its temple rule).
    /// </summary>
    /// <param name="build">The demo's install root under Sample.</param>
    [Theory]
    [InlineData(October)]
    [InlineData(November)]
    public void Controls_FailOnTheRealFiles(string build)
    {
        var arena2 = Arena2(build);
        var mapTable = File.ReadAllBytes(Path.Combine(arena2, "MAPTABLE.058"));
        var tables = Open(arena2);

        var bigEndian = BinaryPrimitives.ReadUInt32BigEndian(mapTable);
        Assert.Equal(100663296u, bigEndian);
        Assert.NotEqual(mapTable.Length, 4 + 8L * bigEndian);

        var words = tables.Dungeons[0].Blocks.Select(static block => block.Word).ToList();
        foreach (var shift in new[] { 10, 12 })
        {
            var names = words.Select(word => Daggerfall1995RegionTables.RdbName((word >> shift) & 7, 0).Name).ToList();
            Assert.Contains(names, name => name is null || !File.Exists(Path.Combine(arena2, name)));
        }

        var width = tables.AuthoredWorld!.Value.Width;
        var unflipped = tables.MapIndex.SelectMany(record => record.TableIndices.Select(index =>
            (Stored: record.Key,
                Unflipped: (tables.Exteriors[index].Table.Z >> 15) * width + (tables.Exteriors[index].Table.X >> 15))))
            .ToList();
        Assert.Equal(6, unflipped.Count);
        Assert.Equal(0, unflipped.Count(static pair => pair.Stored == pair.Unflipped));

        var retail = words.Select(static word =>
            DaggerfallDungeonBlockName.Resolve((byte)(word >> 11), (ushort)(word & 0x3FF))).ToList();
        Assert.Equal(4, retail.Count(static name => name == "N0000000.RDB"));
        Assert.Equal(2, retail.Distinct(StringComparer.Ordinal).Count());

        var westtale = tables.Exteriors[3];
        var retailName = DaggerfallRmbBlockName.Build(westtale.Templates.Span[13], westtale.Numbers.Span[13],
            westtale.Characters.Span[13], (byte)westtale.NameLetter);
        Assert.Equal("TEMPAAP0.RMB", retailName);
    }

    /// <summary>Both demos ship the same four region tables, byte for byte (VERIFY 2).</summary>
    [Fact]
    public void TheTwoDemos_ShipTheSameTables()
    {
        var october = Arena2(October);
        var november = Arena2(November);

        foreach (var name in new[] { "MAPTABLE.058", "MAPINDEX.058", "MAPPITEM.058", "MAPDITEM.058" })
        {
            Assert.Equal(File.ReadAllBytes(Path.Combine(october, name)),
                File.ReadAllBytes(Path.Combine(november, name)));
        }
    }

    /// <summary>
    ///     The catalog and the dungeon: nine entries (the world map, region 58 with no view, the six locations with no
    ///     view, and Jagadha under location 1002 with both views); Jagadha's twelve slots resolve to the five loose RDB
    ///     files and all twelve place, at the stored cells with z negated, the start slot N0000000.RDB at (0, 0); its
    ///     3D model loads; and the location record links its blocks to the five DBLK records (B0000000.RDB first in
    ///     name order). The world map's locations layer says why it holds no place.
    /// </summary>
    /// <param name="build">The demo's install root under Sample.</param>
    [Theory]
    [InlineData(October)]
    [InlineData(November)]
    public async Task Catalog_ListsJagadha_AndPlacesItsTwelveSlots(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(Prefix + build);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(Prefix + build));
        var token = TestContext.Current.CancellationToken;
        await using var source = DaggerfallWorldSource.Open(folder!);

        var catalog = await source.LoadCatalogAsync(token);

        Assert.Equal(CatalogIds, catalog.Entries.Select(static entry => entry.Id));
        var jagadha = catalog.Entries.Single(static entry => entry.Id == "daggerfall/location/58/2/dungeon");
        Assert.Equal(WorldCapabilities.Map2D | WorldCapabilities.Scene3D, jagadha.Capabilities);
        Assert.Equal("daggerfall/location/58/2", jagadha.ParentId);
        Assert.StartsWith("Jagadha: 12 RDB blocks, start N0000000.RDB", jagadha.Detail, StringComparison.Ordinal);
        Assert.All(catalog.Entries.Where(entry => entry.Id != jagadha.Id && entry.Id != DaggerfallWorldIds.World),
            static entry => Assert.Equal(WorldCapabilities.None, entry.Capabilities));

        var level = await source.LoadLevelAsync(jagadha.Id, token);
        Assert.NotNull(level);
        Assert.Equal(12, level.Blocks.Slots.Count);
        Assert.All(level.Blocks.Slots, static slot => Assert.True(slot.Resolution is { IsResolved: true }, slot.Name));
        Assert.Equal(12, level.Blocks.Placed.Count);
        Assert.Equal(SceneCells, level.Cells);
        Assert.Equal("N0000000.RDB", level.StartSlot?.Name);
        Assert.Equal((0, 0), ((int)level.StartSlot!.Cell.X, (int)level.StartSlot.Cell.Z));
        Assert.NotNull(await source.LoadModelAsync(jagadha.Id, token));

        var map = await source.LoadWorldMapAsync(token);
        Assert.Empty(map.Document.Layers[3].Markers);
        Assert.Equal("Locations: none, the install holds no MAPS.BSA; the region 58 tables place their 6 locations " +
                     "on a 10 x 10 map-pixel world, not on this map", map.Document.Layers[3].Label);

        var arena2 = Arena2(build);
        var tables = Open(arena2);
        var record = DaggerfallRecordSource.BuildDemoLocationRecord(tables, tables.Exteriors[2],
            DaggerfallRecordSource.BlockFormIds(arena2));
        var links = Enumerable.Range(0, 12)
            .Select(k => record.Fields[string.Create(CultureInfo.InvariantCulture, $"DungeonBlockRecord{k:D2}")])
            .OfType<uint>()
            .ToList();
        Assert.Equal(12, links.Count);
        Assert.Equal([0x15000000u, 0x15000001u, 0x15000002u, 0x15000003u, 0x15000004u], links.Distinct().Order());
    }

    /// <summary>The demo's region tables, which must read.</summary>
    private static Daggerfall1995RegionTables Open(string arena2)
    {
        var tables = Daggerfall1995RegionTables.TryOpen(arena2, out var reason);
        Assert.Null(reason);
        Assert.NotNull(tables);
        return tables;
    }

    /// <summary>The demo's ARENA2 under Sample, or the test is skipped.</summary>
    private static string Arena2(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(Prefix + build + @"\ARENA2");
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(Prefix + build + @"\ARENA2"));
        return folder!;
    }
}
