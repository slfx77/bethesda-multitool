using System.Globalization;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     The source census of a Redguard map (cut-2 SCENE-3D plan, slice S2): every chunk of the RGM, walked by its own
///     declared lengths and identified by its header offset, and every row of the three placement chunks, identified by
///     its record offset; each classified once.
/// </summary>
/// <remarks>
///     Typed: the MPSO, MPOB and MPSF chunks (their counts tile them), the RAAN chunk when the animation table reads and
///     names an actor (its entries name the actor meshes, RG-3DC), and every row whose mesh, actor still or flat key is
///     placed. NativeOnly, with the row that keeps it: a row that is not placed (a nonmesh object, an actor without a
///     rest frame, an unresolved mesh or key), the RAHD object table (validated for tiling only), the lights and markers
///     (until SA-L1 and SA-L2), and every chunk the scene does not interpret (scripts, strings, ropes, mesh sizes,
///     navigation graphs, collision spheres, RAGR beyond its group 0, any unknown tag). Nothing is Dropped.
/// </remarks>
internal static class RedguardSceneCoverage
{
    /// <summary>The census evidence.</summary>
    public const string CensusEvidence =
        "every chunk of the RGM (4-byte ASCII tag, big-endian u32 length, then a bare END terminator) identified " +
        "chunk@<header offset>, plus every MPSO and MPOB row (66 bytes after a u32 count) and MPSF row (24 bytes) " +
        "identified by tag@<record offset>";

    private const int ReasonLimit = 3500;

    /// <summary>Builds the census and its classifications.</summary>
    /// <param name="reference">The map occurrence.</param>
    /// <param name="source">The prepared map.</param>
    /// <param name="statics">Per MPSO row, its mesh resolution.</param>
    /// <param name="objects">Per MPOB row, its mesh resolution, or null for a row that names no mesh.</param>
    /// <param name="flats">Per MPSF row, its key resolution.</param>
    /// <param name="cancellationToken">Cancels the census.</param>
    /// <returns>The coverage.</returns>
    public static ModelSourceCoverage Build(AssetReference reference, RedguardSceneSource source,
        IReadOnlyList<RedguardSceneMesh> statics, IReadOnlyList<RedguardSceneMesh?> objects,
        IReadOnlyList<RedguardSceneFlat> flats, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(statics);
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(flats);
        var elements = new List<ModelSourceElement>();
        var rows = new List<ModelSourceClassification>();
        foreach (var chunk in source.Chunks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var identity = string.Create(CultureInfo.InvariantCulture, $"chunk@{chunk.Offset - 8}");
            elements.Add(new ModelSourceElement(identity, chunk.Tag));
            var typedAnimation = chunk.Tag == "RAAN" && source.Animations is { IsRefused: false, Objects.Count: > 0 };
            rows.Add(chunk.Tag is "MPSO" or "MPOB" or "MPSF" || typedAnimation
                ? new ModelSourceClassification(identity, ModelSourceCoverageKind.Typed)
                : new ModelSourceClassification(identity, ModelSourceCoverageKind.NativeOnly, ChunkReason(chunk.Tag)));
            switch (chunk.Tag)
            {
                case "MPSO":
                    for (var k = 0; k < source.Statics.Count; k++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var mesh = statics[k];
                        Row(elements, rows, "mpso", chunk.Offset + 4 + 66 * k, "MPSO row", mesh.IsResolved,
                            mesh.Reason + "; kept in " + RedguardSceneNativeState.StaticsKind);
                    }

                    break;
                case "MPOB":
                    for (var k = 0; k < source.Objects.Count; k++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var mesh = objects[k];
                        string reason;
                        if (mesh is not null)
                        {
                            reason = mesh.Reason + "; kept in " + RedguardSceneNativeState.ObjectsKind;
                        }
                        else if (source.ObjectActors[k] is { RestFrameReason: { } why })
                        {
                            reason = "an actor row with no rest frame (" + why + "): kept in " +
                                     RedguardSceneNativeState.ObjectsKind;
                        }
                        else
                        {
                            reason = string.Create(CultureInfo.InvariantCulture,
                                $"a row of type {source.Objects[k].Type} that names no mesh (a marker, emitter, " +
                                $"light or world entry): kept in {RedguardSceneNativeState.ObjectsKind} until SA-L2");
                        }

                        Row(elements, rows, "mpob", chunk.Offset + 4 + 66 * k, "MPOB row", mesh is { IsResolved: true },
                            reason);
                    }

                    break;
                case "MPSF":
                    for (var k = 0; k < source.Flats.Count; k++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var flat = flats[k];
                        Row(elements, rows, "mpsf", chunk.Offset + 4 + 24 * k, "MPSF row", flat.IsResolved,
                            flat.Reason + "; kept in " + RedguardSceneNativeState.FlatsKind);
                    }

                    break;
            }
        }

        return new ModelSourceCoverage(reference, CensusEvidence, elements, rows, cancellationToken);
    }

    /// <summary>Why a chunk the scene does not type is native only.</summary>
    /// <param name="tag">The chunk's tag.</param>
    /// <returns>The reason.</returns>
    public static string ChunkReason(string tag)
    {
        ArgumentNullException.ThrowIfNull(tag);
        return tag switch
        {
            "RAHD" => "the script object table, validated for record tiling only (not a typed script projection): kept in " +
                      RedguardSceneNativeState.MapKind + " (raw bytes with full native detail)",
            "MPSL" => "lights: kept in " + RedguardSceneNativeState.LightsKind + " until Shared's SceneLight (SA-L1)",
            "MPMK" => "markers: kept in " + RedguardSceneNativeState.MarkersKind + " until Shared's SceneMarker (SA-L2)",
            "MPRP" => "ropes and chains are not drawn: kept in " + RedguardSceneNativeState.MapKind + " (raw bytes)",
            "RAVC" => "collision spheres anchored at model vertices (anchor model not established): kept in " +
                      RedguardSceneNativeState.MapKind + "; the scene.collision layer is empty",
            "RAGR" => "each animated object's group 0 is read for its rest frame (RG-3DC R8); every other entry kept in " +
                      RedguardSceneNativeState.MapKind + " (raw bytes), reported Degraded",
            "RAAN" => "the animation meshes: read with the animation table, which names no actor here (or does not " +
                      "read); kept in " + RedguardSceneNativeState.MapKind + " (raw bytes)",
            "WDNM" => "AI navigation graphs: kept in " + RedguardSceneNativeState.MapKind + " (raw bytes)",
            "MPSZ" => "mesh bounding sizes: kept in " + RedguardSceneNativeState.MapKind + " (raw bytes)",
            _ => "not interpreted by the scene (" + tag + "): kept in " + RedguardSceneNativeState.MapKind +
                 " (raw bytes with full native detail)"
        };
    }

    private static void Row(List<ModelSourceElement> elements, List<ModelSourceClassification> rows, string prefix,
        int offset, string kind, bool placed, string reason)
    {
        var identity = string.Create(CultureInfo.InvariantCulture, $"{prefix}@{offset}");
        elements.Add(new ModelSourceElement(identity, kind));
        rows.Add(placed
            ? new ModelSourceClassification(identity, ModelSourceCoverageKind.Typed)
            : new ModelSourceClassification(identity, ModelSourceCoverageKind.NativeOnly,
                reason.Length > ReasonLimit ? reason[..ReasonLimit] : reason));
    }
}
