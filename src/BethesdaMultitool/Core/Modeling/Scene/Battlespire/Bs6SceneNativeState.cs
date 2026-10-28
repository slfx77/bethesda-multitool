using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Battlespire;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     The scene's own native rows (cut-2 SCENE-3D plan, slice S1), each targeting the document, beside the placed meshes'
///     and sprites' rows the scene keeps once per distinct document: the level facts and chunk table, every placement,
///     every flat, every marker (a FLAD GAME.EXE never draws), every light (the native form until Shared's SceneLight,
///     SA-L1), the mesh resolutions and, on a lit read only (the world view), the lighting.
/// </summary>
internal static class Bs6SceneNativeState
{
    /// <summary>The level row: facts, the mesh list and the whole chunk table (raw bytes with full native detail).</summary>
    public const string LevelKind = "bmt.battlespire.bs6.level";

    /// <summary>The placements row: every OBJD with its fields, outcome and identity.</summary>
    public const string PlacementsKind = "bmt.battlespire.bs6.placements";

    /// <summary>
    ///     The flats row: every FLAD with its fields, outcome and identity, the object type GAME.EXE gives it (0x21 drawn,
    ///     0x22 a marker) with the marker's kind, and for a drawn flat what other game states do to it (<c>stateNote</c>).
    /// </summary>
    public const string FlatsKind = "bmt.battlespire.bs6.flats";

    /// <summary>
    ///     The markers row: every FLAD GAME.EXE turns into a marker (object type 0x22) and never draws, with its kind (the
    ///     name of the loader test it matched), FILN and position, for a viewer that shows them as map markers, and the
    ///     nine tests themselves (<see cref="Bs6FlatRules.MarkerRules" />).
    /// </summary>
    public const string MarkersKind = "bmt.battlespire.bs6.markers";

    /// <summary>The lights row: every LITD's id, position, brightness and radius.</summary>
    public const string LightsKind = "bmt.battlespire.bs6.lights";

    /// <summary>The meshes row: every distinct LFIL name a placement uses, how it resolved, and where its rows went.</summary>
    public const string MeshesKind = "bmt.battlespire.bs6.meshes";

    /// <summary>
    ///     The lighting row of a lit read (the world view only, <see cref="Bs6SceneLighting" />): the ambient and where it
    ///     came from, the rules, the point lights (their rule, what is assumed, the centroid sample and how many lights the
    ///     faces register), the planes and drawn flats per row with the point lights and without them, the variants and
    ///     the image rows they bind, the textures that inherit a ramp, the documents drawn as read and what is not applied.
    /// </summary>
    public const string LightingKind = "bmt.battlespire.bs6.lighting";

    /// <summary>The payload version of every row.</summary>
    public const int PayloadVersion = 1;

    /// <summary>The level row.</summary>
    /// <param name="level">The parsed level.</param>
    /// <param name="reference">The level occurrence.</param>
    /// <param name="detail">Whether raw bytes are retained.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Level(Bs6SceneLevel level, AssetReference reference, ModelNativeDetail detail)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(reference);
        var file = level.File;
        var chunks = new JsonArray();
        foreach (var chunk in level.Chunks)
        {
            chunks.Add((JsonNode)new JsonArray(chunk.Offset, chunk.Kind, chunk.Length, chunk.Depth, chunk.Parent));
        }

        var payload = new JsonObject
        {
            ["name"] = level.Name,
            ["length"] = level.Bytes.Length,
            ["sha256"] = level.Sha256,
            ["meshNames"] = new JsonArray(file.MeshNames.Select(static name => (JsonNode?)name).ToArray()),
            ["radius"] = file.Radius,
            ["center"] = Vector(file.Center),
            ["boundingBox"] = file.BoundingBox is { } box ? new JsonArray(Vector(box.Min), Vector(box.Max)) : null,
            ["water"] = file.Water,
            ["bits"] = file.Bits,
            ["textureDirectory"] = file.TextureDirectory,
            ["views"] = file.ViewCount,
            ["snapGrids"] = file.SnapCount,
            ["placementRule"] = Bs6SceneUnits.PlacementRuleId,
            ["placementEvidence"] = Bs6SceneUnits.PlacementEvidence,
            ["chunkColumns"] = new JsonArray("offset", "kind", "length", "depth", "parent"),
            ["chunks"] = chunks
        };
        var location = new SceneSourceLocation(reference.ToString(), "level", 0, level.Bytes.Length, reference);
        if (detail != ModelNativeDetail.Full)
        {
            return new SceneNativeState(new SceneElementRef(SceneElementKind.Document), LevelKind, PayloadVersion,
                payload.ToJsonString(), location);
        }

        return new SceneNativeState(new SceneElementRef(SceneElementKind.Document), LevelKind, PayloadVersion,
            payload.ToJsonString(), location, new ReadOnlyMemory<byte>(level.Bytes));
    }

    /// <summary>The placements row.</summary>
    /// <param name="level">The parsed level.</param>
    /// <param name="objectMeshes">Per OBJD, its mesh resolution, or null when its IDFI is out of range.</param>
    /// <param name="placementNames">
    ///     Whether the read named its OBJDs for palette light records (<see cref="Bs6SceneComposition.PlacementIdentity" />).
    /// </param>
    /// <returns>The row.</returns>
    public static SceneNativeState Placements(Bs6SceneLevel level, IReadOnlyList<Bs6SceneMesh?> objectMeshes,
        bool placementNames = false)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(objectMeshes);
        var file = level.File;
        var rows = new JsonArray();
        for (var k = 0; k < file.Objects.Count; k++)
        {
            var placed = file.Objects[k];
            var mesh = objectMeshes[k];
            var inRange = placed.MeshIndex >= 0 && placed.MeshIndex < file.MeshNames.Count;
            rows.Add((JsonNode)new JsonObject
            {
                ["ordinal"] = k,
                ["chunk"] = level.Chunks[level.ObjectChunks[k]].Offset,
                ["idnb"] = placed.Id,
                ["idfi"] = placed.MeshIndex,
                ["mesh"] = inRange ? file.MeshNames[placed.MeshIndex] : null,
                ["posi"] = Vector(placed.Position),
                ["angs"] = Vector(placed.Angles),
                ["sele"] = placed.Selected,
                ["identity"] = mesh is { IsResolved: true }
                    ? Bs6SceneComposition.PlacementIdentity(k, placementNames)
                    : null,
                ["reason"] = !inRange
                    ? "IDFI indexes outside the level's mesh list"
                    : mesh is { IsResolved: true } ? null : mesh?.Reason
            });
        }

        return Row(PlacementsKind, new JsonObject { ["placements"] = rows });
    }

    /// <summary>The flats row.</summary>
    /// <param name="level">The parsed level.</param>
    /// <param name="flatSprites">Per FLAD, its sprite resolution, or null when it names no sprite or is a marker.</param>
    /// <param name="flatMarkers">Per FLAD, the marker test it matched, or null for a FLAD GAME.EXE draws.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Flats(Bs6SceneLevel level, IReadOnlyList<Bs6SceneSprite?> flatSprites,
        IReadOnlyList<Bs6FlatMarkerRule?> flatMarkers)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(flatSprites);
        ArgumentNullException.ThrowIfNull(flatMarkers);
        var file = level.File;
        var rows = new JsonArray();
        for (var k = 0; k < file.Flats.Count; k++)
        {
            var flat = file.Flats[k];
            var sprite = flatSprites[k];
            var marker = flatMarkers[k];
            rows.Add((JsonNode)new JsonObject
            {
                ["ordinal"] = k,
                ["chunk"] = level.Chunks[level.FlatChunks[k]].Offset,
                ["idnb"] = flat.Id,
                ["sprite"] = flat.FileName,
                ["posi"] = Vector(flat.Position),
                ["scal"] = flat.Scale,
                ["objectType"] = marker is null ? Bs6FlatRules.FlatObjectType : Bs6FlatRules.MarkerObjectType,
                ["marker"] = marker?.Name,
                ["stateNote"] = marker is null ? Bs6FlatRules.StateNoteOf(flat.FileName) : null,
                ["identity"] = sprite is { IsResolved: true } ? Bs6SceneComposition.FlatIdentity(k) : null,
                ["reason"] = FlatReason(marker, sprite)
            });
        }

        return Row(FlatsKind, new JsonObject
        {
            ["sizeRuleId"] = Bs6SceneSprites.SizeRuleId,
            ["sizeRule"] = Bs6SceneSprites.SizeRule,
            ["flats"] = rows
        });
    }

    /// <summary>Why a FLAD carries no drawn sprite: a marker, no sprite name, or an unresolved sprite.</summary>
    /// <param name="marker">The marker test the FLAD matched, or null for a FLAD GAME.EXE draws.</param>
    /// <param name="sprite">The FLAD's sprite resolution, or null when it names no sprite or is a marker.</param>
    /// <returns>The reason, or null for a drawn, resolved sprite.</returns>
    private static string? FlatReason(Bs6FlatMarkerRule? marker, Bs6SceneSprite? sprite)
    {
        if (marker is not null)
        {
            return Bs6FlatRules.MarkerReason;
        }

        if (sprite is null)
        {
            return "the flat names no sprite";
        }

        return sprite.IsResolved ? null : sprite.Reason;
    }

    /// <summary>The markers row (see <see cref="MarkersKind" />).</summary>
    /// <param name="level">The parsed level.</param>
    /// <param name="flatMarkers">Per FLAD, the marker test it matched, or null for a FLAD GAME.EXE draws.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Markers(Bs6SceneLevel level, IReadOnlyList<Bs6FlatMarkerRule?> flatMarkers)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(flatMarkers);
        var file = level.File;
        var rows = new JsonArray();
        for (var k = 0; k < file.Flats.Count; k++)
        {
            if (flatMarkers[k] is not { } marker)
            {
                continue;
            }

            var flat = file.Flats[k];
            rows.Add((JsonNode)new JsonObject
            {
                ["flat"] = k,
                ["chunk"] = level.Chunks[level.FlatChunks[k]].Offset,
                ["idnb"] = flat.Id,
                ["kind"] = marker.Name,
                ["sprite"] = flat.FileName,
                ["posi"] = Vector(flat.Position),
                ["scal"] = flat.Scale
            });
        }

        var tests = new JsonArray();
        foreach (var rule in Bs6FlatRules.MarkerRules)
        {
            tests.Add((JsonNode)new JsonObject
            {
                ["kind"] = rule.Name,
                ["comparedLength"] = rule.Length,
                ["evidence"] = rule.Evidence
            });
        }

        return Row(MarkersKind, new JsonObject
        {
            ["objectType"] = Bs6FlatRules.MarkerObjectType,
            ["rule"] = Bs6FlatRules.MarkerReason,
            ["note"] = "POSI is in world units, Y down, like a placement's; the kind is the name of the loader test " +
                       "matched, not a decoded meaning",
            ["tests"] = tests,
            ["markers"] = rows
        });
    }

    /// <summary>The lights row: the native form of every LITD until Shared's SceneLight (SA-L1).</summary>
    /// <param name="level">The parsed level.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Lights(Bs6SceneLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var file = level.File;
        var rows = new JsonArray();
        for (var k = 0; k < file.Lights.Count; k++)
        {
            var light = file.Lights[k];
            rows.Add((JsonNode)new JsonObject
            {
                ["ordinal"] = k,
                ["chunk"] = level.Chunks[level.LightChunks[k]].Offset,
                ["idnb"] = light.Id,
                ["posi"] = Vector(light.Position),
                ["brightness"] = light.Brightness,
                ["radius"] = light.Radius
            });
        }

        return Row(LightsKind, new JsonObject
        {
            ["note"] = "lights stay native until Shared's SceneLight (SA-L1); POSI is in world units, Y down, like a placement's",
            ["lights"] = rows
        });
    }

    /// <summary>The meshes row, from the rows the reader built per distinct mesh.</summary>
    /// <param name="meshes">One object per distinct mesh name.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Meshes(JsonArray meshes)
    {
        ArgumentNullException.ThrowIfNull(meshes);
        return Row(MeshesKind, new JsonObject { ["meshes"] = meshes });
    }

    /// <summary>The lighting row (see <see cref="LightingKind" />), from the payload the lighting built.</summary>
    /// <param name="payload">The payload.</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Lighting(JsonObject payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        return Row(LightingKind, payload);
    }

    /// <summary>A placed document's native row re-targeted into the scene through a placement's map.</summary>
    /// <param name="state">The document's row.</param>
    /// <param name="target">The row's target in the scene.</param>
    /// <returns>The re-targeted row (raw bytes copied when retained).</returns>
    public static SceneNativeState Retarget(SceneNativeState state, SceneElementRef target)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(target);
        if (!state.HasRawContent)
        {
            return new SceneNativeState(target, state.Kind, state.Version, state.PayloadJson, state.SourceLocation);
        }

        return new SceneNativeState(target, state.Kind, state.Version, state.PayloadJson, state.SourceLocation,
            new ReadOnlyMemory<byte>(state.CopyRawContent()));
    }

    private static SceneNativeState Row(string kind, JsonObject payload)
    {
        return new SceneNativeState(new SceneElementRef(SceneElementKind.Document), kind, PayloadVersion,
            payload.ToJsonString());
    }

    private static JsonArray Vector(Bs6Vector vector)
    {
        return new JsonArray(vector.X, vector.Y, vector.Z);
    }
}
