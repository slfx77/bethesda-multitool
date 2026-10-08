using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The RMB exterior scene's own native rows (cut-2 SCENE-3D plan, slice S4), each targeting the document, beside the
///     placed meshes' and sprites' rows the scene keeps once per distinct document: per distinct block its FLD header facts
///     (positions, buildings, unknown words, sizes, names, the ground grids and an automap digest) and a census of each
///     sub-block's interior set, per placed block its models and its flats with their fields, outcome and identity, the mesh
///     resolutions, and for a location its layout. Rows are split per block so no payload approaches the 1 MiB native-row
///     bound (the largest retail block places 110 objects).
/// </summary>
internal static class DaggerfallRmbSceneNativeState
{
    /// <summary>A block row: its FLD header facts and (full detail) its bytes.</summary>
    public const string BlockKind = "bmt.daggerfall.rmb.block";

    /// <summary>A placed block's models (a sub-block's exterior models and the block's own) with fields, outcome and identity.</summary>
    public const string PlacementsKind = "bmt.daggerfall.rmb.placements";

    /// <summary>A placed block's flats (a sub-block's exterior flats and the block's own) with fields, outcome and identity.</summary>
    public const string FlatsKind = "bmt.daggerfall.rmb.flats";

    /// <summary>Every distinct ARCH3D id the scene asked for, how it resolved, and where its rows went.</summary>
    public const string MeshesKind = "bmt.daggerfall.rmb.meshes";

    /// <summary>A location's layout: its cells and their outcomes.</summary>
    public const string LocationKind = "bmt.daggerfall.rmb.location";

    /// <summary>The payload version of every row.</summary>
    public const int PayloadVersion = 1;

    /// <summary>The reason a sub-block's exterior flat is not drawn.</summary>
    public const string SubBlockFlatReason =
        "a sub-block's exterior flat: FALL.EXE's composition of its position (whether it turns with the sub-block like a " +
        "model) was not read (RE-26 lists flats among what it did not model), so it is kept as a native row and not drawn";

    /// <summary>The block row.</summary>
    /// <param name="block">The parsed block.</param>
    /// <param name="reference">The block's occurrence (the item, or the companion that served it).</param>
    /// <param name="cells">The layout cells that place it (empty for a block read alone).</param>
    /// <param name="detail">Whether raw bytes are retained.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Block(DaggerfallRmbSceneBlock block, AssetReference reference, IReadOnlyList<int> cells,
        ModelNativeDetail detail)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(cells);
        var parsed = block.Block;
        var used = parsed.SubRecords.Count;
        var positions = new JsonArray();
        var buildings = new JsonArray();
        var interiors = new JsonArray();
        foreach (var sub in parsed.SubRecords)
        {
            var slot = parsed.BlockPositions[sub.Index];
            positions.Add((JsonNode)new JsonArray(sub.Index, slot.Unknown1, slot.Unknown2, slot.XPos, slot.ZPos,
                slot.YRotation));
            var building = parsed.Buildings[sub.Index];
            buildings.Add((JsonNode)new JsonArray(sub.Index, building.NameSeed, building.ServiceTimeLimit,
                building.FactionId, building.Sector, building.LocationId, building.BuildingType.ToString(),
                building.Quality));
            interiors.Add((JsonNode)new JsonObject
            {
                ["sub"] = sub.Index,
                ["declaredSize"] = sub.DeclaredSize,
                ["trailingByte"] = sub.TrailingByte is { } trailing ? JsonValue.Create(trailing) : null,
                ["exteriorHeader"] = Words(sub.Exterior.HeaderUnknowns),
                ["exterior"] = Counts(sub.Exterior),
                ["interiorHeader"] = Words(sub.Interior.HeaderUnknowns),
                ["interior"] = Counts(sub.Interior)
            });
        }

        var names = new JsonArray();
        for (var i = 0; i < parsed.OtherNames.Count; i++)
        {
            if (parsed.OtherNames[i].Length > 0)
            {
                names.Add((JsonNode)new JsonArray(i, parsed.OtherNames[i]));
            }
        }

        var payload = new JsonObject
        {
            ["name"] = block.Name,
            ["length"] = block.Bytes.Length,
            ["sha256"] = block.Sha256,
            ["headerName"] = parsed.HeaderName,
            ["subBlocks"] = used,
            ["miscModels"] = parsed.Misc3dObjects.Count,
            ["miscFlats"] = parsed.MiscFlats.Count,
            ["positionColumns"] = new JsonArray("sub", "unknown1", "unknown2", "x", "z", "yRotation"),
            ["positions"] = positions,
            ["buildingColumns"] = new JsonArray("sub", "nameSeed", "serviceTimeLimit", "factionId", "sector",
                "locationId", "type", "quality"),
            ["buildings"] = buildings,
            ["section2"] = new JsonArray(parsed.Section2Unknown.Take(used).Select(static word => (JsonNode?)word).ToArray()),
            ["subBlockSets"] = interiors,
            ["otherNames"] = names,
            ["groundHeader"] = Convert.ToHexStringLower(parsed.GroundHeader.Span),
            ["groundTiles"] = Convert.ToHexStringLower(parsed.GroundTiles.Select(static tile => tile.Raw).ToArray()),
            ["groundScenery"] = Convert.ToHexStringLower(parsed.GroundScenery.Select(static cell => cell.Raw).ToArray()),
            ["automapSha256"] = Convert.ToHexStringLower(SHA256.HashData(parsed.AutoMap.Span)),
            ["cells"] = new JsonArray(cells.Select(static cell => (JsonNode?)cell).ToArray()),
            ["placementRule"] = DaggerfallRmbSceneUnits.PlacementRuleId,
            ["placementEvidence"] = DaggerfallRmbSceneUnits.PlacementEvidence,
            ["frameRule"] = DaggerfallRmbSceneUnits.FrameRuleId,
            ["groundRule"] = DaggerfallRmbSceneFormat.GroundRule.Id,
            ["exteriorRule"] = DaggerfallRmbSceneFormat.ExteriorRule.Id
        };
        var location = new SceneSourceLocation(reference.ToString(), "block", 0, block.Bytes.Length, reference);
        if (detail != ModelNativeDetail.Full)
        {
            return new SceneNativeState(Document, BlockKind, PayloadVersion, payload.ToJsonString(), location);
        }

        return new SceneNativeState(Document, BlockKind, PayloadVersion, payload.ToJsonString(), location,
            new ReadOnlyMemory<byte>(block.Bytes));
    }

    /// <summary>The models of one placed block.</summary>
    /// <param name="resolved">The placed block with its resolutions.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Placements(DaggerfallRmbSceneResolvedBlock resolved)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        var placed = resolved.Placed;
        var rows = new JsonArray();
        foreach (var entry in placed.Block.Objects)
        {
            if (entry.Model is not { } model)
            {
                continue;
            }

            var mesh = resolved.Meshes[entry.Ordinal];
            var row = new JsonObject
            {
                ["ordinal"] = entry.Ordinal,
                ["kind"] = entry.Kind.ToString(),
                ["sub"] = entry.SubBlock,
                ["index"] = entry.Index,
                ["objectId1"] = model.ObjectId1,
                ["objectId2"] = model.ObjectId2,
                ["id"] = model.ModelId,
                ["objectType"] = model.ObjectType,
                ["unknown"] = new JsonArray(model.Unknown1, model.Unknown2, model.Unknown3, model.Unknown4,
                    model.Unknown5),
                ["position1"] = new JsonArray(model.XPos1, model.YPos1, model.ZPos1),
                ["position"] = new JsonArray(model.XPos, model.YPos, model.ZPos),
                ["yRotation"] = model.YRotation,
                ["identity"] = mesh is { IsResolved: true } ? placed.Identity(entry) : null,
                ["reason"] = mesh is { IsResolved: true } ? null : mesh?.Reason
            };
            if (placed.Block.SubBlockOf(entry) is { } sub)
            {
                row["meshYaw"] = DaggerfallRmbSceneUnits.SubBlockModelYaw(sub, model);
            }

            rows.Add((JsonNode)row);
        }

        var payload = Scoped(placed, "models", rows);
        payload["positionNote"] =
            "position is the record's second triple (+0x24/+0x28/+0x2C), the one FALL.EXE moves and turns; position1 " +
            "(+0x18) is kept raw; meshYaw is the model's yaw plus its sub-block's, reduced to one turn";
        return Row(PlacementsKind, payload);
    }

    /// <summary>The flats of one placed block.</summary>
    /// <param name="resolved">The placed block with its resolutions.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Flats(DaggerfallRmbSceneResolvedBlock resolved)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        var placed = resolved.Placed;
        var rows = new JsonArray();
        foreach (var entry in placed.Block.Objects)
        {
            if (entry.Flat is not { } flat)
            {
                continue;
            }

            var sprite = resolved.Flats[entry.Ordinal];
            var drawn = sprite is { IsResolved: true };
            string? reason = null;
            if (entry.Kind == DaggerfallRmbSceneObjectKind.SubBlockFlat)
            {
                reason = SubBlockFlatReason;
            }
            else if (!drawn)
            {
                reason = sprite?.Reason;
            }

            rows.Add((JsonNode)new JsonObject
            {
                ["ordinal"] = entry.Ordinal,
                ["kind"] = entry.Kind.ToString(),
                ["sub"] = entry.SubBlock,
                ["index"] = entry.Index,
                ["position"] = new JsonArray(flat.XPos, flat.YPos, flat.ZPos),
                ["textureBits"] = flat.TextureBits,
                ["archive"] = flat.TextureArchive,
                ["record"] = flat.TextureRecord,
                ["factionId"] = flat.FactionId,
                ["flags"] = flat.Flags,
                ["editor"] = flat.TextureArchive == DaggerfallSceneFlats.EditorArchive,
                ["identity"] = drawn ? placed.Identity(entry) : null,
                ["reason"] = reason
            });
        }

        var payload = Scoped(placed, "flats", rows);
        payload["sizeRule"] = DaggerfallSceneFlats.SizeRule;
        payload["anchorRule"] = DaggerfallSceneFlatStyle.RmbAnchorRule;
        payload["brightnessRule"] = DaggerfallSceneFlatStyle.RmbBrightnessRule;
        return Row(FlatsKind, payload);
    }

    /// <summary>The meshes row, from the rows the reader built per distinct id.</summary>
    /// <param name="meshes">One object per distinct id.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Meshes(JsonArray meshes)
    {
        ArgumentNullException.ThrowIfNull(meshes);
        return Row(MeshesKind, new JsonObject { ["meshes"] = meshes });
    }

    /// <summary>The location row: the layout's cells and their outcomes.</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="blocks">The layout as the scene resolved it.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Location(DaggerfallRmbSceneLayout layout, DaggerfallRmbSceneLocationBlocks blocks)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(blocks);
        var cells = new JsonArray();
        for (var index = 0; index < layout.Cells.Count; index++)
        {
            var cell = layout.Cells[index];
            var resolution = blocks.Cells[index];
            cells.Add((JsonNode)new JsonObject
            {
                ["cell"] = index,
                ["block"] = cell.BlockName,
                ["column"] = cell.Column,
                ["row"] = cell.Row,
                ["companion"] = resolution.Item?.Reference.Path,
                ["sha256"] = resolution.Block?.Sha256,
                ["resolved"] = resolution.IsResolved,
                ["reason"] = resolution.Reason
            });
        }

        return Row(LocationKind, new JsonObject
        {
            ["name"] = layout.Name,
            ["cells"] = cells,
            ["gridRule"] =
                "a block at load_city_blocks' (column, row) has its origin at X0 = column << 12 and its far edge at " +
                "Z0 = (row + 1) << 12 natively, (4096 column, 0, -4096 row) x 256 in the scene frame (Z negated, X not); " +
                "the caller supplies the cells (which block a location names at which cell, and the row order, are not " +
                "decided here)"
        });
    }

    private static SceneElementRef Document => new(SceneElementKind.Document);

    private static JsonObject Counts(DaggerfallRmbBlockData set)
    {
        return new JsonObject
        {
            ["models"] = set.Models.Count,
            ["flats"] = set.Flats.Count,
            ["section3"] = set.Section3.Count,
            ["people"] = set.People.Count,
            ["doors"] = set.Doors.Count
        };
    }

    private static JsonArray Words(IReadOnlyList<short> words)
    {
        return new JsonArray(words.Select(static word => (JsonNode?)word).ToArray());
    }

    private static JsonObject Scoped(DaggerfallRmbScenePlacedBlock placed, string name, JsonArray rows)
    {
        return new JsonObject
        {
            ["cell"] = placed.Cell is { } cell ? JsonValue.Create(cell) : null,
            ["block"] = placed.Block.Name,
            ["grid"] = new JsonArray(placed.Column, placed.Row),
            [name] = rows
        };
    }

    private static SceneNativeState Row(string kind, JsonObject payload)
    {
        return new SceneNativeState(Document, kind, PayloadVersion, payload.ToJsonString());
    }
}
