using System.Globalization;
using System.Numerics;
using System.Text.Json;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using Slot = BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall.DaggerfallTestDungeonBuilder.Slot;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The whole-dungeon scene reader and the MAPS.BSA dungeon source on synthetic records: every slot placed at its grid
///     cell with Z negated, a block used twice placed twice, its lights' native rows at the same cells, unresolved blocks
///     kept native, FALL.EXE's grid deletion of 703 and 704 models off the grid origin, its start marker only in the start
///     slot and its object serials (B5), and the source's region paths, exact record bytes and table-entry provenance.
///     Expected values are worked out from the stated rules.
/// </summary>
public sealed class DaggerfallDungeonSceneModelReaderTests : IDisposable
{
    /// <summary>The meshes the grid-deletion block names besides the usual 5090.</summary>
    private static readonly string[] GridDeletionMeshIds = ["70300", "70301", "70500"];

    /// <summary>The model placements the grid-deletion dungeon keeps (see the test).</summary>
    private static readonly string[] GridKeptIdentities =
    [
        "block:0/object:2", "block:0/object:3", "block:1/object:2", "block:1/object:3", "block:2/object:0",
        "block:2/object:1", "block:2/object:2", "block:2/object:3"
    ];

    /// <summary>The model placements FALL.EXE deletes in the grid-deletion dungeon.</summary>
    private static readonly string[] GridDeletedIdentities =
        ["block:0/object:0", "block:0/object:1", "block:1/object:0", "block:1/object:1"];

    /// <summary>The (slot, ordinal) of every deleted model row, in row order.</summary>
    private static readonly (int Slot, int Ordinal)[] GridDeletedRows = [(0, 0), (0, 1), (1, 0), (1, 1)];

    /// <summary>
    ///     The grid-deletion dungeon's editor-layer placements (owner ruling 2026-10-14) in composition order, each with its
    ///     translation worked out from FALL.EXE's placement, 256 (x + 2048 X, -y, 2048 - z - 2048 Z) for the model's (x, y, z)
    ///     and its slot's grid cell (X, Z): slot 0 at (1, 0) and slot 1 at (0, -1) place their deleted 70300 (x 0) and 70301
    ///     (x 100) and their list-2 model (x 400); slot 2 at (0, 0) only its list-2 model.
    /// </summary>
    private static readonly (string Identity, Vector3 Translation)[] GridEditorPlacements =
    [
        ("block:0/deleted:0", new Vector3(524288, 0, 524288)), ("block:0/deleted:1", new Vector3(549888, 0, 524288)),
        ("block:0/unloaded:4", new Vector3(626688, 0, 524288)), ("block:1/deleted:0", new Vector3(0, 0, 1048576)),
        ("block:1/deleted:1", new Vector3(25600, 0, 1048576)), ("block:1/unloaded:4", new Vector3(102400, 0, 1048576)),
        ("block:2/unloaded:4", new Vector3(102400, 0, 524288))
    ];

    /// <summary>The grid-deletion block's placements when it is read alone.</summary>
    private static readonly string[] BlockAloneIdentities = ["object:0", "object:1", "object:2", "object:3"];

    /// <summary>The grid-deletion block's loaded models whose slot reads 703 or 704.</summary>
    private static readonly int[] GridDeletableOrdinals = [0, 1];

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
    ///     FALL.EXE's grid deletion (read from code, verified by emulation in both builds) on one 4 x 4 block placed three
    ///     times: slot 0 at (1, 0) with the start flag set, slot 1 at (0, -1), slot 2 at (0, 0). List 0 holds four models
    ///     naming the slot texts 70300, 70301, 70500 and 5090 (ordinals 0 to 3) and list 2, which FALL.EXE never loads, a
    ///     fifth naming 70300 (ordinal 4). At (0, 0) all four loaded models are placed. Off the origin the 70300 and the
    ///     70301 (both read 703) are native rows marked deleted, with the rule's reason and no object root, while the 70500
    ///     (705) and the 5090 are placed: the start flag on slot 0 saves nothing (the code reads the grid bytes) and (0, -1)
    ///     rejects an x-only reading. The list-2 model stays unloaded and is never counted as deleted. One diagnostic counts
    ///     four deletions in two slots; the census types the 70300's and 70301's nodes, deleted in slots 0 and 1 and placed
    ///     in slot 2 (a census that walked only a block's first slot would keep them NativeOnly); the block row lists
    ///     ordinals 0 and 1. Rejects a reader that deletes nothing (twelve placements), one that deletes outside the start
    ///     block (slot 0's 70300 placed, slot 2's deleted), one that deletes by x alone (slot 1's placed), one that also
    ///     deletes in unloaded lists (six deleted rows) and one that compares the whole id with 70300 (the 70301 placed).
    ///     Editor layer (owner ruling 2026-10-14): the four deleted models and the three list-2 models place again, after
    ///     the kept ones, as the seven members of the default-off editor set, in slot then object order, each at FALL.EXE's
    ///     translation for its slot's cell (<see cref="GridEditorPlacements" />), named in their rows' editorIdentity, so
    ///     the census types the list-2 model too and the pre-pass counts 5 + 5 + 5 placements of the same four meshes.
    ///     Rejects a layer that leaves out the deleted or the unloaded models, places them without their grid cell or as
    ///     kept object:k nodes, or declares the set on by default.
    /// </summary>
    [Fact]
    public void GridDeletion_DropsSlots703And704OffTheGridOrigin()
    {
        var bytes = GridDeletionBlock();
        var companions = GridDeletionCompanions();
        companions["N0000000.RDB"] = bytes;
        var record = DaggerfallTestDungeonBuilder.Record("Test Hold",
            [new Slot(1, 0, 0, 0, true), new Slot(0, -1, 0, 0), new Slot(0, 0, 0, 0)]);
        var result = DaggerfallSceneTestSupport.ReadDungeon(record, companions);
        var document = result.Document;

        var roots = DefaultRoots(document);
        Assert.All(GridKeptIdentities, identity => Assert.Contains(identity, roots));
        Assert.All(GridDeletedIdentities,
            identity => Assert.DoesNotContain(document.Nodes, node => node.Name == identity));
        Assert.Equal(GridKeptIdentities.Length,
            roots.Count(static name => name.Contains("/object:", StringComparison.Ordinal)));
        var models = ModelRows(document);
        Assert.Equal(15, models.Count);
        Assert.Equal(GridDeletedRows,
            models.Where(static row => row.Deleted).Select(static row => (row.Slot, row.Ordinal)));
        Assert.All(models.Where(static row => row.Ordinal == 4), static row =>
        {
            Assert.False(row.Loaded);
            Assert.False(row.Deleted);
            Assert.Contains("load_dungeon_block", row.Reason, StringComparison.Ordinal);
        });
        var deleted = Assert.Single(models, static row => row is { Slot: 1, Ordinal: 1 });
        Assert.True(deleted.Loaded);
        Assert.Null(deleted.Identity);
        Assert.Contains("holds '70301', whose first 3 characters read 703", deleted.Reason, StringComparison.Ordinal);
        Assert.Contains("grid (0, -1)", deleted.Reason, StringComparison.Ordinal);
        Assert.Contains(DaggerfallSceneBlock.GridDeletionRuleId, deleted.Reason, StringComparison.Ordinal);
        Assert.Equal("block:2/object:0", Assert.Single(models, static row => row is { Slot: 2, Ordinal: 0 }).Identity);

        var editor = Assert.Single(document.LayerSets,
            static set => set.Id == DaggerfallSceneBlock.EditorLayerSet);
        Assert.False(editor.DefaultOn);
        Assert.Equal(GridEditorPlacements.Select(static placement => placement.Identity),
            editor.Members.Select(index => document.Nodes[index].Name));
        var rootNodes = document.Scenes[document.DefaultSceneIndex].RootNodeIndices;
        for (var member = 0; member < editor.Members.Count; member++)
        {
            var node = editor.Members[member];
            Assert.Contains(node, rootNodes);
            Assert.True(Vector3.Distance(GridEditorPlacements[member].Translation,
                document.Nodes[node].LocalTransform.Translation) < 1e-3f, GridEditorPlacements[member].Identity);
        }

        Assert.Equal(GridEditorPlacements.Select(static placement => placement.Identity),
            models.Select(static row => row.EditorIdentity).OfType<string>());
        Assert.All(models.Where(static row => row.Identity is not null),
            static row => Assert.Null(row.EditorIdentity));

        var culture = CultureInfo.InvariantCulture;
        var message = Assert.Single(document.Diagnostics,
                static candidate => candidate.Code == DaggerfallSceneDiagnostics.GridDeletedModels).Message
            .Resolve(SharedStrings.Create(culture));
        Assert.StartsWith("4 model(s) in 2 block slot(s) off the dungeon's grid origin (N0000000.RDB (slot 0, grid " +
                          "(1, 0)), N0000000.RDB (slot 1, grid (0, -1)))", message, StringComparison.Ordinal);
        var unloaded = Assert.Single(document.Diagnostics,
                static candidate => candidate.Code == DaggerfallSceneDiagnostics.UnloadedObjects).Message
            .Resolve(SharedStrings.Create(culture));
        Assert.Contains("3 object(s) (3 model(s), 0 flat(s), 0 light(s))", unloaded, StringComparison.Ordinal);

        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification(NodeIdentity(models, 0)).Kind);
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification(NodeIdentity(models, 1)).Kind);
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification(NodeIdentity(models, 4)).Kind);
        var block = DaggerfallSceneBlock.Parse(bytes, "N0000000.RDB");
        var prePass = DaggerfallSceneMemory.Measure(
        [
            new DaggerfallScenePlacedBlock(0, block, 1, 0), new DaggerfallScenePlacedBlock(1, block, 0, -1),
            new DaggerfallScenePlacedBlock(2, block, 0, 0)
        ], false);
        Assert.Equal((15, 4), (prePass.Placements, prePass.DistinctMeshes));
        using var blockRow = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == DaggerfallSceneNativeState.BlockKind).PayloadJson);
        Assert.Equal(GridDeletableOrdinals,
            blockRow.RootElement.GetProperty("gridDeletable").EnumerateArray().Select(static value => value.GetInt32()));
    }

    /// <summary>
    ///     The deletion needs the MAPS.BSA grid entry, which a block read alone does not have: the same block read alone
    ///     places its four loaded models, the 70300 and the 70301 among them, marks no row deleted and raises no deletion
    ///     diagnostic, while its block row still names ordinals 0 and 1 and both readers declare the rule, whose handling
    ///     says a block read alone is drawn. Its editor layer holds the list-2 model alone, unloaded:4 at 256 (400, 0, 2048),
    ///     and no deleted model.
    /// </summary>
    [Fact]
    public void GridDeletion_NeedsTheGrid_SoABlockReadAloneDrawsThem()
    {
        var document = DaggerfallSceneTestSupport.ReadBlock(GridDeletionBlock(), GridDeletionCompanions()).Document;

        var roots = DefaultRoots(document);
        Assert.All(BlockAloneIdentities, identity => Assert.Contains(identity, roots));
        Assert.DoesNotContain(document.Nodes, static node => node.Name == "object:4");
        var editor = Assert.Single(document.LayerSets,
            static set => set.Id == DaggerfallSceneBlock.EditorLayerSet);
        var editorNode = document.Nodes[Assert.Single(editor.Members)];
        Assert.Equal("unloaded:4", editorNode.Name);
        Assert.True(Vector3.Distance(new Vector3(102400, 0, 524288), editorNode.LocalTransform.Translation) < 1e-3f);
        var models = ModelRows(document);
        Assert.Equal(5, models.Count);
        Assert.All(models, static row => Assert.False(row.Deleted));
        Assert.DoesNotContain(document.Diagnostics,
            static diagnostic => diagnostic.Code == DaggerfallSceneDiagnostics.GridDeletedModels);
        using var blockRow = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == DaggerfallSceneNativeState.BlockKind).PayloadJson);
        Assert.Equal(GridDeletableOrdinals,
            blockRow.RootElement.GetProperty("gridDeletable").EnumerateArray().Select(static value => value.GetInt32()));
        var rule = Assert.Single(new DaggerfallRdbSceneModelReader().FormatMetadata.AdmissionRules,
            static candidate => candidate.Id == DaggerfallSceneBlock.GridDeletionRuleId);
        Assert.Contains("in a block read alone, drawn", rule.Handling, StringComparison.Ordinal);
        Assert.Contains(new DaggerfallDungeonSceneModelReader().FormatMetadata.AdmissionRules,
            static candidate => candidate.Id == DaggerfallSceneBlock.GridDeletionRuleId);
    }

    /// <summary>
    ///     FALL.EXE's start marker and object serials (B5, read and verified on 647 of 647 objects): slot 0 places the 2 x 2
    ///     block N0000000.RDB at grid (1, 0) WITH the start flag, slot 1 the 2 x 2 block W0000001.RDB at (0, 0) without it,
    ///     root serial 0xC3820001 (location 50050, low word 1). The record-10 flat is a Start marker in slot 0 only: slot
    ///     1's sits at the grid origin, so a rule by grid position instead of the flag would swap them. Serials, worked out by
    ///     hand from the rule: slot 0's four cells take A 2 to 5; its objects in list order (lists 0, 1, 2, 3) take model
    ///     A 6, the start marker A 7, the record-11 quest marker B 0xFA00, the light A 8, the record-16 monster A 9, the
    ///     TEXTURE.210 flat A 10, the record-18 quest marker B 0xFA01 and the record-19 treasure A 11; its RDI object A 12;
    ///     slot 1's cells A 13 to 16, its record-10 flat nothing, its model A 17 and its record-20 flat A 18. So the markers
    ///     are 0xC3820008, 0xC382FA01, 0xC382000A, 0xC382FA02, 0xC382000C and (slot 1) 0xC3820013; putting records 11 and 18
    ///     on counter A, dropping the cells or the RDI object, or creating slot 1's record-10 object moves at least one of
    ///     them. The slot-1 record-10 flat keeps its flats row (no identity, the reason) and no marker row; nothing of a
    ///     marker is a node, while the models and the TEXTURE.210 flat are placed.
    /// </summary>
    [Fact]
    public void StartMarker_ExistsOnlyInTheStartSlot_AndMarkersCarryFallExesSerials()
    {
        var first = new DaggerfallTestBlockBuilder(2, 2);
        first.Reference(0, DaggerfallSceneTestSupport.MeshName);
        first.AddModel(0, (100, 0, 100), (0, 0, 0), 0);
        first.AddFlat(0, (1000, -64, 600), 199, 10);
        first.AddFlat(0, (10, 0, 10), 199, 11);
        first.AddLight(1, (5, 5, 5), 50);
        first.AddFlat(1, (20, 0, 20), 199, 16, 0, 4, 0, 0);
        first.AddFlat(2, (30, 0, 30), 210, 0);
        first.AddFlat(3, (40, 0, 40), 199, 18);
        first.AddFlat(3, (50, 0, 50), 199, 19);
        var second = new DaggerfallTestBlockBuilder(2, 2);
        second.Reference(0, DaggerfallSceneTestSupport.MeshName);
        second.AddFlat(0, (700, -32, 700), 199, 10);
        second.AddModel(0, (0, 0, 0), (0, 0, 0), 0);
        second.AddFlat(1, (60, 0, 60), 199, 20);
        var companions = DaggerfallSceneTestSupport.Companions();
        companions["N0000000.RDB"] = first.Build();
        companions["W0000001.RDB"] = second.Build();
        var record = DaggerfallTestDungeonBuilder.Record("Test Hold",
            [new Slot(1, 0, 0, 0, true), new Slot(0, 0, 1, 1)], locationId: 0xC382, serialLow: 1);
        var document = DaggerfallSceneTestSupport.ReadDungeon(record, companions).Document;

        var roots = DefaultRoots(document);
        Assert.Contains("block:0/object:0", roots);
        Assert.Contains("block:0/flat:5", roots);
        Assert.Contains("block:1/object:1", roots);
        Assert.DoesNotContain(roots, static name => name is "block:0/flat:1" or "block:1/flat:0" or "block:1/flat:2");
        (int Slot, int Ordinal, string? Role, uint Serial, string? Counter)[] expected =
        [
            (0, 1, "Start", 0xC3820008u, "A"), (0, 2, "Quest", 0xC382FA01u, "B"), (0, 4, "FixedMonster", 0xC382000Au, "A"),
            (0, 6, "Quest", 0xC382FA02u, "B"), (0, 7, "Treasure", 0xC382000Cu, "A"), (1, 2, "RandomFlat", 0xC3820013u, "A")
        ];
        Assert.Equal(expected, MarkerRows(document));

        var slotOneFlats = document.NativeStates.Where(static row => row.Kind == DaggerfallSceneNativeState.FlatsKind)
            .Select(static row => JsonDocument.Parse(row.PayloadJson)).ToList();
        try
        {
            var slotOne = Assert.Single(slotOneFlats, static row => row.RootElement.GetProperty("slot").GetInt32() == 1);
            var notCreated = slotOne.RootElement.GetProperty("flats")[0];
            Assert.Equal("Start", notCreated.GetProperty("markerRole").GetString());
            Assert.Equal(JsonValueKind.Null, notCreated.GetProperty("identity").ValueKind);
            Assert.Contains("creates no object", notCreated.GetProperty("reason").GetString(), StringComparison.Ordinal);
        }
        finally
        {
            slotOneFlats.ForEach(static row => row.Dispose());
        }

        var message = Assert.Single(document.Diagnostics,
                static diagnostic => diagnostic.Code == DaggerfallSceneDiagnostics.EditorFlats).Message
            .Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
        Assert.StartsWith("6 TEXTURE.199 marker flat(s) (1 Start, 2 Quest, 1 FixedMonster, 1 Treasure, 1 RandomFlat)",
            message, StringComparison.Ordinal);
        Assert.Contains("1 record-10 flat(s) outside the dungeon's start slot", message, StringComparison.Ordinal);
        Assert.Contains(DaggerfallDungeonSerials.RuleId, message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The serials need every used slot's block: with slot 1's block absent the markers keep their rows and roles but no
    ///     serial, and the row says why; a dungeon whose blocks all resolve but one has a single list across gives none
    ///     either (its walked lists are not four distinct lists).
    /// </summary>
    [Fact]
    public void Serials_AreNotGiven_WhenASlotIsMissingOrABlockIsTooNarrow()
    {
        var block = new DaggerfallTestBlockBuilder(2, 2);
        block.Reference(0, DaggerfallSceneTestSupport.MeshName);
        block.AddModel(0, (0, 0, 0), (0, 0, 0), 0);
        block.AddFlat(0, (10, 0, 10), 199, 19);
        var companions = DaggerfallSceneTestSupport.Companions();
        companions["N0000000.RDB"] = block.Build();
        var missing = DaggerfallTestDungeonBuilder.Record("Test Hold",
            [new Slot(0, 0, 0, 0, true), new Slot(1, 0, 0, 9)], locationId: 0xC382, serialLow: 1);
        var narrow = new DaggerfallTestBlockBuilder();
        narrow.Reference(0, DaggerfallSceneTestSupport.MeshName);
        narrow.AddModel(0, (0, 0, 0), (0, 0, 0), 0);
        companions["W0000001.RDB"] = narrow.Build();
        var tooNarrow = DaggerfallTestDungeonBuilder.Record("Test Hold",
            [new Slot(0, 0, 0, 0, true), new Slot(1, 0, 1, 1)], locationId: 0xC382, serialLow: 1);

        foreach (var (record, reason) in new[] { (missing, "place no block"), (tooNarrow, "1 x 1 object lists") })
        {
            var document = DaggerfallSceneTestSupport.ReadDungeon(record, companions).Document;
            var row = Assert.Single(MarkerRows(document));
            Assert.Equal((0, 1, "Treasure", 0u), (row.Slot, row.Ordinal, row.Role, row.Serial));
            Assert.Null(row.Counter);
            using var payload = JsonDocument.Parse(document.NativeStates.First(static state =>
                state.Kind == DaggerfallSceneNativeState.MarkersKind).PayloadJson);
            Assert.Contains(reason, payload.RootElement.GetProperty("serials").GetString(), StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     The dungeon's texture context (B5): CLIMATE.PAK holds 228 at the record's origin (class 3, digit 4, base 119) and
    ///     the location id is 50050, so sub_1478f's table is 123, 122, 119, 122, 120 (Watcom's rand seeded with 50050 gives
    ///     r = 4, 3, 0, 3, 1, restated in DaggerfallTextureVariantsTests) and the mesh's planes draw TEXTURE.122 (stored 120),
    ///     TEXTURE.468 (stored 168) and TEXTURE.474 (stored 74, record 1); the meshes row states climate 228 and the table.
    ///     Without CLIMATE.PAK the presentation default 231 applies (digit 3, base 19: 22, 368 and 374), so reading the
    ///     overlay is what moves them.
    /// </summary>
    [Fact]
    public void Meshes_DrawTheSetsTheDungeonsClimateAndTablePick()
    {
        var block = new DaggerfallTestBlockBuilder(2, 2);
        block.Reference(0, DaggerfallSceneTestSupport.VariantMeshName);
        block.AddModel(0, (0, 0, 0), (0, 0, 0), 0);
        var companions = DaggerfallSceneTestSupport.Companions();
        companions[DaggerfallSceneTestSupport.VariantMeshName] = DaggerfallSceneTestSupport.VariantMesh();
        foreach (var archive in new[] { 22, 120, 122, 168, 368, 374, 468, 474 })
        {
            companions[string.Create(CultureInfo.InvariantCulture, $"TEXTURE.{archive:D3}")] =
                DaggerfallSceneTestSupport.Sprites(0, (2, 2), (2, 2));
        }

        companions["N0000000.RDB"] = block.Build();
        var record = DaggerfallTestDungeonBuilder.Record("Test Hold", [new Slot(0, 0, 0, 0, true)], locationId: 50050,
            serialLow: 1);

        var defaulted = DaggerfallSceneTestSupport.ReadDungeon(record, companions).Document;
        Assert.Superset(new HashSet<string>(["TEXTURE.022#0", "TEXTURE.368#0", "TEXTURE.374#1"], StringComparer.Ordinal),
            DaggerfallSceneTestSupport.MaterialNames(defaulted));

        companions["CLIMATE.PAK"] = DaggerfallSceneTestSupport.ClimatePak(228);
        var document = DaggerfallSceneTestSupport.ReadDungeon(record, companions).Document;
        var names = DaggerfallSceneTestSupport.MaterialNames(document);
        Assert.Superset(new HashSet<string>(["TEXTURE.122#0", "TEXTURE.468#0", "TEXTURE.474#1"], StringComparer.Ordinal),
            names);
        Assert.DoesNotContain("TEXTURE.120#0", names);
        Assert.DoesNotContain("TEXTURE.022#0", names);
        using var meshes = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == DaggerfallSceneNativeState.MeshesKind).PayloadJson);
        var variants = meshes.RootElement.GetProperty("textureVariants");
        Assert.Equal(("Dungeon", 228, 4), (variants.GetProperty("environment").GetString(),
            variants.GetProperty("climate").GetInt32(), variants.GetProperty("digit").GetInt32()));
        Assert.Equal([123, 122, 119, 122, 120],
            variants.GetProperty("table").EnumerateArray().Select(static word => word.GetInt32()));
        Assert.Equal(SceneDiagnosticSeverity.Information, Assert.Single(document.Diagnostics, static diagnostic =>
            diagnostic.Code == BethesdaMultitool.Core.Modeling.Xngine.XnGineModelDiagnostics.TextureVariant).Severity);
    }

    /// <summary>
    ///     FALL.EXE's model class is C atoi over the first three characters of a slot's text (sub_369A0): 70300 and 70301
    ///     read 703, 70400 reads 704 and 70500 705; " 7030" reads 70 (the space is skipped and only "70" remains), "+7030"
    ///     70, "-70" -70, "07030" 70 (atoi of "070"), "70A00" 70, "7" 7, and a text with no leading digit 0.
    /// </summary>
    /// <param name="text">The slot's text.</param>
    /// <param name="expected">The class worked out by hand.</param>
    [Theory]
    [InlineData("70300", 703)]
    [InlineData("70301", 703)]
    [InlineData("70400", 704)]
    [InlineData("70500", 705)]
    [InlineData(" 7030", 70)]
    [InlineData("+7030", 70)]
    [InlineData("-70", -70)]
    [InlineData("07030", 70)]
    [InlineData("70A00", 70)]
    [InlineData("7", 7)]
    [InlineData("", 0)]
    [InlineData("AB?CD", 0)]
    public void SlotClass_IsCAtoiOverTheFirstThreeCharacters(string text, int expected)
    {
        Assert.Equal(expected, DaggerfallSceneBlock.SlotClass(text));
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

    /// <summary>
    ///     A 4 x 4 block: list 0 holds models naming the slot texts 70300, 70301, 70500 and 5090 (ordinals 0 to 3) and list 2,
    ///     which FALL.EXE never loads, a model naming 70300 (ordinal 4).
    /// </summary>
    private static byte[] GridDeletionBlock()
    {
        var builder = new DaggerfallTestBlockBuilder(4, 4);
        builder.Reference(0, "70300").Reference(1, "70301").Reference(2, "70500")
            .Reference(3, DaggerfallSceneTestSupport.MeshName);
        builder.AddModel(0, (0, 0, 0), (0, 0, 0), 0);
        builder.AddModel(0, (100, 0, 0), (0, 0, 0), 1);
        builder.AddModel(0, (200, 0, 0), (0, 0, 0), 2);
        builder.AddModel(0, (300, 0, 0), (0, 0, 0), 3);
        builder.AddModel(2, (400, 0, 0), (0, 0, 0), 0);
        return builder.Build();
    }

    /// <summary>The usual companions plus a solid mesh under each id the grid-deletion block names.</summary>
    private static Dictionary<string, byte[]> GridDeletionCompanions()
    {
        var companions = DaggerfallSceneTestSupport.Companions();
        foreach (var id in GridDeletionMeshIds)
        {
            companions[id] = DaggerfallSceneTestSupport.SolidMesh();
        }

        return companions;
    }

    /// <summary>
    ///     The names of the default scene's root nodes: the placement roots. A composed document also holds each placed
    ///     model's own scene, so names are taken from the default scene only.
    /// </summary>
    private static HashSet<string> DefaultRoots(ModelDocument document)
    {
        return document.Scenes[document.DefaultSceneIndex].RootNodeIndices
            .Select(index => document.Nodes[index].Name).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Every model row of the placements rows, in row order (slot -1 for a block read alone).</summary>
    private static List<ModelRow> ModelRows(ModelDocument document)
    {
        var rows = new List<ModelRow>();
        foreach (var state in document.NativeStates.Where(static row =>
                     row.Kind == DaggerfallSceneNativeState.PlacementsKind))
        {
            using var json = JsonDocument.Parse(state.PayloadJson);
            var slotValue = json.RootElement.GetProperty("slot");
            var slot = slotValue.ValueKind == JsonValueKind.Null ? -1 : slotValue.GetInt32();
            foreach (var model in json.RootElement.GetProperty("models").EnumerateArray())
            {
                rows.Add(new ModelRow(slot, model.GetProperty("ordinal").GetInt32(),
                    model.GetProperty("offset").GetInt32(), model.GetProperty("loaded").GetBoolean(),
                    model.GetProperty("deleted").GetBoolean(), model.GetProperty("identity").GetString(),
                    model.GetProperty("reason").GetString(), model.GetProperty("editorIdentity").GetString()));
            }
        }

        return rows;
    }

    /// <summary>
    ///     Every marker of the markers rows, in row order: (slot, ordinal, role, serial or 0, counter or null).
    /// </summary>
    private static List<(int Slot, int Ordinal, string? Role, uint Serial, string? Counter)> MarkerRows(
        ModelDocument document)
    {
        var rows = new List<(int Slot, int Ordinal, string? Role, uint Serial, string? Counter)>();
        foreach (var state in document.NativeStates.Where(static row =>
                     row.Kind == DaggerfallSceneNativeState.MarkersKind))
        {
            using var json = JsonDocument.Parse(state.PayloadJson);
            var slot = json.RootElement.GetProperty("slot").GetInt32();
            foreach (var marker in json.RootElement.GetProperty("markers").EnumerateArray())
            {
                var serial = marker.GetProperty("serial");
                rows.Add((slot, marker.GetProperty("ordinal").GetInt32(), marker.GetProperty("role").GetString(),
                    serial.ValueKind == JsonValueKind.Null ? 0u : serial.GetUInt32(),
                    marker.GetProperty("counter").GetString()));
            }
        }

        return rows;
    }

    /// <summary>The census identity of the grid-deletion block's node holding an object ordinal.</summary>
    private static string NodeIdentity(IEnumerable<ModelRow> models, int ordinal)
    {
        return "block:N0000000.RDB/node@" +
               models.First(row => row.Ordinal == ordinal).Offset.ToString(CultureInfo.InvariantCulture);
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

    /// <summary>One model row of a placements native row.</summary>
    /// <param name="Slot">The dungeon slot, or -1 for a block read alone.</param>
    /// <param name="Ordinal">The object's ordinal in its block.</param>
    /// <param name="Offset">The object node's offset in the record.</param>
    /// <param name="Loaded">Whether FALL.EXE loads the object's list.</param>
    /// <param name="Deleted">Whether FALL.EXE deletes the model off the grid origin.</param>
    /// <param name="Identity">The placement identity, or null when not placed.</param>
    /// <param name="Reason">Why the model is not placed, or null.</param>
    /// <param name="EditorIdentity">The editor-layer placement identity, or null (owner ruling 2026-10-14).</param>
    private sealed record ModelRow(
        int Slot,
        int Ordinal,
        int Offset,
        bool Loaded,
        bool Deleted,
        string? Identity,
        string? Reason,
        string? EditorIdentity);
}
