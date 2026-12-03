using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The source census of a Daggerfall scene (cut-2 SCENE-3D plan, slice S3): every structure of each RDB record the
///     scene reads, walked by the record's own offsets, and for a dungeon every structure of its MAPS.BSA record, each
///     classified once.
/// </summary>
/// <remarks>
///     <para>
///         A block's elements: <c>header</c> (the 20-byte header whose list counts and root offset drive the walk) and
///         <c>references</c> (the 750 slots that resolve model ids) are Typed; <c>modelData</c> and <c>objectHeader</c> are
///         NativeOnly (kept in the block row); <c>roots</c> is Typed; per object its 25-byte <c>node@&lt;offset&gt;</c> and
///         its resource (<c>model@</c>, <c>flat@</c> or <c>light@&lt;offset&gt;</c>) are Typed when the object is placed, a
///         model FALL.EXE does not keep included once it is placed in the default-off editor layer set (owner ruling
///         2026-10-14), and NativeOnly otherwise (a flat or light in a list FALL.EXE never loads, a model whose mesh does not
///         resolve, and a TEXTURE.199 marker kept as a row, each with that reason), a light always
///         NativeOnly until SA-L1; every chained <c>action@&lt;offset&gt;</c> and every
///         node of the object header's linked list (<c>unknown@&lt;offset&gt;</c>) is NativeOnly. A resource two nodes share
///         is one element, Typed when any of its objects is placed. Bytes no structure points at are not elements.
///     </para>
///     <para>
///         A dungeon adds its record's <c>doors</c> (NativeOnly, undecoded), <c>header</c> and <c>dungeonHeader</c>
///         (NativeOnly, kept in the record row) and every <c>slot:&lt;k&gt;</c> of its table, all 32 of a retail record
///         and the block count of a 1995 demo's (<see cref="DaggerfallDungeonRecord.SlotCapacity" />; Typed when the
///         slot's block is placed, NativeOnly otherwise, an unused slot NativeOnly), and each distinct resolved block's
///         elements once, prefixed
///         <c>block:&lt;name&gt;/</c>. A block placed in several slots is walked once per slot and an element is Typed when
///         any slot places it, so a model FALL.EXE deletes in one slot (off the grid origin) and keeps in another (at the
///         origin) is Typed. Nothing is Dropped.
///     </para>
/// </remarks>
internal static class DaggerfallSceneCoverage
{
    /// <summary>The census evidence of a block read alone.</summary>
    public const string BlockCensusEvidence =
        "every structure of the RDB record walked by its own offsets: the 20-byte header, the 750 reference slots, the 750 " +
        "model data words, the 512-byte object header and its linked list, the root table, and per object its 25-byte " +
        "node, its model, flat or light resource and any chained action, identified <kind>@<offset>";

    /// <summary>The census evidence of a dungeon.</summary>
    public const string DungeonCensusEvidence =
        "every structure of the MAPS.BSA dungeon record (doors, location header, dungeon header, the 32 block slots) and, " +
        "once per distinct resolved block, every structure of its RDB record walked by its own offsets, prefixed " +
        "block:<name>/";

    /// <summary>The census evidence of a 1995 demo's dungeon (DF95-REGION-TABLES).</summary>
    public const string Demo1995DungeonCensusEvidence =
        "every structure of the 1995 demo MAPDITEM dungeon record (doors, location header, 10-byte dungeon header, " +
        "its block table of exactly its block count) and, once per distinct resolved block, every structure of its " +
        "RDB record walked by its own offsets, prefixed block:<name>/";

    private const string BlockRow = "kept in " + DaggerfallSceneNativeState.BlockKind;
    private const string LightsRow = "a light: kept in " + DaggerfallSceneNativeState.LightsKind + " until Shared's SceneLight (SA-L1)";
    private const string ActionsRow = "an action: kept in " + DaggerfallSceneNativeState.ActionsKind + " until Shared's SceneMarker (SA-L2)";

    /// <summary>The census of a block read alone.</summary>
    /// <param name="reference">The block occurrence.</param>
    /// <param name="resolved">The block with its resolutions.</param>
    /// <param name="cancellationToken">Cancels the census.</param>
    /// <returns>The coverage.</returns>
    public static ModelSourceCoverage BuildBlock(AssetReference reference, DaggerfallSceneResolvedBlock resolved,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(resolved);
        var census = new Census();
        AddBlock(census, string.Empty, resolved, cancellationToken);
        return census.Build(reference, BlockCensusEvidence, cancellationToken);
    }

    /// <summary>The census of a dungeon.</summary>
    /// <param name="reference">The dungeon occurrence.</param>
    /// <param name="record">The parsed record.</param>
    /// <param name="blocks">The block table as the scene resolved it.</param>
    /// <param name="resolved">Every placed block with its resolutions.</param>
    /// <param name="cancellationToken">Cancels the census.</param>
    /// <returns>The coverage.</returns>
    public static ModelSourceCoverage BuildDungeon(AssetReference reference, DaggerfallDungeonRecord record,
        DaggerfallSceneDungeonBlocks blocks, IReadOnlyList<DaggerfallSceneResolvedBlock> resolved,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(blocks);
        ArgumentNullException.ThrowIfNull(resolved);
        var census = new Census();
        const string recordRow = "kept in " + DaggerfallSceneNativeState.DungeonKind;
        if (record.DoorCount > 0)
        {
            census.Add("doors", "dungeon:doors", "the doors' undecoded building links: " + recordRow);
        }

        census.Add("header", "dungeon:header", "the location header (its name and location id are read): " + recordRow);
        census.Add("dungeonHeader", "dungeon:dungeon-header", "the dungeon header (its block count is read): " + recordRow);
        var placedSlots = new HashSet<int>(resolved.Select(static block => block.Placed.Slot ?? -1));
        for (var slot = 0; slot < record.SlotCapacity; slot++)
        {
            var identity = "slot:" + slot.ToString(CultureInfo.InvariantCulture);
            if (slot >= blocks.Slots.Count)
            {
                census.Add(identity, "dungeon:slot", "an unused slot: " + recordRow);
                continue;
            }

            var used = blocks.Slots[slot];
            string? reason = null;
            if (!placedSlots.Contains(slot))
            {
                reason = used.Name is null
                    ? "the slot's family index names no block letter: " + recordRow
                    : (used.Resolution?.Reason ?? "the block places nothing") + ": " + recordRow;
            }

            census.Add(identity, "dungeon:slot", reason);
        }

        foreach (var block in resolved)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Every slot's walk adds the block's elements once and a repeat only upgrades an element to Typed (Census.Add),
            // so whether a model is placed is decided over every slot (the grid deletion depends on the slot's cell).
            AddBlock(census, "block:" + block.Placed.Block.Name + "/", block, cancellationToken);
        }

        return census.Build(reference, record.Layout == DaggerfallDungeonRecordLayout.Demo1995
            ? Demo1995DungeonCensusEvidence
            : DungeonCensusEvidence, cancellationToken);
    }

    /// <summary>Adds one block's elements (see the type remarks).</summary>
    private static void AddBlock(Census census, string prefix, DaggerfallSceneResolvedBlock resolved,
        CancellationToken cancellationToken)
    {
        var block = resolved.Placed.Block;
        census.Add(prefix + "header", "rdb:header", null);
        census.Add(prefix + "references", "rdb:references", null);
        census.Add(prefix + "modelData", "rdb:model-data",
            "750 undecoded model data words: " + BlockRow + " (used slots) and raw bytes with full native detail");
        census.Add(prefix + "objectHeader", "rdb:object-header", "the undecoded object-section header: " + BlockRow);
        census.Add(prefix + "roots", "rdb:roots", null);
        foreach (var node in block.Block.UnknownObjects)
        {
            census.Add(prefix + "unknown@" + node.Position.ToString(CultureInfo.InvariantCulture), "rdb:unknown-node",
                "a node of the object header's linked list, not interpreted: " + BlockRow);
        }

        foreach (var entry in block.Objects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var value = entry.Object;
            var reason = resolved.IsPlaced(entry.Ordinal) || resolved.IsPlacedInEditorLayer(entry.Ordinal)
                ? null
                : Reason(resolved, entry);
            census.Add(prefix + "node@" + value.Position.ToString(CultureInfo.InvariantCulture), "rdb:node", reason);
            var kind = value.Type switch
            {
                DaggerfallRdbResourceType.Model => "model",
                DaggerfallRdbResourceType.Flat => "flat",
                _ => "light"
            };
            census.Add(prefix + kind + "@" + value.ResourceOffset.ToString(CultureInfo.InvariantCulture), "rdb:" + kind,
                reason);
            if (value.Model?.Action is { } action)
            {
                census.Add(prefix + "action@" + action.Position.ToString(CultureInfo.InvariantCulture), "rdb:action",
                    ActionsRow);
            }
        }
    }

    /// <summary>Why an object is not placed.</summary>
    private static string Reason(DaggerfallSceneResolvedBlock resolved, DaggerfallSceneObject entry)
    {
        var value = entry.Object;
        if (value.Light is not null)
        {
            return LightsRow;
        }

        // Never loaded, or deleted off the grid origin (only a model is deleted); a model the editor layer set could not
        // place also says why (DaggerfallSceneResolvedBlock.EditorFailure).
        if (resolved.NotKeptReason(entry) is { } notKept)
        {
            return notKept + "; kept in " + (value.Model is not null
                ? DaggerfallSceneNativeState.PlacementsKind
                : DaggerfallSceneNativeState.FlatsKind);
        }

        if (value.Model is not null)
        {
            return (resolved.Meshes[entry.Ordinal]?.Reason ?? resolved.SlotReasons[entry.Ordinal] ??
                    "a model that is not placed") + "; kept in " + DaggerfallSceneNativeState.PlacementsKind;
        }

        if (value.Flat is { } flat && DaggerfallRdbMarkers.IsMarker(flat))
        {
            return DaggerfallRdbMarkers.IsCreated(resolved.Placed, flat) is false
                ? DaggerfallRdbMarkers.NotCreatedNote + "; kept in " + DaggerfallSceneNativeState.FlatsKind
                : "a TEXTURE.199 marker FALL.EXE draws only with the marker option (" + DaggerfallRdbMarkers.RuleId +
                  "): kept in " + DaggerfallSceneNativeState.MarkersKind + " and " + DaggerfallSceneNativeState.FlatsKind;
        }

        return (resolved.Flats[entry.Ordinal]?.Reason ?? "a flat that is not placed") + "; kept in " +
               DaggerfallSceneNativeState.FlatsKind;
    }

    /// <summary>The census under construction: unique identities in first-seen order, Typed winning over NativeOnly.</summary>
    private sealed class Census
    {
        private readonly Dictionary<string, int> _index = new(StringComparer.Ordinal);
        private readonly List<(string Identity, string Kind, string? Reason)> _rows = [];

        /// <summary>
        ///     Adds an element, or upgrades a repeated one: a null <paramref name="nativeReason" /> is Typed, which wins over
        ///     an earlier NativeOnly row of the same identity (a resource two objects share).
        /// </summary>
        /// <param name="identity">The element identity.</param>
        /// <param name="kind">The element kind.</param>
        /// <param name="nativeReason">The NativeOnly reason, or null for Typed.</param>
        public void Add(string identity, string kind, string? nativeReason)
        {
            if (_index.TryGetValue(identity, out var at))
            {
                if (nativeReason is null)
                {
                    _rows[at] = (identity, kind, null);
                }

                return;
            }

            _index.Add(identity, _rows.Count);
            _rows.Add((identity, kind, nativeReason));
        }

        /// <summary>Builds the coverage.</summary>
        public ModelSourceCoverage Build(AssetReference reference, string evidence, CancellationToken cancellationToken)
        {
            var elements = _rows.Select(static row => new ModelSourceElement(row.Identity, row.Kind)).ToList();
            var classifications = _rows.Select(static row => row.Reason is null
                ? new ModelSourceClassification(row.Identity, ModelSourceCoverageKind.Typed)
                : new ModelSourceClassification(row.Identity, ModelSourceCoverageKind.NativeOnly, row.Reason)).ToList();
            return new ModelSourceCoverage(reference, evidence, elements, classifications, cancellationToken);
        }
    }
}
