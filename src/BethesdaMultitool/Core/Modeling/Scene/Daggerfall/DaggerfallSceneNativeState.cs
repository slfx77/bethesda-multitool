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
///     tables, per placed block (a dungeon slot, or the block read alone) its models, flats, TEXTURE.199 markers (B5, the
///     scene's marker channel, as the RMB scene's), person objects (B5; a block holding none has no persons row), lights
///     (the native form until Shared's SceneLight, SA-L1) and actions (until SceneMarker, SA-L2), the mesh resolutions, and
///     for a dungeon its record. Rows are split per block so no payload approaches the 1 MiB native-row bound (the largest
///     retail block has 391 objects).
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
    ///     never loads, <c>deleted</c> true for a model it deletes off the dungeon's grid origin; such a model's
    ///     <c>identity</c> is null and its <c>editorIdentity</c> names its placement in the default-off <c>scene.editor</c>
    ///     layer set, or is null when it has none, its <c>reason</c> then saying why; null for every other model).
    /// </summary>
    public const string PlacementsKind = "bmt.daggerfall.rdb.placements";

    /// <summary>A placed block's flat objects with their fields, outcome and identity (and a TEXTURE.199 flat's role).</summary>
    public const string FlatsKind = "bmt.daggerfall.rdb.flats";

    /// <summary>
    ///     A placed block's TEXTURE.199 markers (<see cref="DaggerfallRdbMarkers" />, B5): each with its role, its fields,
    ///     its engine and document positions and, in a dungeon, its serial. FALL.EXE draws them only with the marker
    ///     option, so they are never billboards; a record-10 flat outside the dungeon's start slot is no marker and is not
    ///     listed.
    /// </summary>
    public const string MarkersKind = "bmt.daggerfall.rdb.markers";

    /// <summary>
    ///     A placed block's person objects (B5, <see cref="DaggerfallPersonFlats" />): each loaded flat outside TEXTURE.199
    ///     whose byte +0xA is 0x1D, the kind-8 person FALL.EXE makes of it, with its faction, whether the scene draws it and
    ///     what FLATS.CFG's gate would do; only for a block that holds one.
    /// </summary>
    public const string PersonsKind = "bmt.daggerfall.rdb.persons";

    /// <summary>A placed block's light objects.</summary>
    public const string LightsKind = "bmt.daggerfall.rdb.lights";

    /// <summary>A placed block's model actions.</summary>
    public const string ActionsKind = "bmt.daggerfall.rdb.actions";

    /// <summary>Every distinct ARCH3D id the scene asked for, how it resolved, and where its rows went.</summary>
    public const string MeshesKind = "bmt.daggerfall.rdb.meshes";

    /// <summary>The dungeon record: doors, headers, block table and slot outcomes.</summary>
    public const string DungeonKind = "bmt.daggerfall.dungeon.record";

    /// <summary>
    ///     The grid rule a 1995 demo's dungeon row states (<see cref="DaggerfallDungeonRecord.TryFromDemo1995" />, read
    ///     by DF95-REGION-TABLES): the stored cell, its native offset and the retail cell it is placed as.
    /// </summary>
    public const string Demo1995GridRule =
        "a 1995 block at stored (X, Z) is offset by +2048 X and -2048 Z natively, FALL.EXE 1995 0x64F8F; placed as " +
        "cell (X, -Z), (2048 X, 0, 2048 Z) in the scene frame";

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
                ["editorIdentity"] = resolved.IsPlacedInEditorLayer(entry.Ordinal)
                    ? DaggerfallSceneComposition.EditorIdentity(placed, entry)
                    : null,
                ["reason"] = mesh is { IsResolved: true }
                    ? null
                    : resolved.NotKeptReason(entry) ?? mesh?.Reason ?? resolved.SlotReasons[entry.Ordinal]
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
            var marker = DaggerfallRdbMarkers.IsMarker(flat);
            string? reason = null;
            if (sprite is not { IsResolved: true })
            {
                reason = placed.Block.UnloadedReason(entry) ?? (marker ? MarkerReason(placed, flat) : sprite?.Reason);
            }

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
                ["editor"] = marker,
                ["markerRole"] = marker ? DaggerfallRdbMarkers.Name(DaggerfallRdbMarkers.RoleOf(flat.TextureRecord)) : null,
                ["person"] = DaggerfallPersonFlats.IsRdbPerson(flat),
                ["identity"] = sprite is { IsResolved: true } ? DaggerfallSceneComposition.FlatIdentity(placed, entry.Ordinal) : null,
                ["reason"] = reason
            });
        }

        var payload = Scoped(placed, "flats", rows);
        payload["sizeRule"] = DaggerfallSceneFlats.SizeRule;
        payload["anchorRule"] = DaggerfallSceneFlats.AnchorRule;
        payload["markerRule"] = DaggerfallRdbMarkers.RuleId;
        return Row(FlatsKind, payload);
    }

    /// <summary>
    ///     The TEXTURE.199 markers of one placed block (see <see cref="MarkersKind" />): the markers FALL.EXE creates in the
    ///     block's objects lists it loads, in object order, each with its identity (no node bears it), role, kind, fields,
    ///     role payload, engine and document positions and, in a dungeon whose serials are known, its serial and counter.
    /// </summary>
    /// <param name="resolved">The placed block with its resolutions.</param>
    /// <param name="serials">The dungeon's serials, or null for a block read alone.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Markers(DaggerfallSceneResolvedBlock resolved, DaggerfallDungeonSerials? serials)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        var placed = resolved.Placed;
        var rows = new JsonArray();
        foreach (var entry in placed.Block.Objects)
        {
            if (entry.Object.Flat is not { } flat || !DaggerfallRdbMarkers.IsMarker(flat) ||
                !placed.Block.IsLoaded(entry))
            {
                continue;
            }

            var created = DaggerfallRdbMarkers.IsCreated(placed, flat);
            if (created is false)
            {
                continue;
            }

            var value = entry.Object;
            var role = DaggerfallRdbMarkers.RoleOf(flat.TextureRecord);
            var document = DaggerfallSceneUnits.Translation(value.XPos, value.YPos, value.ZPos, placed.GridX, placed.GridZ);
            var row = new JsonObject
            {
                ["ordinal"] = entry.Ordinal,
                ["list"] = entry.List,
                ["identity"] = DaggerfallSceneComposition.FlatIdentity(placed, entry.Ordinal),
                ["archive"] = flat.TextureArchive,
                ["record"] = flat.TextureRecord,
                ["role"] = DaggerfallRdbMarkers.Name(role),
                ["kind"] = DaggerfallRdbMarkers.ObjectKind,
                ["object"] = created is null ? null : JsonValue.Create(true),
                ["objectNote"] = created is null ? DaggerfallRdbMarkers.AloneStartNote : null,
                ["word2"] = flat.Flags,
                ["byte4"] = flat.Magnitude,
                ["byte5"] = flat.SoundIndex,
                ["byte10"] = flat.Action,
                ["position"] = Vector(value.XPos, value.YPos, value.ZPos),
                ["documentPosition"] = new JsonArray(Unsigned(document.X), Unsigned(document.Y), Unsigned(document.Z)),
                ["runTime"] = DaggerfallRdbMarkers.RunTime(role)
            };
            AddRolePayload(row, role, flat);
            if (serials is not null && serials.TryGet(placed.Slot ?? -1, entry.Ordinal, out var serial, out var counter))
            {
                row["serial"] = serial;
                row["counter"] = new string(counter, 1);
            }
            else
            {
                row["serial"] = null;
                row["counter"] = null;
            }

            rows.Add((JsonNode)row);
        }

        var payload = Scoped(placed, "markers", rows);
        payload["rule"] = DaggerfallRdbMarkers.RuleId;
        payload["evidence"] = DaggerfallRdbMarkers.Evidence;
        payload["roleEvidence"] = DaggerfallRdbMarkers.RoleEvidence;
        payload["serialRule"] = DaggerfallDungeonSerials.RuleId;
        payload["serialEvidence"] = DaggerfallDungeonSerials.Evidence;
        payload["serials"] = serials is null
            ? "none: a block read alone has no root serial or counters"
            : serials.Reason ?? "known";
        payload["positionNote"] =
            "position is the record's stored point (block units, Y down); FALL.EXE lifts a created marker like every RDB " +
            "flat by its TEXTURE.199 record's L (RE-26), which is not applied here because TEXTURE.199 is not read; " +
            "documentPosition is the stored point in the scene document (native units), where the RDB flat placement rule " +
            "puts a flat's node";
        return Row(MarkersKind, payload);
    }

    /// <summary>
    ///     The person objects of one placed block (see <see cref="PersonsKind" />): the loaded person flats in object order,
    ///     each drawn as its flat's billboard (lifted like every RDB flat) under the flat's identity.
    /// </summary>
    /// <param name="resolved">The placed block with its resolutions.</param>
    /// <param name="flatsConfig">The scene's FLATS.CFG.</param>
    /// <returns>The row, or null when the block holds no loaded person.</returns>
    public static SceneNativeState? Persons(DaggerfallSceneResolvedBlock resolved, DaggerfallFlatsConfigLookup flatsConfig)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        ArgumentNullException.ThrowIfNull(flatsConfig);
        var placed = resolved.Placed;
        var rows = new JsonArray();
        foreach (var entry in placed.Block.Objects)
        {
            if (entry.Object.Flat is not { } flat || !DaggerfallPersonFlats.IsRdbPerson(flat) ||
                !placed.Block.IsLoaded(entry))
            {
                continue;
            }

            var value = entry.Object;
            var sprite = resolved.Flats[entry.Ordinal];
            var drawn = sprite is { IsResolved: true };
            rows.Add((JsonNode)new JsonObject
            {
                ["ordinal"] = entry.Ordinal,
                ["list"] = entry.List,
                ["identity"] = drawn ? DaggerfallSceneComposition.FlatIdentity(placed, entry.Ordinal) : null,
                ["kind"] = DaggerfallPersonFlats.ObjectKind,
                ["faction"] = flat.FactionOrMobileId,
                ["word2"] = flat.Flags,
                ["payloadFlags"] = ((flat.Flags & 0x10) != 0 ? 0x20 : 0) | ((flat.Flags & 0x20) != 0 ? 0x10 : 0),
                ["archive"] = flat.TextureArchive,
                ["record"] = flat.TextureRecord,
                ["drawn"] = drawn,
                ["reason"] = drawn ? null : sprite?.Reason ?? "a person whose sprite was not resolved",
                ["position"] = Vector(value.XPos, value.YPos, value.ZPos),
                ["flatsCfg"] = DaggerfallPersonFlats.Facts(flatsConfig, flat.TextureArchive, flat.TextureRecord)
            });
        }

        if (rows.Count == 0)
        {
            return null;
        }

        var payload = Scoped(placed, "persons", rows);
        payload["rule"] = DaggerfallPersonFlats.RuleId;
        payload["evidence"] = DaggerfallPersonFlats.RdbEvidence;
        payload["drawEvidence"] = DaggerfallPersonFlats.DrawEvidence;
        payload["gateEvidence"] = DaggerfallPersonFlats.GateEvidence;
        payload["state"] = DaggerfallPersonFlats.DefaultState;
        payload["flatsCfg"] = flatsConfig.Config is null ? flatsConfig.Reason : "read, sha256 " + flatsConfig.Sha256;
        payload["note"] =
            "faction is byte +4 | byte +5 << 8 (FALL.EXE takes 0x187D30[region] for a faction of 0, which is not modeled); " +
            "payloadFlags is the person payload's byte +2 as FALL.EXE sets it from word +2 (0x20 for its bit 0x10, 0x10 for " +
            "its bit 0x20; meaning not read); byte +0xA (0x1D) marks the person and is no action; position is the record's " +
            "stored point (block units, Y down), where the scene places the flat's node";
        return Row(PersonsKind, payload);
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

    /// <summary>The meshes row, from the rows the reader built per distinct id, with the texture context they were read in.</summary>
    /// <param name="meshes">One object per distinct id.</param>
    /// <param name="variants">The scene's texture context (B5).</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Meshes(JsonArray meshes, DaggerfallTextureVariants variants)
    {
        ArgumentNullException.ThrowIfNull(meshes);
        ArgumentNullException.ThrowIfNull(variants);
        return Row(MeshesKind, new JsonObject { ["meshes"] = meshes, ["textureVariants"] = Variants(variants) });
    }

    /// <summary>
    ///     A texture context as the rows state it (<see cref="DaggerfallTextureVariants" />, B5): the environment, the climate,
    ///     its digit and class, the weather byte, a dungeon's table, where the context came from, the rule and its evidence.
    /// </summary>
    /// <param name="variants">The context.</param>
    /// <returns>The object.</returns>
    public static JsonObject Variants(DaggerfallTextureVariants variants)
    {
        ArgumentNullException.ThrowIfNull(variants);
        var payload = new JsonObject
        {
            ["rule"] = DaggerfallTextureVariants.RuleId,
            ["environment"] = variants.Environment.ToString(),
            ["climate"] = variants.Climate,
            ["digit"] = variants.Digit,
            ["climateClass"] = DaggerfallTextureVariants.ClassOf(variants.Climate),
            ["weather"] = variants.Weather,
            ["table"] = new JsonArray(variants.Table.Select(static word => (JsonNode?)word).ToArray()),
            ["source"] = variants.Source,
            ["evidence"] = DaggerfallTextureVariants.Evidence
        };
        if (variants.Environment == DaggerfallTextureEnvironment.Dungeon)
        {
            payload["tableEvidence"] = DaggerfallTextureVariants.DungeonTableEvidence;
        }

        return payload;
    }

    /// <summary>
    ///     The dungeon record row. A 1995 demo's record (<see cref="DaggerfallDungeonRecordLayout.Demo1995" />)
    ///     slices its own 10-byte dungeon header, locates the record at its MAPDITEM offset, states its layout and its
    ///     grid rule (<see cref="Demo1995GridRule" />) and gives each slot its stored z; a retail row is unchanged.
    /// </summary>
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
        var demo = record.Layout == DaggerfallDungeonRecordLayout.Demo1995;
        var slots = new JsonArray();
        foreach (var slot in blocks.Slots)
        {
            var row = new JsonObject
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
            };
            if (demo)
            {
                row["storedZ"] = -slot.Cell.Z;
            }

            slots.Add((JsonNode)row);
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
                record.DungeonHeaderLength)),
            ["blockCount"] = record.BlockCount,
            ["slots"] = slots,
            ["nonZeroUnusedSlots"] = record.NonZeroUnusedSlots,
            ["gridRule"] = demo
                ? Demo1995GridRule
                : "a block at grid (X, Z) is offset by +2048 X and +2048 Z natively, (2048 X, 0, -2048 Z) in the " +
                  "scene frame (Z negated, X not)"
        };
        if (demo)
        {
            payload["layout"] = "1995 demo MAPDITEM: a 10-byte dungeon header and exactly its block count of blocks";
        }

        var location = new SceneSourceLocation(item.Reference.ToString(), "dungeon", record.SourceOffset,
            record.Bytes.Length, item.Reference);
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

    /// <summary>
    ///     Why a TEXTURE.199 flat is not drawn (<see cref="DaggerfallRdbMarkers" />): a marker kept in the markers row, or a
    ///     record-10 flat outside the start slot that FALL.EXE creates no object for.
    /// </summary>
    private static string MarkerReason(DaggerfallScenePlacedBlock placed, DaggerfallRdbFlatResource flat)
    {
        return DaggerfallRdbMarkers.IsCreated(placed, flat) is false
            ? DaggerfallRdbMarkers.NotCreatedNote
            : "a TEXTURE.199 marker, which FALL.EXE draws only with the marker option: kept in " + MarkersKind;
    }

    /// <summary>
    ///     A marker's role payload as rdb_parse_objects copies it (<see cref="DaggerfallRdbMarkers.RoleEvidence" />): the
    ///     random monster's level word, the fixed monster's id and creature bytes, and the start marker's cell parameters.
    /// </summary>
    private static void AddRolePayload(JsonObject row, DaggerfallRdbMarkerRole role, DaggerfallRdbFlatResource flat)
    {
        switch (role)
        {
            case DaggerfallRdbMarkerRole.RandomMonster:
                row["levelWord"] = flat.Flags;
                row["levelWordNote"] =
                    "word +2 goes to the creature payload's +0x13; when it is 0, FALL.EXE draws 1 + rand() % 6 at load " +
                    "(sub_7d6ae(1, 6)); byte +5 goes to +0x17 and byte +0xA to +0x24";
                break;
            case DaggerfallRdbMarkerRole.FixedMonster:
                row["monsterId"] = flat.Magnitude;
                row["monsterNote"] =
                    "byte +4 (the monster id) goes to the creature payload's +0x13, byte +5 to +0x17, byte +2 to +0x23 and " +
                    "byte +0xA to +0x24";
                break;
            case DaggerfallRdbMarkerRole.Start:
                row["cellParameters"] = new JsonObject
                {
                    ["word2"] = flat.Flags,
                    ["byte5"] = flat.SoundIndex,
                    ["byte4"] = flat.Magnitude,
                    ["evidence"] = DaggerfallRdbMarkers.CellParametersEvidence
                };
                break;
        }
    }

    /// <summary>A coordinate with a negative zero written as zero (a translation of an engine 0 is -0 in float32).</summary>
    private static float Unsigned(float value)
    {
        return BitConverter.SingleToInt32Bits(value) == int.MinValue ? 0f : value;
    }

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
