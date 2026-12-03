using System.Numerics;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using Slot = BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall.DaggerfallTestDungeonBuilder.Slot;
using TableBlock = BethesdaMultitool.Tests.Core.Formats.Daggerfall.Daggerfall1995TableBytes.Block;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     A 1995 demo's MAPDITEM dungeon carried into the retail dungeon record (DF95-REGION-TABLES,
///     <see cref="DaggerfallDungeonRecord.TryFromDemo1995" />) on the synthetic tables of
///     <see cref="Daggerfall1995TableBytes" />: the record's layout, header length, slot capacity and source offset;
///     FALL.EXE's name; each block at the cell (x, -z) because FALL.EXE 1995 offsets a block by -2,048 z where retail
///     adds +2,048 z; the A block and z -128 refused; the census listing only the record's own slots; the native row's
///     10-byte dungeon header, MAPDITEM offset and grid rule; and the scene placing the block stored at (1, 2) where
///     FALL.EXE 1995 puts it, not where the retail rule would.
/// </summary>
public sealed class DaggerfallDungeon1995RecordTests
{
    private static readonly (int X, int Z)[] StandardCells = [(0, 0), (1, 0), (1, -2), (-1, 0), (0, 1), (2, 0)];

    private static readonly string[] StandardNames =
        ["N0000005.RDB", "N0000006.RDB", "N0000007.RDB", "B0000000.RDB", "W0000000.RDB", "L0000000.RDB"];

    /// <summary>A companion resolver that finds nothing.</summary>
    private static readonly ModelCompanionResolver Nothing =
        static (_, _, _) => ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>([]);

    /// <summary>
    ///     The standard dungeon carries: layout Demo1995, a 10-byte dungeon header at +116 and its blocks at +126, six
    ///     slots, the source offset 12 (4 + 8 + its offset 0), FALL.EXE's name, root serial 0x07D90001 and location id
    ///     2009 from its header, its origin at the header's X and Z, and each block at (x, -z) with its letter index
    ///     and counter number, so the retail namer writes exactly the 1995 names. Near misses: the stored z kept (the
    ///     block of (1, 2) at (1, 2)); the 17-byte retail header (+133).
    /// </summary>
    [Fact]
    public void TryFromDemo1995_CarriesTheRecordWithItsRowsNegated()
    {
        var dungeon = Assert.Single(Daggerfall1995RegionTablesTests.Standard().Dungeons);

        Assert.True(DaggerfallDungeonRecord.TryFromDemo1995(dungeon, out var record, out var reason), reason);

        Assert.Equal(DaggerfallDungeonRecordLayout.Demo1995, record.Layout);
        Assert.Equal((10, 6, 12), (record.DungeonHeaderLength, record.SlotCapacity, record.SourceOffset));
        Assert.Equal((116, 126, 150), (record.DungeonHeaderOffset, record.SlotsOffset, record.Bytes.Length));
        Assert.Equal(Daggerfall1995RegionTables.DungeonName, record.Name);
        Assert.Equal((0x07D90001u, (ushort)2009), (record.RootSerial, record.LocationId));
        Assert.Equal((0x2B800, 0xD800), (record.OriginX, record.OriginZ));
        Assert.Equal(6, record.BlockCount);
        Assert.Equal(StandardCells, record.Blocks.Select(static block => ((int)block.X, (int)block.Z)));
        Assert.Equal(StandardNames, record.Blocks.Select(static block => DaggerfallDungeonBlockName.Resolve(block)));
        Assert.Equal([true, false, false, false, false, false],
            record.Blocks.Select(static block => block.IsStartingBlock));
        Assert.Equal(0, record.NonZeroUnusedSlots);
    }

    /// <summary>
    ///     An A block (letter index 3, where the retail letters hold S) and a block at stored z -128 (whose negation no
    ///     signed byte holds) cannot be carried, each with its reason; the "A block" variant's other six slots do not
    ///     matter.
    /// </summary>
    [Fact]
    public void TryFromDemo1995_RefusesWhatTheRetailRecordCannotHold()
    {
        var withA = Parse(Daggerfall1995TableBytes.StandardDungeon(new TableBlock(0, 1, 0x1800)));
        var far = Parse(Daggerfall1995TableBytes.StandardDungeon(new TableBlock(0, -128, 0x2000)));

        Assert.False(DaggerfallDungeonRecord.TryFromDemo1995(withA, out var none, out var reason));
        Assert.Null(none);
        Assert.Equal("slot 6 is an A block (letter index 3), which the retail letters NWLSBM name S", reason);
        Assert.False(DaggerfallDungeonRecord.TryFromDemo1995(far, out _, out var farReason));
        Assert.Equal("slot 6 sits at stored z -128, whose retail cell (x, 128) a signed byte cannot hold", farReason);
    }

    /// <summary>
    ///     The census of a 1995 record lists its own six slots and its 1995 evidence; a retail record from
    ///     <see cref="DaggerfallTestDungeonBuilder" /> still lists all 32 (the control: the fixed table's capacity).
    ///     The dungeon record row slices the 10-byte header (20 hex digits; retail 34), sits at the MAPDITEM offset 12
    ///     for the record's 150 bytes, states the 1995 grid rule and layout, and gives each slot its stored z; the
    ///     retail row keeps offset 0, no layout and no stored z.
    /// </summary>
    [Fact]
    public void CensusAndNativeRow_FollowTheRecordsOwnLayout()
    {
        var token = TestContext.Current.CancellationToken;
        var dungeon = Assert.Single(Daggerfall1995RegionTablesTests.Standard().Dungeons);
        Assert.True(DaggerfallDungeonRecord.TryFromDemo1995(dungeon, out var record, out _));
        var source = new InMemoryAssetSource("df95-dungeon");
        var item = new ModelSourceItem(source, source.Add("MAPDITEM.007",
            Daggerfall1995TableBytes.MapDItem([Daggerfall1995TableBytes.StandardDungeon()])));
        var blocks = DaggerfallSceneBlocks.Place(item, record, Nothing, token);

        var census = DaggerfallSceneCoverage.BuildDungeon(item.Reference, record, blocks, [], token);

        Assert.Equal(6, census.Elements.Count(static element => element.Identity.StartsWith("slot:",
            StringComparison.Ordinal)));
        Assert.Equal(DaggerfallSceneCoverage.Demo1995DungeonCensusEvidence, census.CensusEvidence);
        Assert.True(DaggerfallDungeonRecord.TryParse(DaggerfallTestDungeonBuilder.Record("Test Hold",
            [new Slot(0, 0, 0, 0, true)]), out var retail, out _));
        var retailBlocks = DaggerfallSceneBlocks.Place(item, retail, Nothing, token);
        var retailCensus = DaggerfallSceneCoverage.BuildDungeon(item.Reference, retail, retailBlocks, [], token);
        Assert.Equal(32, retailCensus.Elements.Count(static element => element.Identity.StartsWith("slot:",
            StringComparison.Ordinal)));

        var row = DaggerfallSceneNativeState.Dungeon(record, item, blocks, ModelNativeDetail.Metadata);
        using (var json = JsonDocument.Parse(row.PayloadJson))
        {
            var root = json.RootElement;
            Assert.Equal(20, root.GetProperty("dungeonHeader").GetString()!.Length);
            Assert.Equal(DaggerfallSceneNativeState.Demo1995GridRule, root.GetProperty("gridRule").GetString());
            Assert.True(root.TryGetProperty("layout", out _));
            Assert.Equal([0, 0, 2, 0, -1, 0],
                root.GetProperty("slots").EnumerateArray()
                    .Select(static slot => slot.GetProperty("storedZ").GetInt32()));
        }

        Assert.Equal((12L, 150L), (row.SourceLocation!.ByteOffset, row.SourceLocation.ByteLength));
        var retailRow = DaggerfallSceneNativeState.Dungeon(retail, item, retailBlocks, ModelNativeDetail.Metadata);
        using (var json = JsonDocument.Parse(retailRow.PayloadJson))
        {
            var root = json.RootElement;
            Assert.Equal(34, root.GetProperty("dungeonHeader").GetString()!.Length);
            Assert.False(root.TryGetProperty("layout", out _));
            Assert.False(root.GetProperty("slots")[0].TryGetProperty("storedZ", out _));
        }

        Assert.Equal(0L, retailRow.SourceLocation!.ByteOffset);
    }

    /// <summary>
    ///     The scene places the 1995 block stored at (1, 2) where FALL.EXE 1995 puts it: its model at the block origin
    ///     lands at 256 (0 + 2048 x 1, 0, 2048 - 0 - 2048 x (-2)) = (524288, 0, 1572864), the cell (1, -2). Control: a
    ///     retail record with a slot at (1, 2) puts the same model at 256 (2048, 0, 2048 - 4096) = (524288, 0,
    ///     -524288). The read goes through <see cref="DaggerfallDungeonSceneModelReader.ReadRecord" /> with the texture
    ///     context a block draws with alone, MAPDITEM as the item; its dungeon row names the 1995 grid rule.
    /// </summary>
    [Fact]
    public void ReadRecord_PlacesThe1995RowsTowardMinusZ()
    {
        var token = TestContext.Current.CancellationToken;
        var companions = DaggerfallSceneTestSupport.Companions();
        companions["N0000005.RDB"] = OriginBlock();
        companions["N0000006.RDB"] = OriginBlock();
        var dungeonBytes = Daggerfall1995TableBytes.MapDItem([
            new Daggerfall1995TableBytes.Dungeon(2002, 0x2B800, 0xD800, 2009,
                [new TableBlock(0, 0, 0x0400), new TableBlock(1, 2, 0x0000)])
        ]);
        var dungeon = ParseDungeon(dungeonBytes);
        Assert.Equal(2, dungeon.Blocks.Count);
        Assert.True(DaggerfallDungeonRecord.TryFromDemo1995(dungeon, out var record, out _));

        var document = ReadRecord(record, dungeonBytes, companions, token);

        Assert.Equal(new Vector3(524288, 0, 1572864),
            DaggerfallSceneTestSupport.Root(document, "block:1/object:0").LocalTransform.Translation);
        Assert.Equal(new Vector3(0, 0, 524288),
            DaggerfallSceneTestSupport.Root(document, "block:0/object:0").LocalTransform.Translation);
        using (var row = JsonDocument.Parse(Assert.Single(document.NativeStates,
                   static state => state.Kind == DaggerfallSceneNativeState.DungeonKind).PayloadJson))
        {
            Assert.Equal(DaggerfallSceneNativeState.Demo1995GridRule,
                row.RootElement.GetProperty("gridRule").GetString());
        }

        var retailCompanions = DaggerfallSceneTestSupport.Companions();
        retailCompanions["N0000000.RDB"] = OriginBlock();
        retailCompanions["N0000001.RDB"] = OriginBlock();
        var retail = DaggerfallSceneTestSupport.ReadDungeon(DaggerfallTestDungeonBuilder.Record("Test Hold",
            [new Slot(0, 0, 0, 0, true), new Slot(1, 2, 0, 1)]), retailCompanions, cancellationToken: token).Document;
        Assert.Equal(new Vector3(524288, 0, -524288),
            DaggerfallSceneTestSupport.Root(retail, "block:1/object:0").LocalTransform.Translation);
    }

    /// <summary>The standard tables with a dungeon of its own, its one dungeon.</summary>
    private static Daggerfall1995Dungeon Parse(Daggerfall1995TableBytes.Dungeon dungeon)
    {
        return ParseDungeon(Daggerfall1995TableBytes.MapDItem([dungeon]));
    }

    /// <summary>The standard tables with MAPDITEM's bytes of their own, its one dungeon.</summary>
    private static Daggerfall1995Dungeon ParseDungeon(byte[] dungeonBytes)
    {
        var exteriors = Daggerfall1995TableBytes.StandardExteriors();
        var tables = Daggerfall1995RegionTables.Parse(new Daggerfall1995Config(7, 5, 'd'),
            Daggerfall1995TableBytes.MapTable(exteriors),
            Daggerfall1995TableBytes.MapIndex(Daggerfall1995TableBytes.StandardIndex()),
            Daggerfall1995TableBytes.MapPItem(exteriors), dungeonBytes);
        return Assert.Single(tables.Dungeons);
    }

    /// <summary>A one-list RDB block whose only object is a model of the test mesh at the block origin.</summary>
    private static byte[] OriginBlock()
    {
        var builder = new DaggerfallTestBlockBuilder();
        builder.Reference(0, DaggerfallSceneTestSupport.MeshName);
        builder.AddModel(0, (0, 0, 0), (0, 0, 0), 0);
        return builder.Build();
    }

    /// <summary>
    ///     Reads a carried record through ReadRecord, MAPDITEM's bytes as the item, the companions beside it.
    /// </summary>
    private static ModelDocument ReadRecord(DaggerfallDungeonRecord record, byte[] dungeonBytes,
        IReadOnlyDictionary<string, byte[]> companions, CancellationToken cancellationToken)
    {
        var source = new InMemoryAssetSource("df95-dungeon-scene");
        foreach (var (name, bytes) in companions)
        {
            source.Add(name, bytes);
        }

        var item = new ModelSourceItem(source, source.Add("MAPDITEM.007", dungeonBytes));
        using var stream = new MemoryStream(dungeonBytes, false);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, stream, cache, ModelNativeDetail.Metadata, null, null,
                ModelReadPurpose.Inspection);
            var document = new DaggerfallDungeonSceneModelReader().ReadRecord(item, context, record,
                DaggerfallTextureVariants.DungeonBlockAlone, cancellationToken).Document;
            SceneValidation.ValidateStructure(document, cancellationToken);
            return document;
        }
        finally
        {
            cache.DisposeAsync().AsTask().GetAwaiter().GetResult();
            source.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

}
