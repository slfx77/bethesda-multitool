using System.Globalization;
using System.Numerics;
using System.Text.Json;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using Slot = BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall.DaggerfallTestDungeonBuilder.Slot;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The whole-dungeon scene reader and the MAPS.BSA dungeon source on synthetic records: every slot placed at its grid
///     cell with Z negated, a block used twice placed twice, its lights' native rows at the same cells, unresolved blocks
///     kept native, and the source's region paths, exact record bytes and table-entry provenance. Expected values are
///     worked out from the stated rules.
/// </summary>
public sealed class DaggerfallDungeonSceneModelReaderTests : IDisposable
{
    private readonly ClassicContainerFixture _fixture = new();

    /// <inheritdoc />
    public void Dispose()
    {
        _fixture.Dispose();
    }

    /// <summary>
    ///     Slots (0, 0) and (0, 1) name the same block, (1, 0) another. The model at (100, 0, 100) lands at 256 (100, 0,
    ///     2048 - 100) = (25600, 0, 498688) in slot 0 and at z = 256 (2048 - 100 - 2048) = -25600 in slot 2 (Z not negated
    ///     would give 1022976); slot 1's model at the origin lands at 256 (2048, 0, 2048) = (524288, 0, 524288) (X negated
    ///     would give -524288). The shared block keeps one block row naming both slots.
    /// </summary>
    [Fact]
    public void EachSlot_PlacesItsBlockAtItsCell_WithZNegated()
    {
        var companions = DaggerfallSceneTestSupport.Companions();
        companions["N0000000.RDB"] = Block((100, 0, 100), withFlat: false);
        companions["W0000001.RDB"] = Block((0, 0, 0), withFlat: true);
        var record = DaggerfallTestDungeonBuilder.Record("Test Hold",
            [new Slot(0, 0, 0, 0, true), new Slot(1, 0, 1, 1), new Slot(0, 1, 0, 0)], doors: 2);
        var document = DaggerfallSceneTestSupport.ReadDungeon(record, companions).Document;

        Assert.Equal(DaggerfallDungeonSceneFormat.FormatId, document.SourceFormat);
        Assert.Equal("Test Hold", document.Name);
        Assert.Equal(new Vector3(25600, 0, 498688),
            DaggerfallSceneTestSupport.Root(document, "block:0/object:0").LocalTransform.Translation);
        Assert.Equal(new Vector3(524288, 0, 524288),
            DaggerfallSceneTestSupport.Root(document, "block:1/object:0").LocalTransform.Translation);
        Assert.Equal(new Vector3(524288, 0, 524288),
            DaggerfallSceneTestSupport.Root(document, "block:1/flat:1").LocalTransform.Translation);
        Assert.Equal(new Vector3(25600, 0, -25600),
            DaggerfallSceneTestSupport.Root(document, "block:2/object:0").LocalTransform.Translation);
        Assert.Equal(2, document.Meshes.Count);

        using var dungeon = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == DaggerfallSceneNativeState.DungeonKind).PayloadJson);
        var slots = dungeon.RootElement.GetProperty("slots");
        Assert.Equal(new[] { "N0000000.RDB", "W0000001.RDB", "N0000000.RDB" },
            slots.EnumerateArray().Select(static slot => slot.GetProperty("block").GetString()));
        Assert.True(slots[0].GetProperty("start").GetBoolean());
        Assert.Equal(2, dungeon.RootElement.GetProperty("doors").GetInt32());
        Assert.Equal("d0d0d0d0d0d0d1d1d1d1d1d1", dungeon.RootElement.GetProperty("doorBytes").GetString());
        var blockRows = document.NativeStates.Where(static row => row.Kind == DaggerfallSceneNativeState.BlockKind)
            .Select(static row => JsonDocument.Parse(row.PayloadJson)).ToList();
        try
        {
            Assert.Equal(2, blockRows.Count);
            var shared = Assert.Single(blockRows,
                static row => row.RootElement.GetProperty("name").GetString() == "N0000000.RDB");
            Assert.Equal(new[] { 0, 2 },
                shared.RootElement.GetProperty("slots").EnumerateArray().Select(static slot => slot.GetInt32()));
        }
        finally
        {
            blockRows.ForEach(static row => row.Dispose());
        }

        Assert.Equal(3, document.NativeStates.Count(static row => row.Kind == DaggerfallSceneNativeState.PlacementsKind));
    }

    /// <summary>
    ///     A light's native row follows its block's cell exactly as a placement does: the light at (3, -4, 5) of a block
    ///     placed at (0, 0) and again at (-2, 3) has the document positions 256 (3, 4, 2048 - 5) = (768, 1024, 523008) and
    ///     256 (3 - 4096, 4, 2048 - 5 - 6144) = (-1047808, 1024, -1049856), the second also the translation of the model
    ///     beside it. Wrong readings at (-2, 3): X negated gives 1049344 for x, Z not negated 2095872 for z, and the mirror
    ///     omitted -1571584 for z.
    /// </summary>
    [Fact]
    public void Lights_FollowTheirBlockCell()
    {
        var companions = DaggerfallSceneTestSupport.Companions();
        var builder = new DaggerfallTestBlockBuilder();
        builder.Reference(0, DaggerfallSceneTestSupport.MeshName);
        builder.AddModel(0, (3, -4, 5), (0, 0, 0), 0);
        builder.AddLight(0, (3, -4, 5), 384, 7);
        companions["N0000000.RDB"] = builder.Build();
        var record = DaggerfallTestDungeonBuilder.Record("Test Hold",
            [new Slot(0, 0, 0, 0, true), new Slot(-2, 3, 0, 0)]);
        var document = DaggerfallSceneTestSupport.ReadDungeon(record, companions).Document;

        var rows = document.NativeStates.Where(static row => row.Kind == DaggerfallSceneNativeState.LightsKind)
            .Select(static row => JsonDocument.Parse(row.PayloadJson)).ToList();
        try
        {
            Assert.Equal(2, rows.Count);
            var bySlot = rows.ToDictionary(static row => row.RootElement.GetProperty("slot").GetInt32());
            AssertLight(bySlot[0], [0, 0], [768d, 1024d, 523008d]);
            AssertLight(bySlot[1], [-2, 3], [-1047808d, 1024d, -1049856d]);
        }
        finally
        {
            rows.ForEach(static row => row.Dispose());
        }

        Assert.Equal(new Vector3(-1047808, 1024, -1049856),
            DaggerfallSceneTestSupport.Root(document, "block:1/object:0").LocalTransform.Translation);
    }

    /// <summary>
    ///     A slot whose block is absent stays native with its reason and the dungeon is still placed from its other slots;
    ///     the census types the placed slot, keeps the missing and unused slots native, and covers the placed block once.
    /// </summary>
    [Fact]
    public void MissingBlock_StaysNative_AndTheRestIsPlaced()
    {
        var companions = DaggerfallSceneTestSupport.Companions();
        companions["N0000000.RDB"] = Block((0, 0, 0), withFlat: false);
        var record = DaggerfallTestDungeonBuilder.Record("Test Hold",
            [new Slot(0, 0, 0, 0, true), new Slot(-1, 0, 0, 9)]);
        var result = DaggerfallSceneTestSupport.ReadDungeon(record, companions);
        var document = result.Document;

        Assert.Single(document.Nodes, static node => node.Name.StartsWith("block:", StringComparison.Ordinal));
        Assert.Contains(document.Diagnostics,
            static diagnostic => diagnostic.Code == DaggerfallSceneDiagnostics.BlockUnresolved);
        using var dungeon = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == DaggerfallSceneNativeState.DungeonKind).PayloadJson);
        var missing = dungeon.RootElement.GetProperty("slots")[1];
        Assert.False(missing.GetProperty("resolved").GetBoolean());
        Assert.Contains("N0000009.RDB is in no block source", missing.GetProperty("reason").GetString(),
            StringComparison.Ordinal);
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("slot:0").Kind);
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, result.Coverage.GetClassification("slot:1").Kind);
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, result.Coverage.GetClassification("slot:31").Kind);
        Assert.Equal(ModelSourceCoverageKind.Typed,
            result.Coverage.GetClassification("block:N0000000.RDB/references").Kind);
    }

    /// <summary>A dungeon none of whose blocks resolves is declined; a record whose length breaks the arithmetic is refused.</summary>
    [Fact]
    public void NoBlock_IsDeclined_AndAMalformedRecordIsRefused()
    {
        var record = DaggerfallTestDungeonBuilder.Record("Test Hold", [new Slot(0, 0, 0, 9, true)]);
        Assert.Throws<NotSupportedException>(() =>
            DaggerfallSceneTestSupport.ReadDungeon(record, DaggerfallSceneTestSupport.Companions()));
        var longer = record.Concat(new byte[] { 0 }).ToArray();
        Assert.Throws<InvalidDataException>(() =>
            DaggerfallSceneTestSupport.ReadDungeon(longer, DaggerfallSceneTestSupport.Companions()));
        Assert.Equal(ModelProbeKind.NotAModel,
            DaggerfallDungeonSceneModelProbe.Probe(DaggerfallRdbSceneModelReaderTests.Candidate(longer)).Kind);
        Assert.Equal(ModelProbeKind.Unsupported, DaggerfallDungeonSceneModelProbe.Probe(
            DaggerfallRdbSceneModelReaderTests.Candidate(DaggerfallTestDungeonBuilder.Record("Empty", []))).Kind);
    }

    /// <summary>
    ///     MAPS.BSA, recognized by its 248-entry directory, lists every dungeon record as <c>&lt;region&gt;/&lt;name&gt;</c>
    ///     (a repeated name in one region as <c>name~1</c>) and serves exactly the record's bytes; any other archive is not
    ///     a dungeon index, and a table pointing past its entry fails the open.
    /// </summary>
    [Fact]
    public async Task DungeonSource_ListsRegionPaths_AndServesExactRecords()
    {
        var first = DaggerfallTestDungeonBuilder.Record("Test Hold", [new Slot(0, 0, 0, 0, true)], doors: 1);
        var second = DaggerfallTestDungeonBuilder.Record("Other Den", [new Slot(0, 0, 4, 3, true)]);
        var repeat = DaggerfallTestDungeonBuilder.Record("Test Hold", [new Slot(0, 0, 5, 1, true)]);
        var path = _fixture.WriteNamedBsa(DaggerfallTestDungeonBuilder.MapsEntries(new Dictionary<int, byte[]>
        {
            [17] = DaggerfallTestDungeonBuilder.Table(first, second, repeat),
            [0] = DaggerfallTestDungeonBuilder.Table(second)
        }));
        await using var source = DaggerfallDungeonSource.TryOpen(path);
        Assert.NotNull(source);
        var entries = new List<Slfx77.Multitool.Core.Assets.AssetEntry>();
        await foreach (var entry in source.EnumerateAsync(cancellationToken: TestContext.Current.CancellationToken))
        {
            entries.Add(entry);
        }

        Assert.Equal(new[] { "Alik'r Desert/Other Den", "Daggerfall/Test Hold", "Daggerfall/Other Den", "Daggerfall/Test Hold~1" },
            entries.Select(static entry => entry.Reference.Path));
        Assert.EndsWith("|MAPDITEM.017|dungeon 0 at 28+" + first.Length.ToString(CultureInfo.InvariantCulture) +
                        "|table entry word 0x0A00, exterior location 100", entries[1].Provenance, StringComparison.Ordinal);
        Assert.EndsWith("|table entry word 0x0A02, exterior location 102", entries[3].Provenance,
            StringComparison.Ordinal);
        await using (var stream = await source.OpenReadAsync(entries[1].Reference, TestContext.Current.CancellationToken))
        {
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy, TestContext.Current.CancellationToken);
            Assert.Equal(first, copy.ToArray());
        }

        var daggerfall = new List<string>();
        await foreach (var entry in source.EnumerateAsync("Daggerfall", TestContext.Current.CancellationToken))
        {
            daggerfall.Add(entry.Reference.Path);
        }

        Assert.Equal(3, daggerfall.Count);
        Assert.Null(DaggerfallDungeonSource.TryOpen(_fixture.WriteNamedBsa(("SMALL.SCN", new byte[] { 1 }, false))));
        var broken = DaggerfallTestDungeonBuilder.Table(first);
        broken[4] = 200;
        Assert.Throws<InvalidDataException>(() => DaggerfallDungeonSource.TryOpen(_fixture.WriteNamedBsa(
            DaggerfallTestDungeonBuilder.MapsEntries(new Dictionary<int, byte[]> { [3] = broken }))));
        Assert.Equal<long?>(first.Length, entries[1].Length);
    }

    /// <summary>Checks one placed block's lights row: its grid cell and its one light's source and document positions.</summary>
    private static void AssertLight(JsonDocument row, int[] grid, double[] documentPosition)
    {
        Assert.Equal(grid, row.RootElement.GetProperty("grid").EnumerateArray().Select(static value => value.GetInt32()));
        var light = Assert.Single(row.RootElement.GetProperty("lights").EnumerateArray());
        Assert.Equal(new[] { 3, -4, 5 },
            light.GetProperty("position").EnumerateArray().Select(static value => value.GetInt32()));
        Assert.Equal(documentPosition,
            light.GetProperty("documentPosition").EnumerateArray().Select(static value => value.GetDouble()));
        Assert.Equal(384, light.GetProperty("radius").GetInt32());
    }

    /// <summary>One block whose single model names the solid mesh, optionally with one flat after it.</summary>
    private static byte[] Block((int X, int Y, int Z) position, bool withFlat)
    {
        var builder = new DaggerfallTestBlockBuilder();
        builder.Reference(0, DaggerfallSceneTestSupport.MeshName);
        builder.AddModel(0, position, (0, 0, 0), 0);
        if (withFlat)
        {
            builder.AddFlat(0, position, 210, 0);
        }

        return builder.Build();
    }
}
