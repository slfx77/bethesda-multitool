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
///     sub-block's interior set, per placed block its models, its flats (with what FALL.EXE does with each, RE-31), its
///     editor markers, its person objects (B5; a block holding none has no persons row) and its scenery flats, the mesh
///     resolutions, the scene's presentation (its climate set and the engine state it shows), and for a location its
///     layout. Rows are split per block so no payload approaches the 1 MiB native-row bound (the largest retail block
///     places 110 objects and 41 scenery flats).
/// </summary>
internal static class DaggerfallRmbSceneNativeState
{
    /// <summary>A block row: its FLD header facts and (full detail) its bytes.</summary>
    public const string BlockKind = "bmt.daggerfall.rmb.block";

    /// <summary>A placed block's models (a sub-block's exterior models and the block's own) with fields, outcome and identity.</summary>
    public const string PlacementsKind = "bmt.daggerfall.rmb.placements";

    /// <summary>A placed block's flats (a sub-block's exterior flats and the block's own) with fields, role and identity.</summary>
    public const string FlatsKind = "bmt.daggerfall.rmb.flats";

    /// <summary>
    ///     A placed block's TEXTURE.199 editor markers with their engine and document positions: the scene's marker channel
    ///     (FALL.EXE draws them only with the marker option, so they are never billboards).
    /// </summary>
    public const string MarkersKind = "bmt.daggerfall.rmb.markers";

    /// <summary>
    ///     A placed block's person objects (B5, <see cref="DaggerfallPersonFlats" />): each block flat with a faction word as
    ///     the kind-8 person FALL.EXE makes of it, with its faction, texture, positions, whether the scene draws it and what
    ///     FLATS.CFG's gate would do; only for a block that holds one.
    /// </summary>
    public const string PersonsKind = "bmt.daggerfall.rmb.persons";

    /// <summary>A placed block's scenery flats: the ground grid's cells FALL.EXE draws a nature flat at.</summary>
    public const string SceneryKind = "bmt.daggerfall.rmb.scenery";

    /// <summary>
    ///     The scene's presentation: the climate set its climate-dependent textures come from and the engine state it shows
    ///     (by day, marker option off), a presentation default when the caller supplied none.
    /// </summary>
    public const string PresentationKind = "bmt.daggerfall.rmb.presentation";

    /// <summary>Every distinct ARCH3D id the scene asked for, how it resolved, and where its rows went.</summary>
    public const string MeshesKind = "bmt.daggerfall.rmb.meshes";

    /// <summary>A location's layout: its cells and their outcomes.</summary>
    public const string LocationKind = "bmt.daggerfall.rmb.location";

    /// <summary>The payload version of every row.</summary>
    public const int PayloadVersion = 1;

    /// <summary>The payload version of the placements, flats and markers rows (2 since RE-31).</summary>
    public const int ObjectPayloadVersion = 2;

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
            ["verticalRule"] = DaggerfallRmbSceneUnits.VerticalRuleId,
            ["verticalEvidence"] = DaggerfallRmbSceneUnits.VerticalEvidence,
            ["groundHeight"] = DaggerfallRmbSceneUnits.GroundHeight,
            ["frameRule"] = DaggerfallRmbSceneUnits.FrameRuleId,
            ["groundRule"] = DaggerfallRmbSceneGround.GeometryRuleId,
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
            var sub = placed.Block.SubBlockOf(entry);
            var (x, y, z) = sub is not null
                ? DaggerfallRmbSceneUnits.SubBlockModelPosition(sub, model)
                : DaggerfallRmbSceneUnits.MiscModelPosition(model);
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
                ["rotation"] = new JsonArray(model.XRotation, (int)model.YRotation, model.ZRotation),
                ["yRotation"] = model.YRotation,
                ["enginePosition"] = new JsonArray(x, y, z),
                ["identity"] = mesh is { IsResolved: true } ? placed.Identity(entry) : null,
                ["reason"] = mesh is { IsResolved: true } ? null : mesh?.Reason
            };
            if (sub is not null)
            {
                row["meshYaw"] = DaggerfallRmbSceneUnits.SubBlockModelYaw(sub, model);
                row["liftCondition"] = DaggerfallRmbSceneUnits.WouldLift(model);
            }

            rows.Add((JsonNode)row);
        }

        var payload = Scoped(placed, "models", rows);
        payload["positionNote"] =
            "position is the record's second triple (+0x24/+0x28/+0x2C), the one FALL.EXE moves and turns; position1 " +
            "(+0x18) is kept raw (overwritten every frame by the draw path, never read, RE-31 V24); rotation is the dwords " +
            "at +0x30, +0x34 (its low word, yRotation) and +0x38, A, B and C of Rz(C) Rx(A) Ry(-B); meshYaw is B plus the " +
            "sub-block's yaw, reduced to one turn; enginePosition is the position in the block (block units, Y down) under " +
            DaggerfallRmbSceneUnits.VerticalRuleId + " with H = 0; liftCondition says FALL.EXE 1.07 would lift the model by " +
            "its mesh height (not modeled)";
        payload["rotationRule"] = DaggerfallRmbSceneUnits.MiscRotationRuleId;
        return Row(PlacementsKind, payload, ObjectPayloadVersion);
    }

    /// <summary>The flats of one placed block, with what FALL.EXE does with each (RE-31).</summary>
    /// <param name="resolved">The placed block with its resolutions.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Flats(DaggerfallRmbSceneResolvedBlock resolved)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        var placed = resolved.Placed;
        var rows = new JsonArray();
        foreach (var entry in placed.Block.Objects)
        {
            if (entry.Flat is not { } flat || resolved.FlatPlans[entry.Ordinal] is not { } plan)
            {
                continue;
            }

            var sprite = resolved.Flats[entry.Ordinal];
            var drawn = sprite is { IsResolved: true };
            var (x, y, z) = EnginePosition(placed, entry, flat);
            var row = new JsonObject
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
                ["role"] = plan.Role.ToString(),
                ["drawnArchive"] = plan.IsDrawn ? JsonValue.Create(plan.Archive) : null,
                ["drawnRecord"] = plan.IsDrawn ? JsonValue.Create(plan.Record) : null,
                ["remapped"] = plan.Remapped,
                ["nightLightRecord"] = plan.NightLightRecord is { } light ? JsonValue.Create(light) : null,
                ["enginePosition"] = new JsonArray(x, y, z),
                ["insideBlock"] = DaggerfallRmbSceneUnits.IsInsideBlock(x, z),
                ["identity"] = drawn ? placed.Identity(entry) : null,
                ["reason"] = drawn ? null : Reason(plan, sprite)
            };
            rows.Add((JsonNode)row);
        }

        var payload = Scoped(placed, "flats", rows);
        payload["sizeRule"] = DaggerfallSceneFlats.SizeRule;
        payload["anchorRule"] = DaggerfallSceneFlatStyle.RmbAnchorRule;
        payload["brightnessRule"] = DaggerfallSceneFlatStyle.RmbBrightnessRule;
        payload["subBlockBrightnessRule"] = DaggerfallSceneFlatStyle.RmbSubBlockBrightnessRule;
        payload["roleRule"] = DaggerfallRmbSceneFlatPlan.RuleId;
        payload["blockFlatEvidence"] = DaggerfallRmbSceneFlatPlan.MiscEvidence;
        payload["subBlockFlatEvidence"] = DaggerfallRmbSceneFlatPlan.SubBlockEvidence;
        payload["subBlockPositionRule"] = DaggerfallRmbSceneUnits.SubBlockFlatRuleId;
        return Row(FlatsKind, payload, ObjectPayloadVersion);
    }

    /// <summary>The TEXTURE.199 editor markers of one placed block (the scene's marker channel).</summary>
    /// <param name="resolved">The placed block with its resolutions.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Markers(DaggerfallRmbSceneResolvedBlock resolved)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        var placed = resolved.Placed;
        var rows = new JsonArray();
        foreach (var entry in placed.Block.Objects)
        {
            if (entry.Flat is not { } flat ||
                resolved.FlatPlans[entry.Ordinal] is not { Role: DaggerfallRmbSceneFlatRole.Marker } plan)
            {
                continue;
            }

            var (x, y, z) = EnginePosition(placed, entry, flat);
            var document = DaggerfallRmbSceneUnits.Translation(x, y, z, placed.Column, placed.Row);
            rows.Add((JsonNode)new JsonObject
            {
                ["identity"] = placed.Identity(entry),
                ["kind"] = entry.Kind.ToString(),
                ["archive"] = flat.TextureArchive,
                ["record"] = flat.TextureRecord,
                ["object"] = plan.MarkerObject,
                ["enginePosition"] = new JsonArray(x, y, z),
                ["documentPosition"] = new JsonArray(Unsigned(document.X), Unsigned(document.Y), Unsigned(document.Z)),
                ["insideBlock"] = DaggerfallRmbSceneUnits.IsInsideBlock(x, z)
            });
        }

        var payload = Scoped(placed, "markers", rows);
        payload["rule"] =
            "TEXTURE.199 flats are editor markers FALL.EXE draws only when the marker option [0x1A5C25] is set (RE-31, " +
            "0x83D3F..0x83EC1 and 0x83A45..0x83B39), so the scene keeps them here and draws no billboard; a sub-block " +
            "marker of record (& 0x1F) 10, 11, 15, 16, 18 or 19 also becomes an object at its composed point (sub_849e4, " +
            "object true); documentPosition is the marker's point in the scene document (native units)";
        return Row(MarkersKind, payload, ObjectPayloadVersion);
    }

    /// <summary>
    ///     The person objects of one placed block (see <see cref="PersonsKind" />): each block flat with a faction word, in
    ///     object order, at the position FALL.EXE copies from the flat, drawn under the flat's identity.
    /// </summary>
    /// <param name="resolved">The placed block with its resolutions.</param>
    /// <param name="flatsConfig">The scene's FLATS.CFG.</param>
    /// <returns>The row, or null when the block holds no person.</returns>
    public static SceneNativeState? Persons(DaggerfallRmbSceneResolvedBlock resolved,
        DaggerfallFlatsConfigLookup flatsConfig)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        ArgumentNullException.ThrowIfNull(flatsConfig);
        var placed = resolved.Placed;
        var rows = new JsonArray();
        foreach (var entry in placed.Block.Objects)
        {
            if (entry.Flat is not { } flat ||
                resolved.FlatPlans[entry.Ordinal] is not { Role: DaggerfallRmbSceneFlatRole.Person } plan)
            {
                continue;
            }

            var sprite = resolved.Flats[entry.Ordinal];
            var drawn = sprite is { IsResolved: true };
            var (x, y, z) = EnginePosition(placed, entry, flat);
            var document = DaggerfallRmbSceneUnits.Translation(x, y, z, placed.Column, placed.Row);
            rows.Add((JsonNode)new JsonObject
            {
                ["identity"] = placed.Identity(entry),
                ["ordinal"] = entry.Ordinal,
                ["kind"] = DaggerfallPersonFlats.ObjectKind,
                ["faction"] = flat.FactionId,
                ["textureBits"] = flat.TextureBits,
                ["archive"] = flat.TextureArchive,
                ["record"] = flat.TextureRecord,
                ["drawn"] = drawn,
                ["reason"] = drawn ? null : Reason(plan, sprite),
                ["enginePosition"] = new JsonArray(x, y, z),
                ["documentPosition"] = new JsonArray(Unsigned(document.X), Unsigned(document.Y), Unsigned(document.Z)),
                ["flatsCfg"] = DaggerfallPersonFlats.Facts(flatsConfig, flat.TextureArchive, flat.TextureRecord)
            });
        }

        if (rows.Count == 0)
        {
            return null;
        }

        var payload = Scoped(placed, "persons", rows);
        payload["rule"] = DaggerfallPersonFlats.RuleId;
        payload["evidence"] = DaggerfallPersonFlats.RmbEvidence;
        payload["drawEvidence"] = DaggerfallPersonFlats.DrawEvidence;
        payload["gateEvidence"] = DaggerfallPersonFlats.GateEvidence;
        payload["state"] = DaggerfallPersonFlats.DefaultState;
        payload["flatsCfg"] = flatsConfig.Config is null ? flatsConfig.Reason : "read, sha256 " + flatsConfig.Sha256;
        payload["note"] =
            "faction is the flat's word +0xE; the person stands where FALL.EXE copies the flat's composed position and the " +
            "scene draws it as the flat's billboard (" + DaggerfallSceneFlatStyle.RmbAnchorRule + "), under the flat's " +
            "identity; documentPosition is that point in the scene document (native units)";
        return Row(PersonsKind, payload, ObjectPayloadVersion);
    }

    /// <summary>The scenery flats of one placed block (<see cref="DaggerfallRmbSceneGround" />).</summary>
    /// <param name="resolved">The placed block with its resolutions.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Scenery(DaggerfallRmbSceneResolvedBlock resolved)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        var placed = resolved.Placed;
        var rows = new JsonArray();
        foreach (var scenery in resolved.Scenery)
        {
            var drawn = scenery.Sprite.IsResolved;
            rows.Add((JsonNode)new JsonObject
            {
                ["cell"] = scenery.Index,
                ["tile"] = new JsonArray(scenery.Vertex / DaggerfallRmbBlock.TilesPerSide,
                    scenery.Vertex % DaggerfallRmbBlock.TilesPerSide),
                ["raw"] = scenery.Raw,
                ["archive"] = scenery.Archive,
                ["record"] = scenery.Record,
                ["identity"] = drawn ? resolved.Identity(scenery) : null,
                ["reason"] = drawn ? null : scenery.Sprite.Reason
            });
        }

        var payload = Scoped(placed, "scenery", rows);
        payload["rule"] = DaggerfallRmbSceneGround.SceneryRuleId;
        payload["evidence"] = DaggerfallRmbSceneGround.SceneryEvidence;
        payload["groundShifted"] = placed.GroundShifted;
        payload["tileNote"] =
            "cell is the RMB scenery cell (row x 16 + column, row 0 north, the identity's index); tile is the (row, column) " +
            "of the map tile whose north-west vertex the flat stands on: the cell's own, or one row south when groundShifted " +
            "(" + DaggerfallRmbSceneGround.NorthRowRuleId + ": the stamp writes the block's rows 0 to 14 on rows 1 to 15 and " +
            "drops its row 15)";
        payload["groundDrawn"] = resolved.GroundDrawn;
        payload["groundReason"] = resolved.GroundReason;
        return Row(SceneryKind, payload, PayloadVersion);
    }

    /// <summary>
    ///     The presentation row: the climate set, the texture context the meshes were read in (B5) and the engine state the
    ///     scene shows.
    /// </summary>
    /// <param name="climate">The scene's climate set.</param>
    /// <param name="variants">The meshes' texture context.</param>
    /// <param name="objectsOnly">
    ///     Whether the scene places the blocks' models and flats alone (<see cref="DaggerfallRmbSceneInputs.ObjectsOnly" />):
    ///     the row then also states <c>objectsOnly</c> and why; a whole block's row is the same as before the option.
    /// </param>
    /// <returns>The row.</returns>
    public static SceneNativeState Presentation(DaggerfallRmbClimate climate, DaggerfallTextureVariants variants,
        bool objectsOnly = false)
    {
        ArgumentNullException.ThrowIfNull(climate);
        ArgumentNullException.ThrowIfNull(variants);
        var payload = new JsonObject
        {
            ["climate"] = climate.Climate,
            ["climateIndex"] = climate.ClimateIndex,
            ["climateClass"] = climate.ClimateClass,
            ["variant"] = climate.Variant.ToString(),
            ["token"] = climate.Token,
            ["groundArchive"] = climate.GroundArchive,
            ["natureArchive"] = climate.NatureArchive,
            ["presentationDefault"] = climate.IsDefault,
            ["source"] = climate.IsDefault
                ? "the reader's presentation default (a block alone states no climate): climate 231, summer, no rain"
                : "supplied by the reader's caller (a world adapter reads the location's CLIMATE.PAK value)",
            ["time"] = "day",
            ["markerOption"] = false,
            ["persons"] = DaggerfallPersonFlats.DefaultState,
            ["weather"] = variants.Weather,
            ["textureVariants"] = DaggerfallSceneNativeState.Variants(variants),
            ["rule"] = DaggerfallRmbClimate.RuleId,
            ["evidence"] = DaggerfallRmbClimate.Evidence,
            ["notModeled"] =
                "the season and the weather are run-time state (the variant stands for the ground's, the weather byte for " +
                "the models', and the two are given apart: FALL.EXE's winter ground also follows the month); the models " +
                "draw the TEXTURE sets sub_85407 and sub_145CD pick for this climate's digit and weather (" +
                DaggerfallTextureVariants.RuleId + ", B5); the TEXTURE.210 night lights are not lit by day"
        };
        if (objectsOnly)
        {
            payload["objectsOnly"] = true;
            payload["objectsOnlyReason"] =
                "the block's models and flats alone: a Daggerfall wilderness draws the block's ground and scenery from " +
                "its terrain, into which FALL.EXE's city stamp sub_88551 wrote them";
        }

        return Row(PresentationKind, payload, PayloadVersion);
    }

    /// <summary>The meshes row, from the rows the reader built per distinct id.</summary>
    /// <param name="meshes">One object per distinct id.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Meshes(JsonArray meshes)
    {
        ArgumentNullException.ThrowIfNull(meshes);
        return Row(MeshesKind, new JsonObject { ["meshes"] = meshes }, PayloadVersion);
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
                ["groundShifted"] = cell.GroundShifted,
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
                "the caller supplies the cells (which block a location names at which cell, the row order, and whether " +
                "a cell's ground is stamped one row south, groundShifted, " + DaggerfallRmbSceneGround.NorthRowRuleId +
                ", are not decided here)"
        }, PayloadVersion);
    }

    /// <summary>Why a flat is not drawn, from its plan (or its sprite's reason).</summary>
    /// <param name="plan">The flat's plan.</param>
    /// <param name="sprite">Its sprite, when the plan draws it.</param>
    /// <returns>The reason.</returns>
    public static string Reason(DaggerfallRmbSceneFlatPlan plan, DaggerfallSceneFlat? sprite)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return plan.Role switch
        {
            DaggerfallRmbSceneFlatRole.Marker =>
                "a TEXTURE.199 editor marker, which FALL.EXE draws only with the marker option: kept in " + MarkersKind,
            DaggerfallRmbSceneFlatRole.Person when plan.SkippedWord =>
                "a person object (B5) whose texture word is 0 or 0xFFFF, which FALL.EXE's kind-8 draw skips: kept in " +
                PersonsKind,
            DaggerfallRmbSceneFlatRole.Person => sprite?.Reason ?? "a person object whose sprite was not resolved",
            DaggerfallRmbSceneFlatRole.Skipped => "a texture word of 0 or 0xFFFF, which FALL.EXE's draw loops skip",
            _ => sprite?.Reason ?? "a flat whose sprite was not resolved"
        };
    }

    private static SceneElementRef Document => new(SceneElementKind.Document);

    /// <summary>A coordinate with a negative zero written as zero (a translation of an engine 0 is -0 in float32).</summary>
    private static float Unsigned(float value)
    {
        return BitConverter.SingleToInt32Bits(value) == int.MinValue ? 0f : value;
    }

    /// <summary>A flat's engine position in its block under FALL.EXE's composition and the vertical rule (H = 0).</summary>
    private static (double X, double Y, double Z) EnginePosition(DaggerfallRmbScenePlacedBlock placed,
        DaggerfallRmbSceneObject entry, DaggerfallRmbFlat flat)
    {
        return placed.Block.SubBlockOf(entry) is { } sub
            ? DaggerfallRmbSceneUnits.SubBlockFlatPosition(sub, flat)
            : DaggerfallRmbSceneUnits.MiscFlatPosition(flat);
    }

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

    private static SceneNativeState Row(string kind, JsonObject payload, int version)
    {
        return new SceneNativeState(Document, kind, version, payload.ToJsonString());
    }
}
