using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The Daggerfall scenes' own native rows (cut-2 SCENE-3D plan, slice S3), each targeting the document, beside the
///     placed meshes' and sprites' rows the scene keeps once per distinct document: per distinct block its facts and
///     tables, per placed block (a dungeon slot, or the block read alone) its models, flats, lights (the native form until
///     Shared's SceneLight, SA-L1) and actions (until SceneMarker, SA-L2), the mesh resolutions, and for a dungeon its
///     record. Rows are split per block so no payload approaches the 1 MiB native-row bound (the largest retail block
///     has 391 objects).
/// </summary>
internal static class DaggerfallSceneNativeState
{
    /// <summary>
    ///     A block row: its facts, used reference slots, object header, unknown list, the lists FALL.EXE loads, the
    ///     ordinals of the loaded models it deletes when the block sits off a dungeon's grid origin (<c>gridDeletable</c>)
    ///     and (full detail) its bytes.
    /// </summary>
    public const string BlockKind = "bmt.daggerfall.rdb.block";

    /// <summary>
    ///     A placed block's model objects with their fields, outcome and identity (<c>loaded</c> false for a list FALL.EXE
    ///     never loads, <c>deleted</c> true for a model it deletes off the dungeon's grid origin).
    /// </summary>
    public const string PlacementsKind = "bmt.daggerfall.rdb.placements";

    /// <summary>A placed block's flat objects with their fields, outcome and identity.</summary>
    public const string FlatsKind = "bmt.daggerfall.rdb.flats";

    /// <summary>A placed block's light objects.</summary>
    public const string LightsKind = "bmt.daggerfall.rdb.lights";

    /// <summary>A placed block's model actions.</summary>
    public const string ActionsKind = "bmt.daggerfall.rdb.actions";

    /// <summary>Every distinct ARCH3D id the scene asked for, how it resolved, and where its rows went.</summary>
    public const string MeshesKind = "bmt.daggerfall.rdb.meshes";

    /// <summary>The dungeon record: doors, headers, block table and slot outcomes.</summary>
    public const string DungeonKind = "bmt.daggerfall.dungeon.record";

    /// <summary>The payload version of every row.</summary>
    public const int PayloadVersion = 1;

    /// <summary>The block row.</summary>
    /// <param name="block">The parsed block.</param>
    /// <param name="reference">The block's occurrence (the item, or the companion that served it).</param>
    /// <param name="slots">The dungeon slots that place it (empty for a block read alone).</param>
    /// <param name="detail">Whether raw bytes are retained.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Block(DaggerfallSceneBlock block, AssetReference reference, IReadOnlyList<int> slots,
        ModelNativeDetail detail)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(slots);
        var parsed = block.Block;
        var used = new SortedSet<int>();
        foreach (var entry in block.Objects)
        {
            if (entry.Object.Model is { } model)
            {
                used.Add(model.ModelIndex);
            }
        }

        var references = new JsonArray();
        foreach (var slot in used)
        {
            if (slot < parsed.ModelReferences.Count)
            {
                var slotReference = parsed.ModelReferences[slot];
                references.Add((JsonNode)new JsonArray(slot, slotReference.ModelId, slotReference.Description,
                    slotReference.ModelIdNumber is { } id ? JsonValue.Create(id) : null, parsed.ModelData[slot]));
            }
        }

        var unknown = new JsonArray();
        foreach (var node in parsed.UnknownObjects)
        {
            unknown.Add((JsonNode)new JsonArray(node.Position, node.Next, node.Index, node.UnknownOffset));
        }

        var header = parsed.ObjectHeader;
        var payload = new JsonObject
        {
            ["name"] = block.Name,
            ["length"] = block.Bytes.Length,
            ["sha256"] = block.Sha256,
            ["family"] = parsed.Type.ToString(),
            ["unknown1"] = parsed.Unknown1,
            ["lists"] = new JsonArray(parsed.Width, parsed.Height),
            ["unknown2"] = parsed.Unknown2,
            ["objects"] = block.Objects.Count,
            ["objectHeader"] = new JsonObject
            {
                ["unknownOffset"] = header.UnknownOffset,
                ["unknown1"] = header.Unknown1,
                ["unknown2"] = header.Unknown2,
                ["unknown3"] = header.Unknown3,
                ["length"] = header.Length,
                ["dagr"] = header.Dagr
            },
            ["referenceColumns"] = new JsonArray("slot", "modelId", "description", "id", "modelData"),
            ["usedReferences"] = references,
            ["unknownListColumns"] = new JsonArray("position", "next", "index", "unknownOffset"),
            ["unknownList"] = unknown,
            ["slots"] = new JsonArray(slots.Select(static slot => (JsonNode?)slot).ToArray()),
            ["placementRule"] = DaggerfallSceneUnits.PlacementRuleId,
            ["placementEvidence"] = DaggerfallSceneUnits.PlacementEvidence,
            ["frameRule"] = DaggerfallSceneUnits.FrameRuleId,
            ["loadedListsRule"] = DaggerfallSceneBlock.LoadedListsRuleId,
            ["loadedLists"] = new JsonArray(block.LoadedLists.Select(static list => (JsonNode?)list).ToArray()),
            ["gridDeletionRule"] = DaggerfallSceneBlock.GridDeletionRuleId,
            ["gridDeletable"] = new JsonArray(block.Objects
                .Where(entry => block.IsLoaded(entry) && block.IsGridDeletable(entry))
                .Select(static entry => (JsonNode?)entry.Ordinal).ToArray()),
            ["fixRdbData"] = "the reference's seven authored-error patches are not applied; the stored values are kept"
        };
        var location = new SceneSourceLocation(reference.ToString(), "block", 0, block.Bytes.Length, reference);
        if (detail != ModelNativeDetail.Full)
        {
            return new SceneNativeState(Document, BlockKind, PayloadVersion, payload.ToJsonString(), location);
        }

        return new SceneNativeState(Document, BlockKind, PayloadVersion, payload.ToJsonString(), location,
            new ReadOnlyMemory<byte>(block.Bytes));
    }

    /// <summary>The model objects of one placed block.</summary>
    /// <param name="resolved">The placed block with its resolutions.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Placements(DaggerfallSceneResolvedBlock resolved)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        var placed = resolved.Placed;
        var rows = new JsonArray();
        foreach (var entry in placed.Block.Objects)
        {
            if (entry.Object.Model is not { } model)
            {
                continue;
            }

            var value = entry.Object;
            var mesh = resolved.Meshes[entry.Ordinal];
            var reference = model.ModelIndex < placed.Block.Block.ModelReferences.Count
                ? placed.Block.Block.ModelReferences[model.ModelIndex]
                : (DaggerfallRdbModelReference?)null;
            var numbered = mesh?.Id ?? placed.Block.ModelId(model, out _);
            rows.Add((JsonNode)new JsonObject
            {
                ["ordinal"] = entry.Ordinal,
                ["list"] = entry.List,
                ["loaded"] = placed.Block.IsLoaded(entry),
                ["deleted"] = placed.IsDeleted(entry),
                ["index"] = value.Index,
                ["offset"] = value.Position,
                ["resourceOffset"] = value.ResourceOffset,
                ["position"] = Vector(value.XPos, value.YPos, value.ZPos),
                ["rotation"] = Vector(model.XRotation, model.YRotation, model.ZRotation),
                ["slot"] = model.ModelIndex,
                ["modelId"] = reference?.ModelId,
                ["description"] = reference?.Description,
                ["id"] = numbered is { } id ? JsonValue.Create(id) : null,
                ["triggerFlagStartingLock"] = model.TriggerFlagStartingLock,
                ["soundIndex"] = model.SoundIndex,
                ["actionOffset"] = model.ActionOffset,
                ["identity"] = mesh is { IsResolved: true } ? DaggerfallSceneComposition.ObjectIdentity(placed, entry.Ordinal) : null,
                ["reason"] = mesh is { IsResolved: true }
                    ? null
                    : placed.NotKeptReason(entry) ?? mesh?.Reason ?? resolved.SlotReasons[entry.Ordinal]
            });
        }

        return Row(PlacementsKind, Scoped(placed, "models", rows));
    }

    /// <summary>The flat objects of one placed block.</summary>
    /// <param name="resolved">The placed block with its resolutions.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Flats(DaggerfallSceneResolvedBlock resolved)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        var placed = resolved.Placed;
        var rows = new JsonArray();
        foreach (var entry in placed.Block.Objects)
        {
            if (entry.Object.Flat is not { } flat)
            {
                continue;
            }

            var value = entry.Object;
            var sprite = resolved.Flats[entry.Ordinal];
            rows.Add((JsonNode)new JsonObject
            {
                ["ordinal"] = entry.Ordinal,
                ["list"] = entry.List,
                ["loaded"] = placed.Block.IsLoaded(entry),
                ["index"] = value.Index,
                ["offset"] = value.Position,
                ["resourceOffset"] = value.ResourceOffset,
                ["position"] = Vector(value.XPos, value.YPos, value.ZPos),
                ["textureBits"] = flat.TextureBits,
                ["archive"] = flat.TextureArchive,
                ["record"] = flat.TextureRecord,
                ["flags"] = flat.Flags,
                ["magnitude"] = flat.Magnitude,
                ["soundIndex"] = flat.SoundIndex,
                ["factionOrMobileId"] = flat.FactionOrMobileId,
                ["nextObjectOffset"] = flat.NextObjectOffset,
                ["nextObjectOrdinal"] = OrdinalAt(placed.Block, flat.NextObjectOffset),
                ["action"] = flat.Action,
                ["editor"] = flat.TextureArchive == DaggerfallSceneFlats.EditorArchive,
                ["identity"] = sprite is { IsResolved: true } ? DaggerfallSceneComposition.FlatIdentity(placed, entry.Ordinal) : null,
                ["reason"] = sprite is { IsResolved: true } ? null : placed.Block.UnloadedReason(entry) ?? sprite?.Reason
            });
        }

        var payload = Scoped(placed, "flats", rows);
        payload["sizeRule"] = DaggerfallSceneFlats.SizeRule;
        payload["anchorRule"] = DaggerfallSceneFlats.AnchorRule;
        return Row(FlatsKind, payload);
    }

    /// <summary>The light objects of one placed block: the native form until Shared's SceneLight (SA-L1).</summary>
    /// <param name="resolved">The placed block with its resolutions.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Lights(DaggerfallSceneResolvedBlock resolved)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        var placed = resolved.Placed;
        var rows = new JsonArray();
        foreach (var entry in placed.Block.Objects)
        {
            if (entry.Object.Light is not { } light)
            {
                continue;
            }

            var value = entry.Object;
            var document = DaggerfallSceneUnits.Translation(value.XPos, value.YPos, value.ZPos, placed.GridX, placed.GridZ);
            rows.Add((JsonNode)new JsonObject
            {
                ["ordinal"] = entry.Ordinal,
                ["list"] = entry.List,
                ["loaded"] = placed.Block.IsLoaded(entry),
                ["index"] = value.Index,
                ["offset"] = value.Position,
                ["resourceOffset"] = value.ResourceOffset,
                ["position"] = Vector(value.XPos, value.YPos, value.ZPos),
                ["documentPosition"] = new JsonArray(document.X, document.Y, document.Z),
                ["unknown1"] = light.Unknown1,
                ["unknown2"] = light.Unknown2,
                ["radius"] = light.Radius
            });
        }

        var payload = Scoped(placed, "lights", rows);
        payload["note"] =
            "lights stay native until Shared's SceneLight (SA-L1); position is in block units, Y down, like an object's; " +
            "documentPosition is the same point in the scene document (native units, the placement rule's translation); " +
            "loaded is false for a light in an object list FALL.EXE never loads";
        return Row(LightsKind, payload);
    }

    /// <summary>The model actions of one placed block: the native form until Shared's SceneMarker (SA-L2).</summary>
    /// <param name="resolved">The placed block with its resolutions.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Actions(DaggerfallSceneResolvedBlock resolved)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        var placed = resolved.Placed;
        var rows = new JsonArray();
        foreach (var entry in placed.Block.Objects)
        {
            if (entry.Object.Model?.Action is not { } action)
            {
                continue;
            }

            var mesh = resolved.Meshes[entry.Ordinal];
            rows.Add((JsonNode)new JsonObject
            {
                ["owner"] = entry.Ordinal,
                ["ownerIdentity"] = mesh is { IsResolved: true } ? DaggerfallSceneComposition.ObjectIdentity(placed, entry.Ordinal) : null,
                ["offset"] = action.Position,
                ["axis"] = action.Axis,
                ["duration"] = action.Duration,
                ["magnitude"] = action.Magnitude,
                ["flags"] = action.Flags,
                ["nextObjectOffset"] = action.NextObjectOffset,
                ["nextObjectOrdinal"] = OrdinalAt(placed.Block, action.NextObjectOffset),
                ["previousObjectOffset"] = action.PreviousObjectOffset
            });
        }

        var payload = Scoped(placed, "actions", rows);
        payload["note"] =
            "actions stay native until Shared's SceneMarker (SA-L2); a model's action never moves it in the exported rest pose";
        return Row(ActionsKind, payload);
    }

    /// <summary>The meshes row, from the rows the reader built per distinct id.</summary>
    /// <param name="meshes">One object per distinct id.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Meshes(JsonArray meshes)
    {
        ArgumentNullException.ThrowIfNull(meshes);
        return Row(MeshesKind, new JsonObject { ["meshes"] = meshes });
    }

    /// <summary>The dungeon record row.</summary>
    /// <param name="record">The parsed record.</param>
    /// <param name="item">The dungeon occurrence.</param>
    /// <param name="blocks">The block table as the scene resolved it.</param>
    /// <param name="detail">Whether raw bytes are retained.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Dungeon(DaggerfallDungeonRecord record, ModelSourceItem item,
        DaggerfallSceneDungeonBlocks blocks, ModelNativeDetail detail)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(blocks);
        var slots = new JsonArray();
        foreach (var slot in blocks.Slots)
        {
            slots.Add((JsonNode)new JsonObject
            {
                ["slot"] = slot.Slot,
                ["x"] = slot.Cell.X,
                ["z"] = slot.Cell.Z,
                ["number"] = slot.Cell.BlockNumber,
                ["family"] = slot.Cell.BlockIndex,
                ["start"] = slot.Cell.IsStartingBlock,
                ["block"] = slot.Name,
                ["companion"] = slot.Resolution?.Item?.Reference.Path,
                ["resolved"] = slot.Resolution is { IsResolved: true },
                ["reason"] = slot.Name is null
                    ? "the family index names no letter of " + DaggerfallDungeonBlockName.Letters
                    : slot.Resolution is { IsResolved: true } ? null : slot.Resolution?.Reason
            });
        }

        var payload = new JsonObject
        {
            ["name"] = record.Name,
            ["path"] = item.Reference.Path,
            ["provenance"] = item.Entry.Provenance,
            ["length"] = record.Bytes.Length,
            ["sha256"] = record.Sha256,
            ["locationId"] = record.LocationId,
            ["doors"] = record.DoorCount,
            ["doorBytes"] = Convert.ToHexStringLower(record.Bytes.AsSpan(4, record.DoorCount * DaggerfallDungeonRecord.DoorBytes)),
            ["header"] = Convert.ToHexStringLower(record.Bytes.AsSpan(record.HeaderOffset, DaggerfallDungeonRecord.HeaderBytes)),
            ["dungeonHeader"] = Convert.ToHexStringLower(record.Bytes.AsSpan(record.DungeonHeaderOffset,
                DaggerfallDungeonRecord.DungeonHeaderBytes)),
            ["blockCount"] = record.BlockCount,
            ["slots"] = slots,
            ["nonZeroUnusedSlots"] = record.NonZeroUnusedSlots,
            ["gridRule"] =
                "a block at grid (X, Z) is offset by +2048 X and +2048 Z natively, (2048 X, 0, -2048 Z) in the scene frame " +
                "(Z negated, X not)"
        };
        var location = new SceneSourceLocation(item.Reference.ToString(), "dungeon", 0, record.Bytes.Length,
            item.Reference);
        if (detail != ModelNativeDetail.Full)
        {
            return new SceneNativeState(Document, DungeonKind, PayloadVersion, payload.ToJsonString(), location);
        }

        return new SceneNativeState(Document, DungeonKind, PayloadVersion, payload.ToJsonString(), location,
            new ReadOnlyMemory<byte>(record.Bytes));
    }

    /// <summary>A placed document's native row re-targeted into the scene through a placement's map.</summary>
    /// <param name="state">The document's row.</param>
    /// <param name="target">The row's target in the scene.</param>
    /// <returns>The re-targeted row (raw bytes copied when retained).</returns>
    public static SceneNativeState Retarget(SceneNativeState state, SceneElementRef target)
    {
        return Bs6SceneNativeState.Retarget(state, target);
    }

    private static SceneElementRef Document => new(SceneElementKind.Document);

    private static JsonObject Scoped(DaggerfallScenePlacedBlock placed, string name, JsonArray rows)
    {
        return new JsonObject
        {
            ["slot"] = placed.Slot is { } slot ? JsonValue.Create(slot) : null,
            ["block"] = placed.Block.Name,
            ["grid"] = new JsonArray(placed.GridX, placed.GridZ),
            [name] = rows
        };
    }

    private static int? OrdinalAt(DaggerfallSceneBlock block, int offset)
    {
        if (offset < 0)
        {
            return null;
        }

        foreach (var entry in block.Objects)
        {
            if (entry.Object.Position == offset)
            {
                return entry.Ordinal;
            }
        }

        return null;
    }

    private static SceneNativeState Row(string kind, JsonObject payload)
    {
        return new SceneNativeState(Document, kind, PayloadVersion, payload.ToJsonString());
    }

    private static JsonArray Vector(int x, int y, int z)
    {
        return new JsonArray(x, y, z);
    }
}
