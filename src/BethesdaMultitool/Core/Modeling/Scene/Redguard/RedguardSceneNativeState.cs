using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Redguard;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     The Redguard scene's own native rows (cut-2 SCENE-3D plan, slice S2), each targeting the document, beside the
///     placed documents' rows the scene keeps once per distinct document: the map facts, chunk table and companion
///     outcomes; every static, object and flat row with its outcome and identity; the lights and markers (their native
///     form until Shared's SceneLight and SceneMarker, SA-L1 and SA-L2); and the mesh resolutions.
/// </summary>
/// <remarks>
///     Row lists are written in parts of at most <see cref="RowsPerPart" /> records, each part its own row with
///     <c>part</c> and <c>first</c>, so a map far past the retail sizes still fits the per-row payload bound.
/// </remarks>
internal static class RedguardSceneNativeState
{
    /// <summary>The map row: facts, the chunk table and the companion outcomes (raw bytes with full native detail).</summary>
    public const string MapKind = "bmt.redguard.rgm.map";

    /// <summary>The statics rows: every MPSO row with its fields, outcome and identity.</summary>
    public const string StaticsKind = "bmt.redguard.rgm.statics";

    /// <summary>The objects rows: every MPOB row with its fields, outcome and identity.</summary>
    public const string ObjectsKind = "bmt.redguard.rgm.objects";

    /// <summary>The flats rows: every MPSF row with its fields, outcome and identity.</summary>
    public const string FlatsKind = "bmt.redguard.rgm.flats";

    /// <summary>The lights rows: every MPSL chunk's decoded lights (SA-L1).</summary>
    public const string LightsKind = "bmt.redguard.rgm.lights";

    /// <summary>The markers rows: every MPMK chunk's decoded markers (SA-L2).</summary>
    public const string MarkersKind = "bmt.redguard.rgm.markers";

    /// <summary>The meshes rows: every distinct mesh name a static or object requests, how it resolved, and its segment.</summary>
    public const string MeshesKind = "bmt.redguard.rgm.meshes";

    /// <summary>The payload version of every row.</summary>
    public const int PayloadVersion = 1;

    /// <summary>The most records one row part holds.</summary>
    public const int RowsPerPart = 1024;

    /// <summary>The map row.</summary>
    /// <param name="source">The prepared map.</param>
    /// <param name="reference">The map occurrence.</param>
    /// <param name="detail">Whether raw bytes are retained.</param>
    /// <param name="companions">The companion outcomes (registry, ROB, terrain, palette candidates).</param>
    /// <returns>The row.</returns>
    public static SceneNativeState Map(RedguardSceneSource source, AssetReference reference, ModelNativeDetail detail,
        JsonObject companions)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(companions);
        var chunks = new JsonArray();
        foreach (var chunk in source.Chunks)
        {
            chunks.Add((JsonNode)new JsonArray(chunk.Offset, chunk.Tag, chunk.Length,
                Convert.ToHexStringLower(SHA256.HashData(source.Bytes.Span.Slice(chunk.Offset, chunk.Length)))));
        }

        var payload = new JsonObject
        {
            ["name"] = source.Name,
            ["length"] = source.Bytes.Length,
            ["sha256"] = source.Sha256,
            ["statics"] = source.Statics.Count,
            ["objects"] = source.Objects.Count,
            ["flats"] = source.Flats.Count,
            ["meshRequests"] = new JsonArray(source.MeshNames.Select(static name => (JsonNode?)name).ToArray()),
            ["actorMeshRequests"] =
                new JsonArray(source.ActorMeshNames.Select(static name => (JsonNode?)name).ToArray()),
            ["animations"] = new JsonObject
            {
                ["refused"] = source.Animations.Reason,
                ["animatedObjects"] = source.Animations.Objects.Count,
                ["actorRows"] = source.ObjectActors.Count(static actor => actor is not null),
                ["restFrameRows"] = source.ActorPlacementCount,
                ["rule"] = "RG-3DC R8: RAGR group 0's first kind-0 entry through RAAN's flat frame table (0x9225D, " +
                           "0x1A0D7, 0x1A434); a row naming no mesh whose object owns RAAN entries draws that frame"
            },
            ["placementRule"] = RedguardSceneUnits.PlacementRuleId,
            ["placementEvidence"] = RedguardSceneUnits.PlacementEvidence,
            ["frameRule"] = RedguardSceneUnits.FrameRuleId,
            ["frameEvidence"] = RedguardSceneUnits.FrameEvidence,
            ["chunkColumns"] = new JsonArray("offset", "tag", "length", "sha256"),
            ["chunks"] = chunks,
            ["companions"] = companions
        };
        var location = new SceneSourceLocation(reference.ToString(), "map", 0, source.Bytes.Length, reference);
        return detail == ModelNativeDetail.Full
            ? new SceneNativeState(Document, MapKind, PayloadVersion, payload.ToJsonString(), location, source.Bytes)
            : new SceneNativeState(Document, MapKind, PayloadVersion, payload.ToJsonString(), location);
    }

    /// <summary>The statics rows.</summary>
    /// <param name="source">The prepared map.</param>
    /// <param name="meshes">Per MPSO row, its mesh resolution.</param>
    /// <returns>The rows, in parts.</returns>
    public static IEnumerable<SceneNativeState> Statics(RedguardSceneSource source,
        IReadOnlyList<RedguardSceneMesh> meshes)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(meshes);
        var offset = RowOffset(source, "MPSO");
        return Parts(StaticsKind, source.Statics.Count, k =>
        {
            var row = source.Statics[k];
            var mesh = meshes[k];
            return new JsonObject
            {
                ["ordinal"] = k,
                ["offset"] = offset + 66 * k,
                ["mesh"] = row.MeshName,
                ["position"] = Vector(row.Position),
                ["matrix"] = new JsonArray(row.Rotation.Select(static value => (JsonNode?)value).ToArray()),
                ["identity"] = mesh.IsResolved ? RedguardSceneComposition.StaticIdentity(k) : null,
                ["reason"] = mesh.IsResolved ? null : mesh.Reason
            };
        });
    }

    /// <summary>The objects rows (an actor row adds its rest frame, or why it has none).</summary>
    /// <param name="source">The prepared map.</param>
    /// <param name="meshes">Per MPOB row, its mesh resolution (an actor row's still), or null for a row that draws nothing.</param>
    /// <returns>The rows, in parts.</returns>
    public static IEnumerable<SceneNativeState> Objects(RedguardSceneSource source,
        IReadOnlyList<RedguardSceneMesh?> meshes)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(meshes);
        var offset = RowOffset(source, "MPOB");
        return Parts(ObjectsKind, source.Objects.Count, k =>
        {
            var row = source.Objects[k];
            var mesh = meshes[k];
            var actor = source.ObjectActors[k];
            var rest = source.ObjectRestFrames[k];
            string? rowReason;
            if (mesh is not null)
            {
                rowReason = mesh.IsResolved ? null : mesh.Reason;
            }
            else if (actor is { RestFrameReason: { } why })
            {
                rowReason = "an actor row with no rest frame: " + why;
            }
            else
            {
                rowReason = "the row names no mesh (a marker, emitter, light or world entry): kept native until SA-L2";
            }

            var payload = new JsonObject
            {
                ["ordinal"] = k,
                ["offset"] = offset + 66 * k,
                ["type"] = row.Type,
                ["object"] = row.ObjectName,
                ["mesh"] = row.MeshName,
                ["stem"] = row.MeshStem,
                ["hasMesh"] = row.HasMesh,
                ["position"] = Vector(row.Position),
                ["angles"] = Vector(row.Rotation),
                ["slot"] = row.MeshSlot,
                ["world"] = row.WorldIndex,
                ["lightRadius"] = row.LightRadius,
                ["identity"] = mesh is { IsResolved: true } ? RedguardSceneComposition.ObjectIdentity(k) : null,
                ["reason"] = rowReason
            };
            if (rest is not null)
            {
                payload["restFrame"] = new JsonObject
                {
                    ["meshEntry"] = rest.MeshEntry,
                    ["stem"] = rest.Stem,
                    ["frame"] = rest.Frame,
                    ["flatIndex"] = rest.FlatIndex
                };
            }
            else if (actor is { RestFrameReason: { } reason })
            {
                payload["restFrameReason"] = reason;
            }

            return payload;
        });
    }

    /// <summary>The flats rows.</summary>
    /// <param name="source">The prepared map.</param>
    /// <param name="flats">Per MPSF row, its key resolution.</param>
    /// <returns>The rows, in parts.</returns>
    public static IEnumerable<SceneNativeState> Flats(RedguardSceneSource source, IReadOnlyList<RedguardSceneFlat> flats)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(flats);
        var offset = RowOffset(source, "MPSF");
        return Parts(FlatsKind, source.Flats.Count, k =>
        {
            var row = source.Flats[k];
            var flat = flats[k];
            return new JsonObject
            {
                ["ordinal"] = k,
                ["offset"] = offset + 24 * k,
                ["position"] = Vector(row.Position),
                ["archive"] = row.TextureArchive,
                ["record"] = row.TextureRecord,
                ["identity"] = flat.IsResolved ? RedguardSceneComposition.FlatIdentity(k) : null,
                ["reason"] = flat.IsResolved ? null : flat.Reason
            };
        });
    }

    /// <summary>The lights rows: every MPSL chunk, decoded when it tiles, else kept raw in the map row with the reason.</summary>
    /// <param name="source">The prepared map.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <param name="lights">The number of decoded lights.</param>
    /// <returns>The rows.</returns>
    public static IReadOnlyList<SceneNativeState> Lights(RedguardSceneSource source, CancellationToken token,
        out int lights)
    {
        ArgumentNullException.ThrowIfNull(source);
        lights = 0;
        var rows = new List<SceneNativeState>();
        foreach (var chunk in source.Chunks.Where(static candidate => candidate.Tag == "MPSL"))
        {
            var decoded = RedguardSceneNativeRecords.Lights(source.Bytes.Span.Slice(chunk.Offset, chunk.Length), token,
                out var reason);
            var list = new JsonArray();
            foreach (var light in decoded ?? Array.Empty<RedguardRgmLight>())
            {
                list.Add((JsonNode)new JsonObject
                {
                    ["index"] = light.Index,
                    ["world"] = light.WorldIndex,
                    ["position"] = Vector(light.Position),
                    ["radius"] = light.Radius,
                    ["kindA"] = light.KindAValue,
                    ["rgb"] = new JsonArray(light.Red, light.Green, light.Blue)
                });
            }

            lights += decoded?.Count ?? 0;
            rows.Add(Row(LightsKind, new JsonObject
            {
                ["chunk"] = chunk.Offset,
                ["decoded"] = decoded is not null,
                ["reason"] = reason,
                ["note"] = "lights stay native until Shared's SceneLight (SA-L1); positions are world units, Y down",
                ["lights"] = list
            }));
        }

        return rows;
    }

    /// <summary>The markers rows: every MPMK chunk, decoded when it tiles, else kept raw in the map row with the reason.</summary>
    /// <param name="source">The prepared map.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <param name="markers">The number of decoded markers.</param>
    /// <returns>The rows.</returns>
    public static IReadOnlyList<SceneNativeState> Markers(RedguardSceneSource source, CancellationToken token,
        out int markers)
    {
        ArgumentNullException.ThrowIfNull(source);
        markers = 0;
        var rows = new List<SceneNativeState>();
        foreach (var chunk in source.Chunks.Where(static candidate => candidate.Tag == "MPMK"))
        {
            var decoded = RedguardSceneNativeRecords.Markers(source.Bytes.Span.Slice(chunk.Offset, chunk.Length), token,
                out var reason);
            var list = new JsonArray();
            foreach (var marker in decoded ?? Array.Empty<RedguardRgmMarker>())
            {
                list.Add((JsonNode)new JsonObject
                {
                    ["index"] = marker.Index,
                    ["position"] = Vector(marker.Position),
                    ["used"] = marker.IsUsed
                });
            }

            markers += decoded?.Count ?? 0;
            rows.Add(Row(MarkersKind, new JsonObject
            {
                ["chunk"] = chunk.Offset,
                ["decoded"] = decoded is not null,
                ["reason"] = reason,
                ["note"] = "markers stay native until Shared's SceneMarker (SA-L2); WORLD.INI's start_marker indexes them",
                ["markers"] = list
            }));
        }

        return rows;
    }

    /// <summary>The meshes rows, from the objects the reader built per distinct mesh name.</summary>
    /// <param name="meshes">One object per distinct mesh name.</param>
    /// <returns>The rows, in parts.</returns>
    public static IEnumerable<SceneNativeState> Meshes(IReadOnlyList<JsonObject> meshes)
    {
        ArgumentNullException.ThrowIfNull(meshes);
        return Parts(MeshesKind, meshes.Count, k => meshes[k]);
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

    /// <summary>The document target every scene row has.</summary>
    private static SceneElementRef Document => new(SceneElementKind.Document);

    private static IEnumerable<SceneNativeState> Parts(string kind, int count, Func<int, JsonObject> row)
    {
        var parts = new List<SceneNativeState>();
        for (var first = 0; first < count; first += RowsPerPart)
        {
            var rows = new JsonArray();
            for (var k = first; k < Math.Min(count, first + RowsPerPart); k++)
            {
                rows.Add((JsonNode)row(k));
            }

            parts.Add(Row(kind, new JsonObject
            {
                ["part"] = first / RowsPerPart,
                ["first"] = first,
                ["count"] = count,
                ["rows"] = rows
            }));
        }

        return parts;
    }

    private static int RowOffset(RedguardSceneSource source, string tag)
    {
        foreach (var chunk in source.Chunks)
        {
            if (chunk.Tag == tag)
            {
                return chunk.Offset + 4;
            }
        }

        return 0;
    }

    private static SceneNativeState Row(string kind, JsonObject payload)
    {
        return new SceneNativeState(Document, kind, PayloadVersion, payload.ToJsonString());
    }

    private static JsonArray Vector(RedguardRgmVector vector)
    {
        return new JsonArray(vector.X, vector.Y, vector.Z);
    }
}
