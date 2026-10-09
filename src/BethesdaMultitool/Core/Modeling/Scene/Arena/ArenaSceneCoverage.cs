using System.Globalization;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>
///     The source census of an Arena map or wilderness chunk (cut-2 SCENE-3D plan, slice S5): every chunk the map's
///     structure walk finds, identified by its header offset (<c>TAG@offset</c>), or an RMD's planes and any bytes after its
///     stream; each classified once.
/// </summary>
/// <remarks>
///     Typed: MHDR (dimensions and the starting level shape the document), each LEVL (a scene), FLOR, MAP1 and MAP2 (the
///     voxel faces, and from FLOR and MAP1 the flats; MAP1's undocumented voxels are native rows) and INFO (which .INF
///     textures the level and names its flats), and an RMD's planes. NativeOnly, with the row that keeps it: NAME and NUMF (the level row), LOCK, TRIG and TARG (the markers
///     row, until SA-L2), the undecoded FLAT, INNS, LOOT and STOR (raw in the map row), and an RMD's trailing bytes (the
///     chunk row). Nothing is Dropped.
/// </remarks>
internal static class ArenaSceneCoverage
{
    /// <summary>The MIF census evidence.</summary>
    public const string MifEvidence =
        "every chunk of the MIF (4-byte tag, u16 size): MHDR, each LEVL header and each chunk of its level, walked as the " +
        "map parser walks them, identified TAG@<header offset>";

    /// <summary>The RMD census evidence.</summary>
    public const string RmdEvidence =
        "the RMD's three planes (the length word and RLE packets, or the raw 24,576 bytes) as rmd@0, and any bytes after " +
        "the stream as trailing@<offset>";

    /// <summary>The census of a map.</summary>
    /// <param name="reference">The map occurrence.</param>
    /// <param name="source">The prepared map.</param>
    /// <param name="cancellationToken">Cancels the census.</param>
    /// <returns>The coverage.</returns>
    public static ModelSourceCoverage BuildMif(AssetReference reference, ArenaMifSceneSource source,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(source);
        var elements = new List<ModelSourceElement>(source.Chunks.Count);
        var rows = new List<ModelSourceClassification>(source.Chunks.Count);
        foreach (var chunk in source.Chunks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var identity = string.Create(CultureInfo.InvariantCulture, $"{chunk.Tag}@{chunk.Offset}");
            elements.Add(new ModelSourceElement(identity, chunk.Tag));
            rows.Add(Reason(chunk.Tag) is { } reason
                ? new ModelSourceClassification(identity, ModelSourceCoverageKind.NativeOnly, reason)
                : new ModelSourceClassification(identity, ModelSourceCoverageKind.Typed));
        }

        return new ModelSourceCoverage(reference, MifEvidence, elements, rows, cancellationToken);
    }

    /// <summary>The census of a wilderness chunk.</summary>
    /// <param name="reference">The chunk occurrence.</param>
    /// <param name="source">The prepared chunk.</param>
    /// <param name="cancellationToken">Cancels the census.</param>
    /// <returns>The coverage.</returns>
    public static ModelSourceCoverage BuildRmd(AssetReference reference, ArenaRmdSceneSource source,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(source);
        var elements = new List<ModelSourceElement> { new("rmd@0", "RMD planes") };
        var rows = new List<ModelSourceClassification> { new("rmd@0", ModelSourceCoverageKind.Typed) };
        if (source.TrailingBytes > 0)
        {
            var identity = string.Create(CultureInfo.InvariantCulture, $"trailing@{source.StreamBytes}");
            elements.Add(new ModelSourceElement(identity, "trailing bytes"));
            rows.Add(new ModelSourceClassification(identity, ModelSourceCoverageKind.NativeOnly,
                "bytes after the RLE stream, which the game does not read: kept in " + ArenaSceneNativeState.ChunkKind +
                " (raw bytes with full native detail)"));
        }

        return new ModelSourceCoverage(reference, RmdEvidence, elements, rows, cancellationToken);
    }

    /// <summary>Why a chunk the scene does not type is native only, or null for a typed chunk.</summary>
    /// <param name="tag">The chunk's tag.</param>
    /// <returns>The reason, or null.</returns>
    public static string? Reason(string tag)
    {
        ArgumentNullException.ThrowIfNull(tag);
        return tag switch
        {
            "MHDR" or "LEVL" or "FLOR" or "MAP1" or "MAP2" or "INFO" => null,
            "NAME" or "NUMF" => "kept in " + ArenaSceneNativeState.LevelKind + " (the level's name and floor-texture count)",
            "LOCK" or "TRIG" or "TARG" => "markers: kept in " + ArenaSceneNativeState.MarkersKind +
                                         " until Shared's SceneMarker (SA-L2)",
            _ => "not decoded (" + tag + "): kept in " + ArenaSceneNativeState.MapKind +
                 " (raw bytes with full native detail) and listed in " + ArenaSceneNativeState.LevelKind
        };
    }
}
