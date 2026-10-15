using System.Globalization;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     FALL.EXE's grid deletion on the retail ARENA2 (<see cref="DaggerfallSceneBlock.GridDeletionRuleId" />): a model whose
///     reference slot reads 703 or 704 is created and deleted again when its block's MAPS.BSA grid entry is not (0, 0).
///     The expected counts are an independent verifier's, not C# output (2026-10-08, its own BSA, RDB and MAPDITEM readers:
///     <c>TestOutput/fall-exe-dungeon-70300-verify-20261008/REPORT.md</c> and <c>receipts/census.json</c>), and the
///     version-4 scene oracle's census agrees (7,214 in 3,446).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallDungeonGridDeletionRetailTests
{
    private const string TowerKingsley = "Wrothgarian Mountains/Tower Kingsley";

    /// <summary>The 70300 records per block family letter (N 94, S 20, W 30), in letter order.</summary>
    private static readonly (char Letter, int Records)[] RecordsByLetter = [('N', 94), ('S', 20), ('W', 30)];

    /// <summary>
    ///     Tower Kingsley's deleted model rows as (slot, block, node offset, object ordinal): the verifier's slots and
    ///     offsets, and the version-4 oracle's ordinals.
    /// </summary>
    private static readonly (int Slot, string Block, int Offset, int Ordinal)[] TowerKingsleyDeleted =
    [
        (6, "W0000021.RDB", 20855, 137), (7, "W0000020.RDB", 21507, 176), (8, "N0000056.RDB", 19683, 60)
    ];

    /// <summary>
    ///     The census through the production rule (<see cref="DaggerfallScenePlacedBlock.IsDeleted" />) over every RDB block
    ///     of BLOCKS.BSA and every dungeon of MAPS.BSA: the slot text 70300 alone qualifies, 144 records (143 in loaded
    ///     lists) in 142 blocks, N 94, S 20 and W 30; FALL.EXE deletes 7,214 placements in 3,446 of the 4,232 dungeons. The
    ///     control counts every list, unloaded ones included: 7,287 in 3,456, the verifier's all-list figure, which a
    ///     reader that ignored the loaded lists would report.
    /// </summary>
    [Fact]
    public async Task RetailCensus_Deletes7214PlacementsIn3446Dungeons()
    {
        var arena2 = Require();
        var token = TestContext.Current.CancellationToken;
        var blocksPath = Path.Combine(arena2, "BLOCKS.BSA");
        var mapsPath = Path.Combine(arena2, "MAPS.BSA");
        Assert.SkipWhen(!File.Exists(blocksPath), RealAssetPaths.SkipMessage("BLOCKS.BSA"));
        Assert.SkipWhen(!File.Exists(mapsPath), RealAssetPaths.SkipMessage("MAPS.BSA"));
        var blocks = new Dictionary<string, DaggerfallSceneBlock>(StringComparer.OrdinalIgnoreCase);
        using (var archive = ArchiveReader.Open(blocksPath))
        {
            foreach (var entry in archive.ListFiles())
            {
                token.ThrowIfCancellationRequested();
                var bytes = archive.ExtractBounded(entry, DaggerfallRdbSceneFormat.MaximumSourceBytes);
                if (DaggerfallRdbBlock.IsRdb(bytes))
                {
                    blocks.Add(entry.Name, DaggerfallSceneBlock.Parse(bytes, entry.Name));
                }
            }
        }

        Assert.Equal(187, blocks.Count);
        var records = 0;
        var loadedRecords = 0;
        var holding = 0;
        var byLetter = new SortedDictionary<char, int>();
        foreach (var block in blocks.Values)
        {
            var deletable = block.Objects.Where(block.IsGridDeletable).ToList();
            if (deletable.Count == 0)
            {
                continue;
            }

            Assert.All(deletable, entry =>
                Assert.Equal("70300", block.Block.ModelReferences[entry.Object.Model!.ModelIndex].ModelId));
            records += deletable.Count;
            loadedRecords += deletable.Count(block.IsLoaded);
            holding++;
            var letter = char.ToUpperInvariant(block.Name[0]);
            byLetter[letter] = byLetter.GetValueOrDefault(letter) + deletable.Count;
        }

        Assert.Equal((144, 143, 142), (records, loadedRecords, holding));
        Assert.Equal(RecordsByLetter, byLetter.Select(static pair => (pair.Key, pair.Value)));

        await using var source = DaggerfallDungeonSource.TryOpen(mapsPath);
        Assert.NotNull(source);
        var dungeons = 0;
        var deleted = 0;
        var deletingDungeons = 0;
        var everyList = 0;
        var everyListDungeons = 0;
        await foreach (var entry in source.EnumerateAsync(cancellationToken: token))
        {
            dungeons++;
            var bytes = await ReadAsync(source, entry.Reference, token);
            Assert.True(DaggerfallDungeonRecord.TryParse(bytes, out var record, out var reason), reason);
            var dungeonDeleted = 0;
            var dungeonEveryList = 0;
            for (var slot = 0; slot < record.Blocks.Count; slot++)
            {
                var cell = record.Blocks[slot];
                var block = blocks[DaggerfallDungeonBlockName.Resolve(cell)!];
                var placed = new DaggerfallScenePlacedBlock(slot, block, cell.X, cell.Z);
                dungeonDeleted += block.Objects.Count(placed.IsDeleted);
                if (cell.X != 0 || cell.Z != 0)
                {
                    dungeonEveryList += block.Objects.Count(block.IsGridDeletable);
                }
            }

            deleted += dungeonDeleted;
            deletingDungeons += dungeonDeleted > 0 ? 1 : 0;
            everyList += dungeonEveryList;
            everyListDungeons += dungeonEveryList > 0 ? 1 : 0;
        }

        Assert.Equal(4232, dungeons);
        Assert.Equal((7214, 3446), (deleted, deletingDungeons));
        Assert.Equal((7287, 3456), (everyList, everyListDungeons));
    }

    /// <summary>
    ///     Tower Kingsley through the dungeon scene reader: 13 blocks, its origin block W0000021 at (0, 0) keeps and places
    ///     its 70300 (object 137 of slot 3), and the 70300s of W0000021 at (1, -2), W0000020 at (1, -1) and N0000056 at
    ///     (1, 0) (slots 6, 7 and 8) are native rows marked deleted, with the rule's reason and no object root; one diagnostic
    ///     names the three slots; 835 model placements remain (851 models, 13 in lists FALL.EXE never loads, 3 deleted). The
    ///     16 models the game does not keep are the members of the default-off editor layer, unloaded:k and deleted:k, each
    ///     named in its row's editorIdentity (owner ruling 2026-10-14; the version-4 oracle's rows give 13 and 3).
    /// </summary>
    [Fact]
    public async Task TowerKingsley_KeepsItsOrigin70300AndDeletesThreeOthers()
    {
        var arena2 = Require();
        var token = TestContext.Current.CancellationToken;
        var mapsPath = Path.Combine(arena2, "MAPS.BSA");
        Assert.SkipWhen(!File.Exists(mapsPath), RealAssetPaths.SkipMessage("MAPS.BSA"));
        await using var source = DaggerfallDungeonSource.TryOpen(mapsPath);
        Assert.NotNull(source);
        var record = await ReadAsync(source, new AssetReference(source.Id, TowerKingsley), token);
        await using var companions = ClassicModelCompanions.OpenDataRoots([arena2],
            Bs6SceneMemory.MeshCompanionAllowance);
        var document = DaggerfallSceneTestSupport.ReadDungeon(record, new Dictionary<string, byte[]>(),
            resolver: companions.ResolveAsync, cancellationToken: token).Document;

        var rows = ModelRows(document);
        Assert.Equal(13, rows.Select(static row => row.Slot).Distinct().Count());
        Assert.Equal(TowerKingsleyDeleted,
            rows.Where(static row => row.Deleted).Select(static row => (row.Slot, row.Block, row.Offset, row.Ordinal)));
        var roots = document.Scenes[document.DefaultSceneIndex].RootNodeIndices
            .Select(index => document.Nodes[index].Name).ToHashSet(StringComparer.Ordinal);
        foreach (var (slot, _, _, ordinal) in TowerKingsleyDeleted)
        {
            var identity = string.Create(CultureInfo.InvariantCulture, $"block:{slot}/object:{ordinal}");
            Assert.DoesNotContain(document.Nodes, node => node.Name == identity);
            var row = Assert.Single(rows, candidate => candidate.Slot == slot && candidate.Ordinal == ordinal);
            Assert.Null(row.Identity);
            Assert.Contains(DaggerfallSceneBlock.GridDeletionRuleId, row.Reason, StringComparison.Ordinal);
            Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"block:{slot}/deleted:{ordinal}"),
                row.EditorIdentity);
        }

        var kept = Assert.Single(rows, static row => row is { Slot: 3, Offset: 20855 });
        Assert.Equal(("W0000021.RDB", 137, false), (kept.Block, kept.Ordinal, kept.Deleted));
        Assert.Equal("block:3/object:137", kept.Identity);
        Assert.Contains("block:3/object:137", roots);
        Assert.Equal(835, roots.Count(static name => name.Contains("/object:", StringComparison.Ordinal)));

        // Owner ruling 2026-10-14: the 16 models FALL.EXE does not keep (13 never loaded, the three deleted) are the
        // members of the default-off editor layer, each named in its row; no kept model is among them.
        var editor = Assert.Single(document.LayerSets, static set => set.Id == DaggerfallSceneBlock.EditorLayerSet);
        Assert.False(editor.DefaultOn);
        var editorNames = editor.Members.Select(index => document.Nodes[index].Name).ToList();
        Assert.Equal(16, editorNames.Count);
        Assert.Equal(13, editorNames.Count(static name => name.Contains("/unloaded:", StringComparison.Ordinal)));
        Assert.Equal(TowerKingsleyDeleted.Select(static deleted => string.Create(CultureInfo.InvariantCulture,
                $"block:{deleted.Slot}/deleted:{deleted.Ordinal}")),
            editorNames.Where(static name => name.Contains("/deleted:", StringComparison.Ordinal)));
        Assert.Equal(editorNames, rows.Select(static row => row.EditorIdentity).OfType<string>());
        var message = Assert.Single(document.Diagnostics,
                static candidate => candidate.Code == DaggerfallSceneDiagnostics.GridDeletedModels).Message
            .Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
        Assert.StartsWith("3 model(s) in 3 block slot(s) off the dungeon's grid origin (W0000021.RDB (slot 6, grid " +
                          "(1, -2)), W0000020.RDB (slot 7, grid (1, -1)), N0000056.RDB (slot 8, grid (1, 0)))", message,
            StringComparison.Ordinal);
    }

    /// <summary>Resolves the retail ARENA2, or skips.</summary>
    private static string Require()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));
        return arena2;
    }

    /// <summary>The whole bytes of one dungeon entry.</summary>
    private static async Task<byte[]> ReadAsync(DaggerfallDungeonSource source, AssetReference reference,
        CancellationToken cancellationToken)
    {
        await using var stream = await source.OpenReadAsync(reference, cancellationToken);
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, cancellationToken);
        return copy.ToArray();
    }

    /// <summary>Every model row of the document's placements rows, with its slot and block.</summary>
    private static List<ModelRow> ModelRows(ModelDocument document)
    {
        var rows = new List<ModelRow>();
        foreach (var state in document.NativeStates.Where(static row =>
                     row.Kind == DaggerfallSceneNativeState.PlacementsKind))
        {
            using var json = JsonDocument.Parse(state.PayloadJson);
            var slot = json.RootElement.GetProperty("slot").GetInt32();
            var block = json.RootElement.GetProperty("block").GetString()!;
            foreach (var model in json.RootElement.GetProperty("models").EnumerateArray())
            {
                rows.Add(new ModelRow(slot, block, model.GetProperty("ordinal").GetInt32(),
                    model.GetProperty("offset").GetInt32(), model.GetProperty("deleted").GetBoolean(),
                    model.GetProperty("identity").GetString(), model.GetProperty("reason").GetString(),
                    model.GetProperty("editorIdentity").GetString()));
            }
        }

        return rows;
    }

    /// <summary>One model row of a placements native row.</summary>
    /// <param name="Slot">The dungeon slot.</param>
    /// <param name="Block">The slot's block name.</param>
    /// <param name="Ordinal">The object's ordinal in its block.</param>
    /// <param name="Offset">The object node's offset in the record.</param>
    /// <param name="Deleted">Whether FALL.EXE deletes the model off the grid origin.</param>
    /// <param name="Identity">The placement identity, or null when not placed.</param>
    /// <param name="Reason">Why the model is not placed, or null.</param>
    /// <param name="EditorIdentity">The editor-layer placement identity, or null (owner ruling 2026-10-14).</param>
    private sealed record ModelRow(
        int Slot,
        string Block,
        int Ordinal,
        int Offset,
        bool Deleted,
        string? Identity,
        string? Reason,
        string? EditorIdentity);
}
