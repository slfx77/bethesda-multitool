using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Arena;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>
///     The Arena scene's own native rows (cut-2 SCENE-3D plan, slice S5): the map (MIF) or chunk (RMD) facts with the raw
///     file, one row per level, one per .INF asked for, the MAP1 flats, and for a map its markers, beside the texture and
///     material rows (<see cref="ArenaSceneTextures" />).
/// </summary>
internal static class ArenaSceneNativeState
{
    /// <summary>The map row: MHDR, the chunk table and the raw map (with full native detail).</summary>
    public const string MapKind = "bmt.arena.mif.map";

    /// <summary>The chunk row: an RMD's form, stream extent and trailing bytes, and the raw chunk.</summary>
    public const string ChunkKind = "bmt.arena.rmd.chunk";

    /// <summary>The level row, targeting the level's scene: its chunks, .INF, census and placement in the document.</summary>
    public const string LevelKind = "bmt.arena.level";

    /// <summary>The .INF row: what one .INF declares and how it was read (the raw file with full native detail).</summary>
    public const string InfKind = "bmt.arena.inf";

    /// <summary>The flats row: every MAP1 flat voxel with the .INF @FLATS entry it names; none is drawn.</summary>
    public const string FlatsKind = "bmt.arena.flats";

    /// <summary>
    ///     The markers row: every start point, lock, trigger, target, door and level transition with its voxel and document
    ///     position, the shape of <c>bmt.battlespire.bs6.markers</c> (<see cref="ArenaSceneMarkers" />).
    /// </summary>
    public const string MarkersKind = "bmt.arena.mif.markers";

    /// <summary>The flat-index reading the flats row states.</summary>
    public const string FlatIndexRule =
        "a MAP1 voxel whose high nibble is 0x8 is a flat; its low byte indexes the level's .INF @FLATS list " +
        "(OpenTESArena's MapGeneration reading, Assumed)";

    /// <summary>The payload version of every row.</summary>
    public const int PayloadVersion = 1;

    /// <summary>The map row.</summary>
    /// <param name="source">The prepared map.</param>
    /// <param name="reference">The map occurrence.</param>
    /// <param name="detail">Whether raw bytes are retained.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Map(ArenaMifSceneSource source, AssetReference reference, ModelNativeDetail detail)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(reference);
        var map = source.Map;
        var chunks = new JsonArray();
        foreach (var chunk in source.Chunks)
        {
            chunks.Add((JsonNode)new JsonArray(chunk.Offset, chunk.Tag, chunk.Length, chunk.Level));
        }

        var starts = new JsonArray();
        foreach (var start in map.StartPoints)
        {
            starts.Add((JsonNode)new JsonArray(start.X, start.Y));
        }

        var payload = new JsonObject
        {
            ["name"] = map.Name,
            ["length"] = source.Bytes.Length,
            ["sha256"] = source.Sha256,
            ["headerBytes"] = source.HeaderBytes,
            ["width"] = map.Width,
            ["depth"] = map.Depth,
            ["startingLevel"] = map.StartingLevelIndex,
            ["declaredLevels"] = map.DeclaredLevelCount,
            ["levels"] = map.Levels.Count,
            ["startPoints"] = starts,
            ["frameRule"] = ArenaSceneUnits.FrameRuleId,
            ["chunkColumns"] = new JsonArray("offset", "tag", "length", "level"),
            ["chunks"] = chunks
        };
        return Raw(MapKind, payload, reference, "map", source.Bytes, detail);
    }

    /// <summary>The chunk row of an RMD.</summary>
    /// <param name="source">The prepared chunk.</param>
    /// <param name="reference">The chunk occurrence.</param>
    /// <param name="detail">Whether raw bytes are retained.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Chunk(ArenaRmdSceneSource source, AssetReference reference, ModelNativeDetail detail)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(reference);
        var payload = new JsonObject
        {
            ["length"] = source.Bytes.Length,
            ["sha256"] = source.Sha256,
            ["form"] = source.IsCompressed ? "word-rle" : "raw",
            ["words"] = ArenaRmdSceneSource.PlaneWords,
            ["streamBytes"] = source.StreamBytes,
            ["trailingBytes"] = source.TrailingBytes,
            ["trailingHex"] = source.TrailingBytes > 0 && source.TrailingBytes <= 1024
                ? Convert.ToHexStringLower(source.Bytes.AsSpan(source.StreamBytes))
                : null,
            ["width"] = ArenaRmdFile.Width,
            ["depth"] = ArenaRmdFile.Depth,
            ["frameRule"] = ArenaSceneUnits.FrameRuleId
        };
        return Raw(ChunkKind, payload, reference, "chunk", source.Bytes, detail);
    }

    /// <summary>The level row, targeting the level's scene.</summary>
    /// <param name="result">What the scene built for the level.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Level(ArenaSceneLevelResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var level = result.Level;
        var census = result.Census;
        var ceiling = result.Inf.Textures.Ceiling;
        var payload = new JsonObject
        {
            ["index"] = level.Index,
            ["label"] = level.Label,
            ["kind"] = level.Kind.ToString(),
            ["levelName"] = level.MifLevel?.LevelName,
            ["info"] = level.InfoName,
            ["floorTextures"] = level.MifLevel?.FloorTextureCount,
            ["inf"] = result.Inf.RequestedName,
            ["infResolved"] = result.Inf.IsResolved,
            ["defaultInf"] = result.DefaultInf,
            ["width"] = level.Planes.Width,
            ["depth"] = level.Planes.Depth,
            ["planes"] = new JsonObject
            {
                ["flor"] = level.Planes.Floor.Length > 0,
                ["map1"] = level.Planes.Map1.Length > 0,
                ["map2"] = level.Planes.Map2.Length > 0
            },
            ["wallHeight"] = result.WallHeight * ArenaSceneUnits.NativeUnitsPerVoxel,
            ["ceiling"] = new JsonObject
            {
                ["height"] = ceiling.Height,
                ["boxScale"] = ceiling.BoxScale,
                ["outdoorDungeon"] = ceiling.OutdoorDungeon,
                ["textureIndex"] = ceiling.TextureIndex
            },
            ["census"] = new JsonObject
            {
                ["walls"] = census.Walls,
                ["raisedPlatforms"] = census.RaisedPlatforms,
                ["transparentWalls"] = census.TransparentWalls,
                ["edges"] = census.Edges,
                ["doors"] = census.Doors,
                ["diagonals"] = census.Diagonals,
                ["flats"] = census.Flats,
                ["unknownVoxels"] = census.UnknownVoxels,
                ["floorQuads"] = census.FloorQuads,
                ["dryChasms"] = census.DryChasms,
                ["wetChasms"] = census.WetChasms,
                ["lavaChasms"] = census.LavaChasms,
                ["upperStoreys"] = census.UpperStoreys,
                ["maxStoreys"] = census.MaxStoreys,
                ["map2ZeroTexture"] = census.Map2ZeroTexture,
                ["clampedTextureIds"] = census.ClampedTextureIds,
                ["missingChasmTextures"] = census.MissingChasmTextures,
                ["missingPlatformTextures"] = census.MissingPlatformTextures,
                ["ceilingEmitted"] = census.CeilingEmitted,
                ["quads"] = census.Quads
            },
            ["scene"] = result.SceneIndex,
            ["node"] = result.NodeIndex,
            ["mesh"] = result.MeshIndex,
            ["triangles"] = result.Triangles,
            ["locks"] = level.MifLevel?.Locks.Count,
            ["triggers"] = level.MifLevel?.Triggers.Count,
            ["targets"] = level.MifLevel?.Targets.Count,
            ["undecodedChunks"] = Undecoded(level.MifLevel)
        };
        return new SceneNativeState(new SceneElementRef(SceneElementKind.Scene, result.SceneIndex), LevelKind,
            PayloadVersion, payload.ToJsonString());
    }

    /// <summary>The .INF row (the raw file as stored with full native detail).</summary>
    /// <param name="inf">The resolution.</param>
    /// <param name="detail">Whether raw bytes are retained.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Inf(ArenaSceneInf inf, ModelNativeDetail detail)
    {
        ArgumentNullException.ThrowIfNull(inf);
        var textures = inf.Textures;
        var parsed = inf.Inf;
        var payload = new JsonObject
        {
            ["requested"] = inf.RequestedName,
            ["companion"] = inf.File?.Identity,
            ["sha256"] = inf.File?.Sha256,
            ["length"] = inf.File?.Bytes.Length,
            ["encrypted"] = inf.Encrypted,
            ["cipherRule"] = ArenaSceneInf.CipherRule,
            ["resolved"] = inf.IsResolved,
            ["reason"] = inf.Reason,
            ["slots"] = new JsonArray(textures.Slots.Select(static slot => (JsonNode?)slot.Label).ToArray()),
            ["floors"] = parsed?.Floors.Count,
            ["walls"] = parsed?.Walls.Count,
            ["dryChasm"] = textures.DryChasmIndex,
            ["wetChasm"] = textures.WetChasmIndex,
            ["wetChasmIsFallback"] = textures.WetChasmIsFallback,
            ["lavaChasm"] = textures.LavaChasmIndex,
            ["levelUp"] = textures.LevelUpIndex,
            ["levelDown"] = textures.LevelDownIndex,
            ["boxCaps"] = Table(textures.BoxCap),
            ["boxSides"] = Table(textures.BoxSide),
            ["menus"] = Table(textures.Menu),
            ["flatsNoShow"] = parsed?.FlatsNoShow,
            ["flats"] = parsed is null
                ? null
                : new JsonArray(parsed.Flats.Select(static (flat, index) => (JsonNode?)new JsonObject
                {
                    ["index"] = index,
                    ["texture"] = flat.TextureName,
                    ["itemId"] = flat.ItemId,
                    ["properties"] = flat.Properties,
                    ["lightIntensity"] = flat.LightIntensity,
                    ["yOffset"] = flat.YOffset,
                    ["leadingDash"] = flat.LeadingDash
                }).ToArray()),
            ["sounds"] = parsed is null
                ? null
                : new JsonArray(parsed.Sounds.Select(static sound => (JsonNode?)new JsonObject
                {
                    ["id"] = sound.Id,
                    ["file"] = sound.FileName
                }).ToArray()),
            ["texts"] = parsed is null
                ? null
                : new JsonArray(parsed.Texts.Select(static text => (JsonNode?)new JsonObject
                {
                    ["id"] = text.Id,
                    ["hasText"] = text.Text is not null,
                    ["displayedOnce"] = text.DisplayedOnce,
                    ["keyId"] = text.KeyId,
                    ["hasRiddle"] = text.Riddle is not null
                }).ToArray())
        };
        if (inf.File is not { } file)
        {
            return new SceneNativeState(new SceneElementRef(SceneElementKind.Document), InfKind, PayloadVersion,
                payload.ToJsonString());
        }

        return Raw(InfKind, payload, file.Item.Reference, "inf", file.Bytes, detail, file.Identity);
    }

    /// <summary>The flats row: every MAP1 flat voxel of every level, with the @FLATS entry it names.</summary>
    /// <param name="levels">What the scene built for each level.</param>
    /// <param name="width">The map's width, for document positions.</param>
    /// <param name="count">The flat voxels listed.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Flats(IReadOnlyList<ArenaSceneLevelResult> levels, int width, out int count,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(levels);
        var rows = new JsonArray();
        foreach (var result in levels)
        {
            var planes = result.Level.Planes;
            var flats = result.Inf.Inf?.Flats;
            for (var row = 0; row < planes.Depth; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                for (var column = 0; column < planes.Width; column++)
                {
                    var voxel = ArenaLevelPlanes.At(planes.Map1, planes.Width, planes.Depth, column, row);
                    if (ArenaSceneAssembler.Classify(voxel) != ArenaVoxelKind.Flat)
                    {
                        continue;
                    }

                    var index = voxel & 0x00FF;
                    var flat = flats is not null && index < flats.Count ? flats[index] : null;
                    var at = ArenaSceneUnits.VoxelCenter(width, column, row);
                    rows.Add((JsonNode)new JsonObject
                    {
                        ["level"] = result.Level.Index,
                        ["column"] = column,
                        ["row"] = row,
                        ["voxel"] = voxel,
                        ["flatIndex"] = index,
                        ["texture"] = flat?.TextureName,
                        ["itemId"] = flat?.ItemId,
                        ["yOffset"] = flat?.YOffset,
                        ["documentPosition"] = new JsonArray(at.X, at.Y, at.Z)
                    });
                }
            }
        }

        count = rows.Count;
        return new SceneNativeState(new SceneElementRef(SceneElementKind.Document), FlatsKind, PayloadVersion,
            new JsonObject
            {
                ["rule"] = FlatIndexRule,
                ["note"] = "no flat is drawn: the voxel assembly counts flats and builds no billboard for them",
                ["flats"] = rows
            }.ToJsonString());
    }

    /// <summary>The markers row (see <see cref="MarkersKind" /> and <see cref="ArenaSceneMarkers" />).</summary>
    /// <param name="map">The parsed map.</param>
    /// <param name="levels">What the scene built for each level.</param>
    /// <param name="counts">The markers listed per kind.</param>
    /// <param name="cancellationToken">Cancels between levels.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Markers(ArenaMifFile map, IReadOnlyList<ArenaSceneLevelResult> levels,
        out IReadOnlyDictionary<string, int> counts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(levels);
        var (rows, perKind) = ArenaSceneMarkers.Build(map, levels, cancellationToken);
        counts = perKind;
        return new SceneNativeState(new SceneElementRef(SceneElementKind.Document), MarkersKind, PayloadVersion,
            new JsonObject
            {
                ["rule"] = "placements the game reads from the map and never draws; kept until Shared's SceneMarker " +
                           "(SA-L2)",
                ["note"] = ArenaSceneMarkers.Note,
                ["transitionRule"] = ArenaSceneMarkers.TransitionRule,
                ["kinds"] = new JsonArray(ArenaSceneMarkers.Kinds.Select(static kind => (JsonNode?)kind).ToArray()),
                ["markers"] = rows
            }.ToJsonString());
    }

    private static JsonArray Table(Func<int, int?> lookup)
    {
        var table = new JsonArray();
        for (var id = 0; id < ArenaInfVoxelTextures.DirectiveTableSize; id++)
        {
            table.Add((JsonNode?)lookup(id));
        }

        return table;
    }

    private static JsonArray? Undecoded(ArenaMifLevel? level)
    {
        if (level is null)
        {
            return null;
        }

        var rows = new JsonArray();
        foreach (var (tag, payload) in level.UndecodedChunks.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            rows.Add((JsonNode)new JsonObject
            {
                ["tag"] = tag,
                ["length"] = payload.Length,
                ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(payload))
            });
        }

        return rows;
    }

    private static SceneNativeState Raw(string kind, JsonObject payload, AssetReference reference, string element,
        byte[] bytes, ModelNativeDetail detail, string? identity = null)
    {
        var location = new SceneSourceLocation(identity ?? reference.ToString(), element, 0, bytes.Length, reference);
        return detail == ModelNativeDetail.Full
            ? new SceneNativeState(new SceneElementRef(SceneElementKind.Document), kind, PayloadVersion,
                payload.ToJsonString(), location, new ReadOnlyMemory<byte>(bytes))
            : new SceneNativeState(new SceneElementRef(SceneElementKind.Document), kind, PayloadVersion,
                payload.ToJsonString(), location);
    }
}
